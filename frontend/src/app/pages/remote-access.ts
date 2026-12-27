import { PageHeading } from '../design-system/molecules/page-heading';
import { injectReturnFocus } from '../return-focus';
import { Component, computed, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../api';
import { Session } from '../session';
import { frDay } from '../access-model';

interface RemoteRow {
  group: string; state: string; applicationId: string; application: string; pointId: string; address: string; host: string;
  protocol: string | null; port: string; for: string | null; solution: string | null; verifiedOn: string | null;
}
interface ImportLine { row: number; address: string | null; application: string | null; state: string; note: string | null }
interface ImportReport {
  columns: Record<string, string>; ignored: string[]; lines: ImportLine[]; created: number; verified: number; toDecide: number; applied: boolean;
}

/** Libellés des champs reconnus dans un inventaire (la clé brute ne s'affiche pas). */
const FIELDS: Record<string, string> = { adresse: 'adresse', application: 'application', exposition: 'exposition', 'acces-prive': 'accès privé' };

const GROUPS = [
  { key: 'a-publier', label: 'À publier' },
  { key: 'non-renseigne', label: 'Non renseigné' },
  { key: 'publies', label: 'Publiées' },
  { key: 'non-concernes', label: 'Non concernées' },
];

/**
 * Accès à distance (EV-20, A10 ; décision 023 point 10 ; forme de Camille §12.2) : la liste de travail des adresses
 * internes, dans l'ordre de travail, son export et l'import de l'inventaire des adresses. Fermée à une vue sans
 * l'infrastructure (403 au serveur).
 */
@Component({
  imports: [PageHeading, RouterLink],
  template: `
    <p class="small"><a routerLink="/infrastructure">Infrastructure</a> › Accès à distance</p>
    <app-page-heading heading="Accès à distance">Identifiez les adresses internes à publier dans l’accès privé et ouvrez la fiche de l’application concernée.</app-page-heading>
    <p class="muted small">Diffusion restreinte : cette liste décrit le périmètre de sécurité.</p>
    @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
    @if (notice()) { <div class="note" role="status">{{ notice() }}</div> }

    <div class="segmented" role="group" aria-label="Accès à distance">
      @for (g of groups; track g.key) {
        <button type="button" [attr.aria-pressed]="group() === g.key" (click)="choose(g.key)">{{ g.label }} ({{ count(g.key) }})</button>
      }
    </div>

    <div class="card flush">
      @if (shown().length) {
        <table>
          <thead><tr><th>Application</th><th>Adresse</th><th>Protocole</th><th>Port</th><th>Pour</th><th>État</th><th>Depuis le</th>@if (canEdit()) { <th></th> }</tr></thead>
          <tbody>
            @for (r of shown(); track r.pointId) {
              <tr>
                <td><a [attr.data-application]="r.applicationId" [routerLink]="['/objets', r.applicationId]">{{ r.application }}</a></td>
                <td>{{ r.address }}</td><td>{{ r.protocol }}</td><td>{{ r.port }}</td><td>{{ r.for || '—' }}</td>
                <td [class.warn]="r.group === 'a-publier'">{{ r.state }}@if (r.solution && r.group === 'publies') { · {{ r.solution }} }</td>
                <td>{{ r.verifiedOn ? day(r.verifiedOn) : '' }}</td>
                @if (canEdit()) { <td>@if (r.group === 'a-publier') { <button type="button" class="ghost small" [disabled]="busy()" (click)="publish(r)">Marquer publiée</button> }</td> }
              </tr>
            }
          </tbody>
        </table>
      } @else {
        <p class="muted pad">Aucune adresse dans ce groupe.</p>
      }
    </div>
    @if (shown().length) {
      <p><button type="button" class="ghost" (click)="exportCsv()">Exporter pour Excel ({{ shown().length }} ligne{{ shown().length > 1 ? 's' : '' }})</button>
        <span class="muted small"> hôte, protocole, port, puis application : l'ordre de configuration</span></p>
    }

    @if (isAdmin()) {
      <h2>Importer un inventaire d'adresses</h2>
      <p class="muted small">Un classeur Excel ou un fichier CSV : une colonne d'adresse (URL, hôte), une colonne application, et si possible
        « interne ou internet » et l'état d'accès privé. Le fichier n'est pas gardé par l'outil.</p>
      <input type="file" accept=".xlsx,.csv" aria-label="Fichier d'inventaire" (change)="pick($any($event.target).files?.[0])" />
      @if (report(); as r) {
        <p>Colonnes reconnues : {{ columns(r) }}@if (r.ignored.length) { · ignorées : {{ r.ignored.join(', ') }} }</p>
        <p><b>{{ r.created }}</b> adresse{{ r.created > 1 ? 's' : '' }} nouvelle{{ r.created > 1 ? 's' : '' }} · <b>{{ r.verified }}</b> déjà connue{{ r.verified > 1 ? 's' : '' }}, vérifiée{{ r.verified > 1 ? 's' : '' }} aujourd'hui
          · <b>{{ r.toDecide }}</b> à décider, non importée{{ r.toDecide > 1 ? 's' : '' }}</p>
        @if (problems(r).length) {
          <ul class="small">
            @for (l of problems(r); track l.row) { <li>ligne {{ l.row }} · {{ l.address }} · {{ l.application }} : {{ l.state }}@if (l.note) { ({{ l.note }}) }</li> }
          </ul>
          <p class="muted small">Une ligne « à décider » se règle dans le fichier, ou en donnant à l'application un autre nom sur sa fiche.
            <button type="button" class="ghost small" (click)="exportUndecided()">Exporter les lignes à décider</button></p>
        }
        @if (!r.applied && r.created + r.verified > 0) { <button type="button" [disabled]="busy()" (click)="apply()">Importer</button> }
      }
    }
  `,
  styles: [`
    .segmented { margin: 12px 0; }
    td.warn { color: #b45309; }
    .pad { padding: 12px; }
  `],
})
export class RemoteAccessPage {
  private api = inject(Api);
  private restoreFocus = injectReturnFocus();
  private session = inject(Session);
  readonly groups = GROUPS;
  rows = signal<RemoteRow[]>([]);
  private router = inject(Router);
  groupe = input<string>();
  group = computed(() => GROUPS.find(g => g.key === this.groupe())?.key ?? 'a-publier');
  choose(groupe: string): void {
    this.router.navigate([], {queryParams: {groupe}, queryParamsHandling: 'merge', replaceUrl: true});
  }
  shown = computed(() => this.rows().filter((r) => r.group === this.group()));
  error = signal('');
  notice = signal('');
  busy = signal(false);
  report = signal<ImportReport | null>(null);
  private file: File | null = null;
  canEdit = computed(() => this.session.can('contributeur'));
  isAdmin = computed(() => this.session.can('administrateur'));

  constructor() { this.load(); }

  count(key: string): number { return this.rows().filter((r) => r.group === key).length; }
  day(iso: string): string { return frDay(iso); }
  columns(r: ImportReport): string { return Object.entries(r.columns).map(([k, v]) => `${FIELDS[k] ?? k} (« ${v} »)`).join(', '); }
  problems(r: ImportReport): ImportLine[] { return r.lines.filter((l) => l.state === 'à décider' || l.state === 'refusée'); }

  async load(): Promise<void> {
    try { this.rows.set(await this.api.get<RemoteRow[]>('/acces/distance')); this.restoreFocus({objets: 'data-application'}); } catch (e) { this.error.set((e as Error).message); }
  }

  async publish(r: RemoteRow): Promise<void> {
    this.busy.set(true); this.error.set('');
    try {
      await this.api.post(`/objects/${r.applicationId}/acces/publie`, { pointId: r.pointId });
      this.notice.set(`${r.host} marquée publiée.`);
      await this.load();
    } catch (e) { this.error.set((e as Error).message); } finally { this.busy.set(false); }
  }

  async exportCsv(): Promise<void> {
    try {
      const file = await this.api.file(`/acces/distance.csv?groupe=${encodeURIComponent(this.group())}`);
      const link = document.createElement('a');
      link.href = URL.createObjectURL(file);
      link.download = file.name;
      link.click();
      URL.revokeObjectURL(link.href);
    } catch (e) { this.error.set((e as Error).message); }
  }

  /** Les lignes à décider et refusées, pour corriger le classeur et le réimporter (l'import est idempotent). */
  async exportUndecided(): Promise<void> {
    if (!this.file) return;
    try {
      const file = await this.api.postForFile('/import/acces/a-decider', { name: this.file.name, content: await toBase64(this.file) });
      const link = document.createElement('a');
      link.href = URL.createObjectURL(file);
      link.download = file.name;
      link.click();
      URL.revokeObjectURL(link.href);
    } catch (e) { this.error.set((e as Error).message); }
  }

  async pick(file: File | undefined): Promise<void> {
    this.report.set(null); this.error.set(''); this.notice.set('');
    if (!file) return;
    this.file = file;
    try { this.report.set(await this.api.upload<ImportReport>(`/import/acces/analyse?name=${encodeURIComponent(file.name)}`, file)); }
    catch (e) { this.error.set((e as Error).message); }
  }

  async apply(): Promise<void> {
    if (!this.file) return;
    this.busy.set(true); this.error.set('');
    try {
      const content = await toBase64(this.file);
      const r = await this.api.post<ImportReport>('/import/acces', { name: this.file.name, content });
      this.report.set(r);
      this.notice.set(`Inventaire importé : ${r.created} nouvelle(s), ${r.verified} vérifiée(s). Les points créés sont « Proposé ».`);
      await this.load();
    } catch (e) { this.error.set((e as Error).message); } finally { this.busy.set(false); }
  }
}

async function toBase64(file: File): Promise<string> {
  const bytes = new Uint8Array(await file.arrayBuffer());
  let binary = '';
  for (let i = 0; i < bytes.length; i += 0x8000) binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  return btoa(binary);
}
