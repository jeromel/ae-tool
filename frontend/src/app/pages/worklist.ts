import { canSchedule, ScheduledSources } from './source/schedule';
import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../api';

interface WorkItem { id: string; name: string; detail: string; date: string | null; anomaly: boolean }
interface DomainFreshness { domain: string; unreviewed: number; total: number; oldest: string | null; ids: string[] }
interface WorkGroup {
  key: string; label: string; count: number; items: WorkItem[]; link: string | null; note: string | null; domains?: DomainFreshness[] | null;
}
interface WorklistData { at: string; total: number; groups: WorkGroup[] }

/**
 * Page « À traiter » (décision 032 §2 ; forme de Camille, revue des cas d'usage manquants §3). Une liste de travail pour
 * qui peut modifier : un groupe par nature, replié au-delà de 5 lignes ; rien n'est recopié, chaque groupe renvoie à son
 * écran. Rien n'est en ⚠, sauf « hors support » et les applications arrêtées encore hébergées.
 */
@Component({
  imports: [RouterLink, ScheduledSources],
  template: `
    <h1>À traiter</h1>
    <p class="lead">Ce qui attend un geste dans le référentiel. Chaque groupe mène à l'écran où le faire.</p>
    @if (canSchedule()) { <app-scheduled-sources /> }
    @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
    @if (notice()) { <div class="note" role="status">{{ notice() }}</div> }
    @if (page(); as p) {
      @if (p.total === 0) {
        <p>Rien à traiter. Dernier calcul : {{ when(p.at) }}.</p>
      } @else {
        <p class="muted small">{{ p.total }} point{{ p.total > 1 ? 's' : '' }} · calculé le {{ when(p.at) }} ·
          <button type="button" class="link" (click)="exportCsv()">Exporter pour Excel</button></p>
      }
      @for (g of p.groups; track g.key) {
        <section class="card group" [attr.aria-labelledby]="'g-' + g.key">
          <h2 [id]="'g-' + g.key">{{ g.label }} <span class="count">{{ g.count }}</span></h2>
          @if (g.note) { <p class="muted small">{{ g.note }}</p> }
          @if (g.domains?.length) {
            <ul>
              @for (d of g.domains; track d.domain) {
                <li>
                  <b>{{ d.domain }}</b> : {{ d.unreviewed }} application{{ d.unreviewed > 1 ? 's' : '' }} sur {{ d.total }}@if (d.oldest) {, la plus ancienne revue le {{ day(d.oldest) }} }
                  <button type="button" class="ghost small" [disabled]="busy()" (click)="markReviewed(d)">Marquer revues</button>
                </li>
              }
            </ul>
          }
          @if (g.items.length) {
            <ul>
              @for (i of shown(g); track $index) {
                <li [class.anomaly]="i.anomaly">
                  @if (i.anomaly) { <span class="warn" role="img" aria-label="anomalie"><svg viewBox="0 0 16 16" width="13" height="13" aria-hidden="true"><path d="M8 1.5L15 14H1z" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round"/><path d="M8 6v4M8 11.6v.4" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg></span> }
                  @if (decision(g)) { <span>{{ i.name }}</span> } @else { <a [routerLink]="['/objets', i.id]">{{ i.name }}</a> } <span class="muted">{{ i.detail }}</span>@if (i.date) { <span class="muted small"> · {{ day(i.date) }}</span> }
                </li>
              }
            </ul>
            @if (g.items.length > 5 && !open().has(g.key)) {
              <button type="button" class="link" (click)="unfold(g.key)">et {{ g.items.length - 5 }} autre{{ g.items.length - 5 > 1 ? 's' : '' }} · voir</button>
            }
          } @else if (!g.domains?.length && g.count === 0 && !g.note) {
            <p class="muted small">Rien.</p>
          }
          @if (g.link && g.count > 0 && !decision(g)) { <p><a [routerLink]="g.link">{{ linkLabel(g.key) }}</a></p> }
        </section>
      }
    }
  `,
  styles: [`
    .group { padding: 12px 16px; margin: 12px 0; }
    .group h2 { font-size: 16px; margin: 0 0 6px; }
    .group .count { font-weight: 400; color: var(--muted, #666); margin-left: 6px; }
    .group ul { list-style: none; margin: 0; padding: 0; }
    .group li { padding: 3px 0; display: flex; gap: 8px; align-items: baseline; flex-wrap: wrap; }
    .warn { color: #b45309; }
    button.link { background: none; border: 0; padding: 0; color: var(--accent); text-decoration: underline; cursor: pointer; font: inherit; }
  `],
})
export class WorklistPage {
  canSchedule = canSchedule();
  private api = inject(Api);
  page = signal<WorklistData | null>(null);
  open = signal(new Set<string>());
  busy = signal(false);
  error = signal('');
  notice = signal('');

  constructor() { this.load(); }

  async load(): Promise<void> {
    try { this.page.set(await this.api.get<WorklistData>('/a-traiter')); } catch (e) { this.error.set((e as Error).message); }
  }

  shown(g: WorkGroup): WorkItem[] { return this.open().has(g.key) ? g.items : g.items.slice(0, 5); }
  unfold(key: string): void { this.open.set(new Set([...this.open(), key])); }
  day(iso: string): string { const [y, m, d] = iso.slice(0, 10).split('-'); return `${d}/${m}/${y}`; }
  when(iso: string): string { return new Date(iso).toLocaleString('fr-FR', { dateStyle: 'short', timeStyle: 'short' }); }
  /** 033 lot 1a : les groupes du registre se comptent ; la fiche et le registre arrivent avec les écrans (1b), sans lien d'ici là. */
  decision(g: WorkGroup): boolean { return g.key.startsWith('decisions-'); }
  linkLabel(key: string): string { return key === 'a-decider' ? 'Ouvrir les cas à décider' : key === 'a-reporter' ? 'Ouvrir ce qui est à reporter' : 'Ouvrir'; }

  async markReviewed(d: DomainFreshness): Promise<void> {
    this.busy.set(true); this.error.set('');
    try {
      await this.api.post('/objects/revu', { ids: d.ids });
      this.notice.set(`${d.domain} : ${d.ids.length} application${d.ids.length > 1 ? 's' : ''} marquée${d.ids.length > 1 ? 's' : ''} revue${d.ids.length > 1 ? 's' : ''}.`);
      await this.load();
    } catch (e) { this.error.set((e as Error).message); } finally { this.busy.set(false); }
  }

  async exportCsv(): Promise<void> {
    try {
      const file = await this.api.file('/a-traiter.csv');
      const link = document.createElement('a');
      link.href = URL.createObjectURL(file);
      link.download = file.name;
      link.click();
      URL.revokeObjectURL(link.href);
    } catch (e) { this.error.set((e as Error).message); }
  }
}
