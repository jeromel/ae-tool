import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { QUESTION_ALIASES, URL_FILTERS, filterLabels, matchesParams } from '../list-filters';
import { Api } from '../api';
import { MatrixView } from '../matrix-view';
import { QuestionBar } from '../questions';
import { ScopeNote } from '../scope-note';
import { Mark } from '../projection';
import { Session } from '../session';
import { SpaceConfig, SpaceQuestion } from '../spaces.config';
import { firstTypeWith } from '../metamodel-types';

/**
 * Espace en liste : une projection du référentiel, interrogée par des questions prêtes à l'emploi.
 * Le même composant sert Applications, Flux, Données et Infrastructure ; seule la configuration change.
 */
@Component({
  imports: [RouterLink, QuestionBar, MatrixView, Mark, ScopeNote],
  template: `
    @let c = scoped();
    <h1>{{ c.title }}</h1>
    <p class="lead">{{ c.lead }}</p>
    @if (!session.business() && !session.statique() && c.links?.length) {
      <p class="small">@for (l of c.links; track l.path) { <a [routerLink]="l.path">{{ l.label }}</a> }</p>
    }
    @if (c.endpoint === '/spaces/flows' && !session.business()) {
      <p class="muted small">Le port de destination est déclaré sur le flux. Les ports d’écoute décrivent le récepteur. Une déclaration ne confirme pas l’ouverture réseau.</p>
    }
    <app-questions [questions]="barQuestions()" [selected]="selected()" (pick)="pick($event)" />
    @if (partition(); as parts) {
      <!-- La partition de la question (Camille) : chaque pastille compte et pose son filtre ; l'inconnu en gris, jamais retiré. -->
      <div class="partition" role="group" aria-label="Répartition">
        @for (p of parts; track p.value) {
          <button type="button" class="question" [class.unknown]="p.unknown" [attr.aria-pressed]="p.on" (click)="partitionPick(p.value)">{{ p.value }} · {{ p.count }}</button>
        }
      </div>
    }
    @if (labels().length) {
      <p class="filters small">Filtre posé :
        @for (f of labels(); track f.label) {
          <span class="chip">{{ f.label }} <button type="button" class="link small" [attr.aria-label]="'Retirer le filtre ' + f.label" (click)="drop(f.keys)"><svg viewBox="0 0 12 12" width="10" height="10" aria-hidden="true"><path d="M2 2l8 8M10 2l-8 8" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg></button></span>
        }
      </p>
    }
    @if (session.business() && c.endpoint !== '/spaces/data' && c.endpoint !== '/spaces/capabilities') { <app-scope-note /> }

    <div class="card flush list-surface">
      <div class="tools">
        <input type="search" placeholder="Filtrer" aria-label="Filtrer la liste" [value]="filter()" (input)="rememberFilter($any($event.target).value)" />
        @if (c.matrix; as mx) {
          <div class="segmented" role="group" aria-label="Mode d'affichage">
            <button type="button" [attr.aria-pressed]="mode() === 'liste'" (click)="setMode('liste')">Liste</button>
            <button type="button" [attr.aria-pressed]="mode() === 'matrice'" (click)="setMode('matrice')" [title]="mx.label">Matrice</button>
          </div>
        }
        <span class="muted right">{{ shown().length }} sur {{ rows().length }} {{ c.noun }}</span>
        <!-- Droit serveur : AccessRules.cs, écriture sous /api/objects → contributeur. -->
        @if (c.createRole && createType() && session.can('contributeur')) {
          <a class="btn" routerLink="/objets/nouveau" [queryParams]="{ type: createType() }">{{ c.createLabel ?? 'Nouvel objet' }}</a>
        }
      </div>
      @if (mode() === 'matrice' && c.matrix) {
        <app-matrix-view [rows]="c.matrix.rows" [cols]="c.matrix.cols" [relation]="c.matrix.relation ?? ''" above="370px" />
      } @else {
        <div class="scroll tall" style="--above: 330px">
          <table>
            <tr>
              @for (col of columns(); track col.key) {
                <th [class.num]="col.kind === 'nombre'" [attr.aria-sort]="sortKey() === col.key ? (descending() ? 'descending' : 'ascending') : null">
                  @if (outside(col.role)) { {{ col.label }} <span class="muted small">hors de cette vue</span> }
                  @else { <button type="button" class="sort" (click)="sortBy(col.key)">{{ col.label }}{{ sortKey() === col.key ? (descending() ? ' ↓' : ' ↑') : '' }}</button> }
                </th>
              }
              @if (c.actionsIdKey) { <th></th> }
            </tr>
            @for (r of shown(); track $index) {
              <tr>
                @for (col of columns(); track col.key) {
                  <td [class.num]="col.kind === 'nombre'">
                    @switch (col.kind) {
                      @case ('objet') { <a [routerLink]="['/objets', r[col.idKey!]]"><b>{{ r[col.key] || '(sans nom)' }}</b></a><app-mark [id]="r[col.idKey!]" />
                        @if (c.endpoint === '/spaces/flows') {
                          <div class="muted small">{{ col.idKey === 'sourceId' ? r.sourceType : r.targetType }}</div>
                        }
                      }
                      @case ('nombre') { @if (outside(col.role)) { <span class="muted" title="hors de cette vue">—</span> } @else { <span [class.muted]="!r[col.key]">{{ r[col.key] ?? '–' }}</span> } }
                      @case ('liste') { {{ (r[col.key] ?? []).join(', ') }} }
                      @case ('date') { @if (r[col.key]; as d) { {{ day(d) }} } @else { <span class="muted">–</span> } }
                      @case ('chip') { @if (r[col.key]) { <span class="chip">{{ r[col.key] }}</span> } }
                      @default { {{ r[col.key] || (col.key === 'listeningPorts' ? '—' : '') }} }
                    }
                    @if (col.key === rowMarkColumn() && r.id && r.id !== r[c.columns[0].idKey ?? '']) { <app-mark [id]="r.id" /> }
                  </td>
                }
                @if (c.actionsIdKey; as key) {
                  <td class="actions">
                    <!-- Le nom de la ligne mène déjà à la fiche (F4) : pas de « Contexte » en double. -->
                    <a routerLink="/impact" [queryParams]="{ objet: r[key] }">Analyser l’impact</a>
                    @if (c.lineageLink; as label) { <a [routerLink]="['/parcours', r[key]]">{{ label }}</a> }
                  </td>
                }
              </tr>
            } @empty {
              <tr><td [attr.colspan]="columns().length + 1" class="muted">Rien ne correspond à cette question {{ session.where() }}.</td></tr>
            }
          </table>
        </div>
      }
    </div>
  `,
  styles: [`
    .partition { display: flex; flex-wrap: wrap; gap: 6px; margin: 0 0 10px; }
    .partition .unknown { color: var(--muted, #666); border-style: dashed; }
    .filters { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; margin: 0 0 8px; }
  `],
})
export class ListSpacePage {
  private route = inject(ActivatedRoute);
  /** Les filtres de l'adresse (U21) : ce que le clic d'une barre de tableau de bord a posé. */
  private query = toSignal(this.route.queryParamMap);
  params = computed<Record<string, string>>(() => {
    const q = this.query();
    const out: Record<string, string> = {};
    for (const k of URL_FILTERS) { const v = q?.get(k); if (v !== null && v !== undefined) out[k] = v; }
    return out;
  });
  labels = computed(() => filterLabels(this.params()));
  /** La barre ne montre une question cachée que lorsqu'elle est posée. */
  barQuestions = computed(() => this.scoped().questions.filter((q) => !q.hidden || q.key === this.selected()));
  columns = computed(() => this.scoped().columns.filter((col) => !col.onlyFor || col.onlyFor.includes(this.selected())));
  /** Les pastilles de la partition, comptées sur la question et les autres filtres, sans celui de la partition. */
  partition = computed(() => {
    const p = this.current()?.partition;
    if (!p) return null;
    const others = { ...this.params() };
    delete others[p.param];
    const base = this.rows().filter((r) => (!this.current()?.filter || this.current()!.filter!(r)) && matchesParams(others, r));
    return p.values.map((value) => ({ value, count: base.filter((r) => r[p.field] === value).length, unknown: value === p.unknown, on: this.params()[p.param] === value }))
      .filter((x) => x.count > 0 || x.unknown);
  });
  private api = inject(Api);
  private router = inject(Router);
  session = inject(Session);
  /** Colonne où s'affiche la marque de la ligne elle-même (un flux) : la première qui n'est pas un objet lié. */
  rowMarkColumn = computed(() => this.scoped().columns.find((col) => col.kind !== 'objet')?.key ?? '');
  config = input.required<SpaceConfig>();
  /** La configuration, sans les colonnes et questions d'infrastructure pour un accès sans elle (maquette périmètre, §2). */
  scoped = computed<SpaceConfig>(() => {
    const c = this.config();
    if (!this.session.business()) return c;
    // Une question qui compte un type hors du périmètre de la vue n'a pas de réponse ici : elle est retirée.
    return { ...c, lead: c.leadBusiness ?? c.lead, columns: c.columns.filter((x) => !x.infra),
      questions: c.questions.filter((q) => !q.infra && !this.outside(q.role)) };
  });

  /** Le rôle est-il hors du périmètre de la vue ? Son compte serait un 0 de découpe, pas un fait. */
  outside(role?: string): boolean {
    return !!role && this.session.horsVue().includes(role);
  }
  /** Question présélectionnée par l'adresse (?question=…), pour arriver depuis l'accueil ou un lien partagé. */
  question = input<string>();

  rows = signal<any[]>([]);
  selected = signal('');
  filter = computed(() => this.query()?.get('filtre') ?? '');
  mode = computed(() => this.scoped().matrix && this.query()?.get('mode') === 'matrice' ? 'matrice' : 'liste');

  rememberFilter(filtre: string) {
    this.router.navigate([], { queryParams: { filtre: filtre || null }, queryParamsHandling: 'merge', replaceUrl: true });
  }
  setMode(mode: string) {
    this.router.navigate([], { queryParams: { mode }, queryParamsHandling: 'merge', replaceUrl: true });
  }
  sortKey = signal('');
  descending = signal(true);
  /** Clé du premier type portant le rôle de l'espace, lue dans le métamodèle ; vide tant qu'elle n'est pas connue. */
  createType = signal('');

  private current = computed(() => this.scoped().questions.find((q) => q.key === this.selected()));

  shown = computed(() => {
    const q = this.current();
    const needle = this.filter().trim().toLowerCase();
    const keys = this.config().searchKeys;
    const params = this.params();
    let rows = this.rows().filter((r) => (!q?.filter || q.filter(r)) && matchesParams(params, r) && (!needle || keys.some((k) => String(r[k] ?? '').toLowerCase().includes(needle))));
    const key = this.sortKey();
    if (key) {
      const sign = this.descending() ? -1 : 1;
      rows = [...rows].sort((a, b) => sign * compare(a[key], b[key]));
    }
    return rows;
  });

  constructor() {
    effect(() => {
      const c = this.config();
      this.api.get(c.endpoint).then((rows) => this.rows.set(rows));
    });
    effect(() => {
      const role = this.config().createRole;
      this.createType.set('');
      if (role) this.api.get('/metamodel').then((m) => this.createType.set(firstTypeWith(m, role)));
    });
    effect(() => {
      // Les anciennes adresses d'EV-22 (?question=hors-support…) ouvrent la question unique et sa pastille.
      const alias = QUESTION_ALIASES[this.question() ?? ''];
      if (alias) this.router.navigate([], { queryParams: alias, replaceUrl: true });
    });
    effect(() => {
      const c = this.scoped();
      const wanted = c.questions.find((q) => q.key === this.question()) ?? c.questions[0];
      this.selected.set(wanted.key);
      const key = this.query()?.get('tri');
      this.sortKey.set(key && c.columns.some(col => col.key === key) ? key : wanted.sort ?? '');
      this.descending.set(this.query()?.get('ordre') !== 'asc');
    });
  }

  pick(key: string): void {
    const to = (this.config().questions as SpaceQuestion[]).find((q) => q.key === key)?.to;
    if (to) {
      this.router.navigate([to]);
      return;
    }
    this.router.navigate([], { queryParams: { question: key, filtre: this.filter() || null, mode: this.mode() }, replaceUrl: true }); // l'adresse porte la question : le lien se partage
  }

  partitionPick(value: string): void {
    const p = this.current()?.partition;
    if (!p) return;
    const same = this.params()[p.param] === value;
    this.router.navigate([], { queryParams: { [p.param]: same ? null : value }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  drop(keys: string[]): void {
    this.router.navigate([], { queryParams: Object.fromEntries(keys.map((k) => [k, null])), queryParamsHandling: 'merge', replaceUrl: true });
  }

  day(iso: string): string { const [y, m, d] = iso.split('-'); return `${d}/${m}/${y}`; }

  sortBy(key: string): void {
    const ordre = this.sortKey() === key && this.descending() ? 'asc' : 'desc';
    this.router.navigate([], { queryParams: { tri: key, ordre }, queryParamsHandling: 'merge', replaceUrl: true });
  }
}

function compare(a: unknown, b: unknown): number {
  if (typeof a === 'number' || typeof b === 'number') return (Number(a) || 0) - (Number(b) || 0);
  return String(a ?? '').localeCompare(String(b ?? ''), 'fr', { numeric: true });
}
