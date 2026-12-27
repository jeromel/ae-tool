import { injectReturnFocus } from '../return-focus';
import { PageHeading } from '../design-system/molecules/page-heading';
import { Sym } from '../sym';
import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Api } from '../api';
import { Session } from '../session';
import { scoreAction } from '../notation';
import { NoteGauge } from '../note-gauge';
import { decisionTone } from '../decision-tone';
import { RetryNotice } from '../design-system/molecules/retry-notice';
import { type PortfolioQuery, type SortKey, controlCell, decisionCell, portfolioQuery, readPortfolioQuery, sortRows } from '../portfolio-table';

/**
 * Portefeuille applicatif (maquette portefeuille de Camille, 27/11) : la décision en deuxième colonne, sa justification
 * après, les critères C1 à C4 sur demande. Une ligne par application, notation recalculée selon la grille du métamodèle.
 * S'imprime en paysage (charte §8).
 */
@Component({
  imports: [PageHeading, Sym, NoteGauge, RetryNotice, RouterLink],
  host: { class: 'print-landscape' },
  styles: `
    td.nowrap, th { white-space: nowrap; }
    th .sub { font-weight: 400; font-size: 11.5px; white-space: normal; }
    .app { position: sticky; left: 0; background: var(--card, #fff); z-index: 1; min-width: 190px; }
    th.app { z-index: 2; background: var(--surface); }
    .sub-line { color: var(--muted); font-size: 12px; }
    .decision .why { color: var(--muted); font-size: 12px; white-space: normal; max-width: 240px; }
    .computed { font-style: italic; }
    .empty { margin: 0; padding: 14px; }
    .quadrant-apps { margin: 0; padding-left: 18px; }
    .quadrant-apps li { margin-block: 4px; }
    .quadrant-apps .notation-link { margin-left: 8px; }
    .unrated { columns: 3 220px; margin: 0; padding-left: 18px; }
    .unrated li { break-inside: avoid; margin: 2px 0; }
    .unrated-print { display: none; }
    .filter-line { display: none; }
    @media print { .filter-line, .unrated-print { display: block; } }
  `,
  template: `
    <app-page-heading heading="Portefeuille applicatif">
      Comparez les décisions à partir de la criticité métier et des preuves disponibles. Une preuve inconnue bloque le calcul de la note.
    </app-page-heading>
    @if (loaded()) {
      <div class="stats">
        <div class="stat"><b>{{ rows().length }}</b><span>Applications notées</span></div>
        <div class="stat"><b>{{ keyPerson() }}</b><span>Dépendances à une personne clé</span></div>
        <div class="stat"><b>{{ incomplete() }}</b><span>Notations incomplètes</span></div>
        <div class="stat"><b>{{ toInstruct() }}</b><span>Décisions « À instruire »</span></div>
      </div>
    }

    @if (session.statique()) {
      <p class="note">Le portefeuille est indisponible dans cette publication.</p>
    } @else if (error()) {
      <app-retry-notice [message]="error()" (retry)="load()" />
    } @else if (!loaded()) {
      <p role="status">Chargement du portefeuille…</p>
    } @else {
      <div class="tools">
        <div class="segmented" role="group" aria-label="Affichage du portefeuille">
          <button type="button" [attr.aria-pressed]="tab() === 'tableau'" (click)="updateQuery({ tab: 'tableau' })">Tableau</button>
          <button type="button" [attr.aria-pressed]="tab() === 'quadrant'" (click)="updateQuery({ tab: 'quadrant' })">Quadrant d’urbanisation</button>
          <button type="button" [attr.aria-pressed]="tab() === 'non-notees'" (click)="updateQuery({ tab: 'non-notees' })">Applications non notées ({{ unrated().length }})</button>
        </div>
      </div>
    }
    @if (loaded() && tab() === 'non-notees') {
      <div class="card flush list-surface">
        <div class="tools"><h2 style="margin: 0">Applications non notées</h2></div>
        @if (unrated().length) {
          <div class="scroll tall" style="--above: 300px">
            <table>
              <thead><tr><th scope="col">Application</th>@if (canRate()) { <th scope="col">Notation</th> }</tr></thead>
              <tbody>
                @for (u of unrated(); track u.id) {
                  <tr>
                    <td><a [attr.data-object]="u.id" [routerLink]="['/objets', u.id]">{{ u.name }}</a></td>
                    @if (canRate()) {
                      <td><a [attr.data-assessment]="u.id" [attr.aria-label]="'Noter ' + u.name" [routerLink]="['/portefeuille', u.id]">Noter</a></td>
                    }
                  </tr>
                }
              </tbody>
            </table>
          </div>
        } @else {
          <p class="empty">Aucune application non notée dans le périmètre.</p>
        }
      </div>
    } @else if (loaded() && rows().length === 0) {
      <div class="card">
        <p>Aucune application n’est encore notée dans le périmètre.</p>
      </div>
    } @else if (loaded() && tab() === 'quadrant') {
      <div class="quadrant scroll">
        @for (q of quadrants; track q.key) {
          <div>
            <h2>{{ q.key }} <span class="muted small">{{ q.hint }}</span></h2>
            @let appRows = inQuadrant(q.key);
            @if (appRows.length) {
              <ul class="quadrant-apps">
                @for (r of appRows; track r.id) {
                  <li>
                    <a [attr.data-object]="r.id" [routerLink]="['/objets', r.id]">{{ r.name }}</a>
                    <a class="small notation-link no-print" [attr.data-assessment]="r.id" [attr.aria-label]="ratedAction() + ' · ' + r.name" [routerLink]="['/portefeuille', r.id]">{{ ratedAction() }}</a>
                  </li>
                }
              </ul>
            } @else {
              <span class="muted small">Aucune application placée.</span>
            }
          </div>
        }
      </div>
      @if (incomplete() > 0) {
        <p class="muted" style="margin: 10px 0 0">{{ notPlaced() }}</p>
      }
    } @else if (loaded()) {
      <div class="card flush list-surface">
        <div class="tools">
          <input type="search" placeholder="Nom, domaine ou identifiant" aria-label="Filtrer par nom, domaine ou identifiant" [value]="filter()" (input)="updateQuery({ filter: $any($event.target).value })" />
          <label><input type="checkbox" [checked]="onlyIncomplete()" (change)="updateQuery({ onlyIncomplete: $any($event.target).checked })" /> Notations incomplètes seulement</label>
          <label><input type="checkbox" [checked]="criteria()" (change)="updateQuery({ criteria: $any($event.target).checked })" /> Afficher les critères C1 à C4</label>
          <span class="muted right" role="status">{{ shown().length }} {{ shown().length > 1 ? 'applications affichées' : 'application affichée' }}</span>
        </div>
        @if (filterLine()) { <p class="filter-line small">{{ filterLine() }}</p> }
        @if (shown().length === 0) {
          <p class="muted empty">
            {{ emptyLine() }}
            <button type="button" class="link" (click)="clearFilter()">Effacer le filtre</button>
          </p>
        } @else {
          <div class="scroll tall" style="--above: 300px">
            <table>
              <thead>
                <tr>
                  <th class="app" scope="col" [attr.aria-sort]="sortState('nom')"><button type="button" class="sort" (click)="sortBy('nom')">Application<span aria-hidden="true">{{ arrow('nom') }}</span></button></th>
                  <th scope="col" [attr.aria-sort]="sortState('decision')"><button type="button" class="sort" (click)="sortBy('decision')">Décision<span aria-hidden="true">{{ arrow('decision') }}</span></button></th>
                  <th scope="col" [attr.aria-sort]="sortState('priorite')"><button type="button" class="sort" (click)="sortBy('priorite')">Priorité<span aria-hidden="true">{{ arrow('priorite') }}</span></button></th>
                  <th>Besoin</th><th>CM</th><th>Maîtrise</th>
                  @if (criteria()) {
                    @for (c of grid()?.criteria ?? []; track c.code) { <th>{{ c.code }}<div class="sub">{{ c.label }}</div></th> }
                  }
                  <th>Contrôle</th>
                  <th class="no-print">Notation</th>
                </tr>
              </thead>
              <tbody>
                @for (r of shown(); track r.id) {
                  <tr>
                    <td class="app" [title]="r.urbaId ?? ''"><a [attr.data-object]="r.id" [routerLink]="['/objets', r.id]"><b>{{ r.name }}</b></a>
                      @if (!r.inArchi) { <span class="chip warn" title="Absente du modèle Archi">hors Archi</span> }
                      <div class="sub-line">{{ subLine(r) }}</div></td>
                    <td class="decision">
                      @if (decision(r); as dc) {
                        @if (dc.text) {
                          <span [class]="tone(dc.text)" [class.computed]="dc.computed">{{ dc.computed ? dc.text + ' (calculée)' : dc.text }}</span>
                        } @else { <span class="muted">—</span> }
                        @if (dc.note) { <div class="why">{{ dc.note }}</div> }
                      }
                    </td>
                    <td>@if (r.result.priority) { <span class="chip" [class.bad]="r.result.priority === 'Haute'" [class.warn]="r.result.priority === 'Moyenne'">{{ r.result.priority }}</span> } @else { <span class="muted">—</span> }</td>
                    <td class="nowrap">{{ need(r.need) }}</td>
                    <td><app-note-gauge [value]="r.cm" /></td>
                    <td><app-note-gauge [value]="r.result.mastery" [lowUnder]="2.5" /></td>
                    @if (criteria()) {
                      @for (c of grid()?.criteria ?? []; track c.code) { <td><app-note-gauge [value]="r.result.notes[c.code]" [lowUnder]="2" /></td> }
                    }
                    <td class="nowrap">
                      @if (control(r.result.control); as cc) { <span [class]="cc.tone ? 'chip ' + cc.tone : 'muted'"><app-sym [text]="cc.symbol + ' ' + cc.word" /></span> }
                    </td>
                    <td class="nowrap no-print">
                      <a [attr.data-assessment]="r.id" [attr.aria-label]="ratedAction() + ' · ' + r.name" [routerLink]="['/portefeuille', r.id]">{{ ratedAction() }}</a>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </div>
    }

    @if (loaded() && tab() !== 'non-notees' && unrated().length) {
      <div class="card unrated-print">
        <h2>Pas encore notées <span class="muted">({{ unrated().length }})</span></h2>
        <ul class="unrated">
          @for (u of unrated(); track u.id) {
            <li>{{ u.name }}</li>
          }
        </ul>
      </div>
    }
  `,
})
export class PortfolioPage {
  private api = inject(Api);
  private router = inject(Router);
  private route = inject(ActivatedRoute);
  private restoreFocus = injectReturnFocus();
  session = inject(Session);
  private params = toSignal(this.route.queryParamMap, { requireSync: true });
  private query = computed(() => readPortfolioQuery(this.params()));

  rows = signal<any[]>([]);
  unrated = signal<{ id: string; name: string }[]>([]);
  grid = signal<any>(null);
  loaded = signal(false);
  error = signal('');
  tab = computed(() => this.query().tab);
  filter = computed(() => this.query().filter);
  onlyIncomplete = computed(() => this.query().onlyIncomplete);
  criteria = computed(() => this.query().criteria);
  canRate = computed(() => this.session.can('contributeur') && !this.session.apercu() && !this.session.statique() && !this.api.etat);
  ratedAction = computed(() => scoreAction(true, true, this.canRate()));

  quadrants = [
    { key: 'Moderniser / Migrer', hint: 'besoin maintenu, maîtrise faible' },
    { key: 'Maintenir', hint: 'besoin maintenu, maîtrise suffisante' },
    { key: 'Éliminer', hint: 'besoin non maintenu, maîtrise faible' },
    { key: 'Tolérer', hint: 'besoin non maintenu, maîtrise suffisante' },
  ];

  active = computed(() => this.rows().filter((r) => !r.result.retired));
  keyPerson = computed(() => this.active().filter((r) => (r.keyPerson ?? '').startsWith('Oui')).length);
  incomplete = computed(() => this.active().filter((r) => r.result.control === 'Calcul incomplet').length);
  toInstruct = computed(() => this.active().filter((r) => r.result.computedDecision === 'À instruire').length);
  shown = computed(() => {
    const { filter, onlyIncomplete, sortKey, descending } = this.query();
    const f = filter.toLowerCase();
    const rows = this.rows().filter(
      (r) =>
        (!f || `${r.name} ${r.domain ?? ''} ${r.urbaId ?? ''}`.toLowerCase().includes(f)) &&
        (!onlyIncomplete || r.result.control === 'Calcul incomplet'),
    );
    return sortRows(rows, sortKey, descending);
  });
  /** Ligne imprimée quand un filtre restreint la page (charte §8). */
  filterLine = computed(() => {
    const parts = [this.filter() ? `« ${this.filter()} »` : '', this.onlyIncomplete() ? 'notations incomplètes seulement' : ''].filter(Boolean);
    return parts.length ? `Filtre : ${parts.join(', ')}` : '';
  });
  emptyLine = computed(() => (this.filter() ? `Aucune application ne correspond à « ${this.filter()} ».` : 'Aucune notation incomplète.'));
  notPlaced = computed(() => {
    const n = this.incomplete();
    return `${n > 1 ? `${n} applications ne sont pas placées` : '1 application n’est pas placée'} : il manque des preuves, le besoin métier ou les déclencheurs rouges.`;
  });

  decision = decisionCell;
  control = controlCell;
  /** Teinte d'une décision : la même dans le tableau, le quadrant et la fiche. */
  tone = decisionTone;

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.error.set('');
    if (this.session.statique()) return;
    try {
      const d = await this.api.get('/portfolio');
      this.rows.set(d.rows);
      this.unrated.set(d.unrated ?? []);
      this.grid.set(d.grid);
      this.loaded.set(true);
      this.restoreFocus({objets: 'data-object', portefeuille: 'data-assessment'});
    } catch (e) {
      this.error.set((e as Error).message);
    }
  }

  subLine(r: { domain?: string | null; state?: string | null }): string {
    return [r.domain, r.state].filter(Boolean).join(' · ');
  }

  need(value: string | null): string {
    return value === 'Oui' ? 'Maintenu' : value === 'Non' ? 'Non maintenu' : value ?? '—';
  }

  sortBy(sortKey: SortKey): void {
    this.updateQuery({ sortKey, descending: this.sortState(sortKey) === 'ascending' });
  }

  arrow(key: SortKey): string {
    const state = this.sortState(key);
    return state === 'descending' ? ' ▼' : state === 'ascending' ? ' ▲' : '';
  }

  sortState(key: SortKey): 'ascending' | 'descending' | null {
    const { sortKey, descending } = this.query();
    if (sortKey === 'defaut' && key === 'priorite') return 'ascending';
    return sortKey === key ? descending ? 'descending' : 'ascending' : null;
  }

  updateQuery(patch: Partial<PortfolioQuery>): void {
    const queryParams = portfolioQuery({ ...this.query(), ...patch });
    void this.router.navigate([], { relativeTo: this.route, queryParams, queryParamsHandling: 'merge', replaceUrl: true });
  }

  clearFilter(): void {
    this.updateQuery({ filter: '', onlyIncomplete: false });
  }

  inQuadrant(key: string): any[] {
    return this.active().filter((r) => r.result.quadrant === key);
  }
}
