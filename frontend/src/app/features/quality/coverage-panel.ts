import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Api } from '../../api';
import { Axis, Coverage, groupCoverage, rate } from './coverage-model';

@Component({
  selector: 'ae-coverage',
  imports: [DatePipe, RouterLink],
  styles: `
    .tools { flex-wrap:wrap }
    .tools h2 { margin:0 auto 0 0 }
    .hint { margin:6px 16px 10px }
    .matrix { overflow:auto; max-height:36vh }
    .matrix th { white-space:nowrap }
    .matrix td { vertical-align:middle }
    .matrix small { display:block; font-variant-numeric:tabular-nums }
    .detail { max-height:24vh; overflow:auto }
    .bar { width:92px; height:5px; background:var(--line); display:flex; margin-top:5px }
    .bar i { background:var(--accent) }
    .warn-text { color:var(--bad); font-weight:700 }
  `,
  template: `
    <section class="card flush" aria-label="Complétude et fraîcheur">
      <div class="tools">
        <h2>Complétude et fraîcheur</h2>
        @if (report(); as r) {
          <span class="chip">{{ visible().length }} fiches</span>
          <label>Regrouper par
            <select [value]="axis()" (change)="axis.set($any($event.target).value); expanded.set(undefined)">
              @for (a of axes; track a.key) { <option [value]="a.key">{{ a.label }}</option> }
            </select>
          </label>
          <label>Type
            <select [value]="type()" (change)="type.set($any($event.target).value); expanded.set(undefined)">
              <option value="">Tous les types</option>
              @for (t of types(); track t[0]) { <option [value]="t[0]">{{ t[1] }}</option> }
            </select>
          </label>
        }
      </div>
      @if (failed()) {
        <p role="alert" class="hint">Indicateurs indisponibles. <button (click)="load()">Réessayer</button></p>
      } @else if (report(); as r) {
        <p class="hint small">Au {{ r.today | date:'dd/MM/yyyy' }}, une revue est récente depuis le {{ r.cutoff | date:'dd/MM/yyyy' }} inclus ({{ r.months }} mois).
          Le taux de fraîcheur porte sur les dates de revue valides. Une importation seule ne vaut pas revue.
          Le tiret indique un taux non calculable.</p>
        <div class="matrix">
          <table>
            <thead><tr><th>Groupe</th><th>Fiches</th><th>Documentées</th><th>Champs obligatoires remplis</th>
              <th>Revues récentes</th><th>À revoir</th><th>Sans date de revue</th><th>Date future</th></tr></thead>
            <tbody>
              @for (g of groups(); track g.key) {
                <tr class="group">
                  <td><button class="link" [attr.aria-expanded]="expanded() === g.key"
                    (click)="expanded.set(expanded() === g.key ? undefined : g.key)">{{ g.label }}</button></td>
                  <td>{{ g.rows.length }}</td>
                  <td>{{ rate(g.documented, g.rows.length) }} <small>{{ g.documented }} / {{ g.rows.length }}</small></td>
                  <td>{{ rate(g.complete, g.applicable) }}
                    @if (g.applicable) { <small>{{ g.complete }} / {{ g.applicable }} fiches</small> }
                    @else { <small>Aucun champ exigé</small> }
                  </td>
                  <td>{{ rate(g.recent, g.recent + g.old) }}
                    @if (g.recent + g.old) {
                      <small>{{ g.recent }} / {{ g.recent + g.old }} datées</small>
                      <span class="bar" aria-hidden="true"><i [style.width.%]="100*g.recent/(g.recent+g.old)"></i></span>
                    }
                  </td>
                  <td [class.warn-text]="g.old">{{ g.old }}</td><td>{{ g.missing }}</td><td [class.warn-text]="g.future">{{ g.future }}</td>
                </tr>
                @if (expanded() === g.key) {
                  <tr><td colspan="8"><div class="detail">
                    <table><thead><tr><th>Fiche</th><th>Type</th><th>Documentation</th><th>Champs obligatoires</th><th>Dernière revue</th></tr></thead>
                    <tbody>@for (item of g.rows; track item.id) {
                      <tr><td><a [routerLink]="['/objets', item.id]">{{ item.name || '(sans nom)' }}</a></td>
                        <td>{{ item.typeLabel }}</td><td>{{ item.documented ? 'Présente' : 'Absente' }}</td>
                        <td>{{ item.complete == null ? 'Aucun exigé' : item.complete ? 'Remplis' : 'Incomplets' }}</td>
                        <td>{{ states[item.freshness] }} {{ item.reviewed | date:'dd/MM/yyyy' }}</td>
                      </tr>
                    }</tbody></table>
                  </div></td></tr>
                }
              } @empty { <tr><td colspan="8">Aucune fiche visible dans cette sélection.</td></tr> }
            </tbody>
          </table>
        </div>
      } @else { <p class="hint" role="status">Calcul des indicateurs…</p> }
    </section>
  `,
})
export class CoveragePanel {
  private api = inject(Api);
  private generation = 0;
  readonly rate = rate;
  readonly axes = [
    { key: 'typeLabel', label: 'Type d’objet' }, { key: 'owner', label: 'Responsable applicatif' },
    { key: 'businessOwner', label: 'Propriétaire métier' }, { key: 'dataOwner', label: 'Propriétaire de données' },
  ];
  readonly states = { recent: 'Récente', old: 'À revoir', missing: 'Sans date', future: 'Date future' };
  report = signal<Coverage | null>(null);
  failed = signal(false);
  axis = signal<Axis>('typeLabel');
  type = signal('');
  expanded = signal<string | null | undefined>(undefined);
  types = computed(() => Array.from(new Map(this.report()?.items.map(i => [i.typeKey, i.typeLabel])))
    .sort((a, b) => a[1].localeCompare(b[1], 'fr')));
  visible = computed(() => (this.report()?.items ?? []).filter(i => !this.type() || i.typeKey === this.type()));
  groups = computed(() => groupCoverage(this.visible(), this.axis()));

  constructor() { void this.load(); }

  async load() {
    const version = ++this.generation;
    this.failed.set(false);
    this.report.set(null);
    try {
      const report = await this.api.get<Coverage>('/quality/coverage');
      if (version !== this.generation) return;
      if (!report.items.some(i => i.typeKey === this.type())) this.type.set('');
      this.report.set(report);
    } catch { if (version === this.generation) this.failed.set(true); }
  }
}
