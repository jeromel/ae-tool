import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../api';
import { Session } from '../session';
import { DashChartView } from '../dash-chart';
import { type Dashboard, TABS } from '../dashboard-model';

/**
 * U21 (032 §3, forme de Camille) : la page des tableaux de bord. Au « tout », un onglet par point de vue, plus
 * Architecture ; dans une vue (aperçu, export), la page de son point de vue seulement. Une carte : la question, la phrase
 * réponse calculée par le serveur, ses graphiques, « Voir les N ». Pied : « Données au … · point de vue … ».
 */
@Component({
  imports: [RouterLink, DashChartView],
  template: `
    <h1>Tableaux de bord</h1>
    @if (!inView()) {
      <div class="tabs" role="tablist" aria-label="Points de vue">
        @for (t of tabs; track t.key) {
          <a role="tab" [routerLink]="['/tableaux', t.key]" [attr.aria-selected]="t.key === key()">{{ t.label }}</a>
        }
      </div>
    }
    @if (error()) { <p class="muted">{{ error() }}</p> }
    @if (board(); as b) {
      @if (!b.cards.length) { <p class="muted">Aucun tableau de bord pour ce point de vue.</p> }
      <div class="grid">
        @for (card of b.cards; track card.key) {
          <section class="card dash" [attr.aria-labelledby]="'q-' + card.key">
            @let pane = card.panes[paneOf(card.key)] ?? card.panes[0];
            <header>
              <h2 [id]="'q-' + card.key">{{ card.question }}</h2>
              @if (card.panes.length > 1) {
                <div class="segmented" role="group" [attr.aria-label]="'Objets comptés : ' + card.question">
                  @for (p of card.panes; track p.label; let i = $index) {
                    <button type="button" [attr.aria-pressed]="p === pane" (click)="setPane(card.key, i)">{{ p.label }}</button>
                  }
                </div>
              }
            </header>
            <p class="answer">{{ pane.answer }}</p>
            @for (ch of pane.charts; track ch.title) { <app-dash-chart [chart]="ch" [exported]="exported()" /> }
            @if (!exported()) { <p class="small"><a [routerLink]="path(pane.listLink)" [queryParams]="query(pane.listLink)">{{ pane.listLabel }}</a></p> }
          </section>
        }
      </div>
      <!-- Écart 5 de U21 : c'est la date de la dernière modification d'un objet visible, pas celle du dernier import. -->
      <p class="muted small foot">Dernière modification le {{ b.dataDate ? day(b.dataDate) : '—' }} · point de vue {{ b.label }}</p>
    }
  `,
  styles: [`
    .tabs { display: flex; flex-wrap:wrap; gap: 4px; margin: 0 0 14px; border-bottom: 1px solid var(--line); }
    .tabs a { padding: 6px 12px; border-radius: 8px 8px 0 0; text-decoration: none; color: inherit; }
    .tabs a[aria-selected='true'] { background: var(--accent-soft, #efeefe); color: var(--accent, #5b4ff5); font-weight: 600; }
    .grid { display: grid; align-items:start; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; }
    .dash { min-width:0; margin-bottom:0 }
    .dash header { flex-wrap:wrap }
    .dash header .segmented { max-width:100%; overflow:auto }
    @media screen and (min-width:1550px) {
      .grid:has(> :nth-child(3)):not(:has(> :nth-child(4))) { grid-template-columns:repeat(3,minmax(0,1fr)) }
    }
    @media (max-width: 1100px) { .grid { grid-template-columns: 1fr; } }
    .dash header { display: flex; justify-content: space-between; gap: 12px; align-items: flex-start; }
    .dash h2 { font-size: 16px; margin: 0 0 6px; flex: 1 1 auto; min-width: 0; }
    .dash header .segmented { flex: 0 0 auto; }
    .answer { margin: 0 0 12px; }
    .foot { margin-top: 16px; }
  `],
})
export class DashboardsPage {
  private api = inject(Api);
  private router = inject(Router);
  session = inject(Session);
  readonly tabs = TABS;
  /** Point de vue de l'adresse (/tableaux/:pdv) ; le premier onglet par défaut. */
  pdv = input<string>();
  inView = computed(() => !!this.session.apercu());
  exported = computed(() => !!this.session.statique());
  key = computed(() => this.session.apercu()?.pointDeVue.key ?? this.pdv() ?? TABS[0].key);
  board = signal<Dashboard | null>(null);
  error = signal('');
  private panes = signal<Record<string, number>>({});

  constructor() {
    effect(() => {
      const key = this.key();
      this.board.set(null);
      this.error.set('');
      this.api.get<Dashboard>(`/tableaux/${key}`).then((b) => this.board.set(b))
        .catch(() => this.error.set('Aucun tableau de bord pour ce point de vue.'));
    });
  }

  paneOf(card: string): number { return this.panes()[card] ?? 0; }
  setPane(card: string, i: number): void { this.panes.update((p) => ({ ...p, [card]: i })); }
  path(link: string): string { return link.split('?')[0]; }
  query(link: string): Record<string, string> {
    return Object.fromEntries(new URLSearchParams(link.split('?')[1] ?? '').entries());
  }
  day(iso: string): string { const [y, m, d] = iso.split('-'); return `${d}/${m}/${y}`; }
}
