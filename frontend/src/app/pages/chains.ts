import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { Api, Brief } from '../api';
import { Session } from '../session';
import { ObjectSearch } from '../object-search';
import { ScopeNote } from '../scope-note';
import { LAYER_LABELS, impactTileText, mergedItems, NO_LAYER, OFF_CHAIN, type StepItem, type CellLine, carriesImpact, cellLine, chainDomains, chainQuery, choosableLayers, domainQuery, emptyText, hueOf, layerQuery, moreDirectText, objectQuery, offMark, offTouchText, openChain, SHOWN_DIRECT, stepsByChain, tabMark, touchedSummary, viaText } from '../chains-reading';

interface Column { id: string; name: string; kind: string; capabilities: StepItem[]; layers: Record<string, StepItem[]>; }
interface Chain { id: string; name: string; hasSteps: boolean; ordered: boolean; columns: Column[]; whole: Column | null; }
interface OffChain { id: string; name: string; nature: string | null; topCapability: string | null; hasSteps?: boolean; }
interface Grid {
  serversAvailable: boolean; natureKnown: boolean; layers: string[]; domains: { id: string; name: string }[];
  domainOf: Record<string, string>; chains: Chain[]; offChain: OffChain[];
}
interface Touched { chainId: string; columnId: string; via: StepItem[]; }
interface Impact { object: Brief; layer: string | null; steps: Touched[]; offChain: string[]; offChainSteps: { processId: string; stepName: string | null; via: StepItem[] }[]; }

/**
 * Chaînes et processus (EV-06, maquette `maquette-chaines-couches-impact-camille`, reprise selon
 * `review-chaines-0.15.32-camille` §4.1, §4.2). Une chaîne à la fois, en onglets (plus « Hors chaîne ») ; ses étapes en
 * chevrons, les capacités toujours dessous, puis une couche au choix (« Aucune » par défaut) en une ligne de noms
 * dédoublonnés. Un objet désigné marque les onglets et les étapes qu'il touche. Un tableau HTML (§6) : les chevrons et
 * les cartes sont du style. Chaîne, couche, objet et domaine sont dans l'adresse : le lien se partage (C10).
 */
@Component({
  imports: [RouterLink, NgTemplateOutlet, ObjectSearch, ScopeNote],
  // Impression en paysage (C13, recette de la 0.15.39) : en portrait, un nom d'étape débordait de la pointe du chevron.
  host: { class: 'print-landscape sl-page', '(document:keydown.escape)': 'onEscape()', '(document:keydown)': 'onArrow($event)' },
  template: `
    @if (grid(); as g) {
      @if (g.chains.length === 0 && g.offChain.length === 0) { <h1>Chaînes et processus</h1><p>Aucune chaîne de valeur {{ session.where() }}.</p>
        @if (editor()) { <p class="no-print"><a class="btn" routerLink="/processus/nouveau">+ Nouveau processus</a></p> } }
      @else {
        <!-- Diapositive (EV-09, maquette §3) : la nature en petites capitales et les points d'avancement, le titre, les
             réglages en deux pastilles en haut à droite ; ← → passent d'une chaîne à l'autre. -->
        <header class="sl-head">
          <div class="sl-titles">
            <p class="sl-kicker">{{ open() === OFF ? 'Processus' : 'Chaîne de valeur' }}
              <span class="sl-dots no-print" role="tablist" aria-label="Chaînes de valeur">
                @for (id of order(); track id) {
                  <button type="button" role="tab" class="sl-dot" [class.on]="open() === id" [class.hit]="!!mark(id) || (id === OFF && !!offTabMark())"
                    [attr.aria-selected]="open() === id" [attr.aria-label]="nameOf(id)" [title]="nameOf(id)" (click)="setChain(id)"></button>
                }
              </span>
            </p>
            <h1 class="sl-title">{{ openedChain()?.name ?? (g.offChain.length + (session.apercu() ? ' processus hors des chaînes de cette vue' : ' processus hors de toute chaîne')) }}</h1>
            @if (openedChain(); as c) {
              @if (!c.hasSteps) { <p class="sl-sub">Étapes non renseignées : l'ordre affiché n'est pas un enchaînement</p> }
              @else if (!c.ordered) { <p class="sl-sub">Ordre incomplet : l'ordre affiché n'est pas un enchaînement</p> }
            }
            <p class="print">Couche : {{ label(layer()) }}</p>
          </div>
          <div class="sl-pills no-print">
            @if (editor()) { <a class="sl-pill" routerLink="/processus/nouveau"><b>+ Nouveau processus</b></a> }
            <label class="sl-pill">Sous les étapes
              <select (change)="setLayer($any($event.target).value)" aria-label="Afficher sous les étapes">
                @for (l of layers(); track l) { <option [value]="l" [selected]="layer() === l">{{ label(l) }}</option> }
              </select>
            </label>
            @if (impact(); as im) {
              <span class="sl-pill sl-pill-hit">Impact de <b>{{ im.object.name }}</b>
                <button type="button" class="sl-x" aria-label="Effacer l'objet désigné" (click)="designate(null)"></button></span>
            } @else {
              <span class="sl-pill sl-search"><app-object-search placeholder="Impact de…" [types]="searchTypes()" [showAll]="false" (picked)="designate($event.id)" /></span>
            }
          </div>
        </header>
        <!-- Q6 (répétition DICT) : la bande ne parle des serveurs que si l'on a demandé les serveurs. -->
        @if (!g.serversAvailable && layer() === 'serveurs') { <app-scope-note text="Serveurs non affichés pour votre accès." /> }
        @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
        @if (missing()) { <div class="note" role="status">L'objet désigné n'existe pas, ou n'est pas visible pour votre accès. Demandez l'accès à l'administrateur du référentiel.</div> }

        <!-- Impact : une seule phrase, dans une tuile flottante (maquette §3, 6) ; la fiche et l'analyse à côté. -->
        @if (impact(); as im) {
          <div class="sl-tile" role="status">
            <span class="sl-tile-dot" aria-hidden="true"></span>
            <b>@if (im.layer) { {{ tileText() }} } @else { Les étapes touchées se lisent à partir d'un serveur, d'une application ou d'un projet. }</b>
            <!-- Ce que la tuile ne compte pas : ce qui dépend de l'objet par les flux (Haussman, 30/11). -->
            <span class="sl-tile-links no-print">Ce qui en dépend par les flux : <a routerLink="/impact" [queryParams]="{ objet: im.object.id }">Analyser l'impact</a> · <a [routerLink]="['/objets', im.object.id]">Ouvrir la fiche</a></span>
          </div>
        }

        @if (openedChain(); as c) {
          <section class="sl-chain" role="tabpanel" [attr.aria-label]="c.name" [class.sl-impact]="!!impact()?.layer">
            <ol class="sl-grid" [style.grid-template-columns]="gridCols(c)">
              @for (s of columnsOf(c); track s.id; let i = $index) {
                <li class="sl-col" [class.whole]="s.kind === 'toute'" [class.hit]="isTouched(c.id, s.id)"
                  [class.dim]="!!impact()?.layer && s.kind !== 'toute' && !isTouched(c.id, s.id)">
                  @if (s.kind === 'toute') {
                    <button type="button" class="sl-whole" [id]="'etape-' + s.id" (click)="openPanel(c.id, s.id)">Pour toute la chaîne</button>
                  } @else if (c.hasSteps) {
                    <button type="button" class="sl-step" [class.chev]="c.ordered" [id]="'etape-' + s.id" (click)="openPanel(c.id, s.id)">
                      <span class="sl-num" aria-hidden="true">{{ i + 1 }}</span><span class="sl-step-name">{{ s.name }}</span>
                    </button>
                  } @else {
                    <button type="button" class="sl-capstep" [id]="'etape-' + s.id" [style.--fond]="fond(s.id)" [style.--trait]="trait(s.id)"
                      [class.faded]="faded(s.id)" (click)="openPanel(c.id, s.id)">{{ s.name }}</button>
                  }
                  @if (touch(c.id, s.id); as t) { <span class="sl-badge">touchée</span> }
                  @if (c.hasSteps) {
                    @for (k of s.capabilities; track k.id) {
                      <a class="sl-cap" [routerLink]="['/objets', k.id]" [style.--fond]="fond(k.id)" [style.--trait]="trait(k.id)" [class.faded]="faded(k.id)">{{ k.name }}</a>
                    } @empty { <p class="sl-gap">Aucune capacité ne sert cette étape</p> }
                  }
                  @if (layer() !== NONE) { <ng-container *ngTemplateOutlet="lineTpl; context: { $implicit: s }" /> }
                </li>
              }
            </ol>
          </section>
          <footer class="sl-foot no-print">
            @if (domainsShown().length) {
              <ul class="sl-legend" aria-label="Domaines de la chaîne">
                @for (d of domainsShown(); track d.id) {
                  <li><button type="button" class="dom" [class.off]="domain() && domain() !== d.id" [attr.aria-pressed]="domain() === d.id" (click)="setDomain(d.id)"><span class="sq" [style.background]="trait(d.id)" aria-hidden="true"></span>{{ d.name }}</button></li>
                }
              </ul>
            }
            <span class="sl-hint"><kbd>←</kbd> <kbd>→</kbd> autre chaîne · clic sur une étape : son détail · <kbd>F</kbd> plein écran</span>
          </footer>
        } @else if (open() === OFF) {
          <section class="sl-off" role="tabpanel" aria-label="Processus hors de toute chaîne">
            @if (g.natureKnown) {
              <h2>Pilotage et support : hors chaîne par nature</h2>
              <ul class="sl-plist">@for (p of offSupport(); track p.id) { <ng-container *ngTemplateOutlet="offItem; context: { $implicit: p, attach: false }" /> }</ul>
              <h2>Métier, hors des chaînes de valeur</h2>
              <ul class="sl-plist">@for (p of offOther(); track p.id) { <ng-container *ngTemplateOutlet="offItem; context: { $implicit: p, attach: true }" /> }</ul>
            } @else {
              <ul class="sl-plist">@for (p of g.offChain; track p.id) { <ng-container *ngTemplateOutlet="offItem; context: { $implicit: p, attach: false }" /> }</ul>
            }
          </section>
          <footer class="sl-foot no-print"><span></span><span class="sl-hint"><kbd>←</kbd> <kbd>→</kbd> autre chaîne · <kbd>F</kbd> plein écran</span></footer>
        }

        <!-- Diapositive d'une étape (maquette §4) : tout ce qu'elle mobilise, en grand ; ← → étape voisine, Échap revient. -->
        @if (panelCol(); as pc) {
          <div class="sl-stepslide" role="dialog" aria-modal="true" [attr.aria-label]="pc.col.name + ', ce que l\\'étape mobilise'">
            <header class="sl-head">
              <div class="sl-titles">
                <p class="sl-kicker">@if (pc.col.kind === 'toute') { Pour toute la chaîne } @else { Étape {{ pc.index + 1 }} sur {{ pc.count }} } · {{ pc.chain.name }}</p>
                <h1 class="sl-title">{{ pc.col.kind === 'toute' ? 'Pour toute la chaîne' : pc.col.name }}</h1>
              </div>
              <div class="sl-pills"><button type="button" class="ghost" (click)="panel.set(null)">Revenir à la chaîne</button></div>
            </header>
            <div class="sl-layers">
              @for (l of panelLayers(); track l) {
                <section class="sl-layer">
                  <h2>{{ label(l) }}</h2>
                  <ul class="sl-plist">
                    @for (m of merged(pc.col.layers[l]); track m.item.id; let i = $index) {
                      <li><a [routerLink]="[l === 'processus' ? '/processus' : '/objets', m.item.id]">{{ m.item.name }}</a>@if (m.via) { <span class="via">{{ m.via }}</span> }@if (l === 'applications' || l === 'serveurs') { <a class="act" routerLink="/impact" [queryParams]="{ objet: m.item.id }">Analyser l'impact</a> }</li>
                    } @empty { <li class="sl-gap">{{ emptyOf(l) }}</li> }
                  </ul>
                </section>
              }
            </div>
            <footer class="sl-foot"><span></span><span class="sl-hint"><kbd>←</kbd> <kbd>→</kbd> étape voisine · <kbd>Échap</kbd> revenir à la chaîne</span></footer>
          </div>
        }

        <!-- « + N » ouvre un tiroir latéral (maquette §4) au lieu de déplier sur place. -->
        @if (drawer(); as dr) {
          <aside class="sl-drawer" role="dialog" [attr.aria-label]="dr.title">
            <div class="sl-drawer-head"><b>{{ dr.title }}</b><button type="button" class="ghost" (click)="drawer.set(null)">Fermer</button></div>
            <ul class="sl-plist">
              @for (i of dr.items; track i.id) {
                <li><ng-container *ngTemplateOutlet="nameTpl; context: { $implicit: i, col: dr.col }" />@if (via(i); as v) { <span class="via">{{ v }}</span> }</li>
              }
            </ul>
          </aside>
        }
      }
    } @else if (error()) {
      <h1>Chaînes et processus</h1><div class="error" role="alert">{{ error() }}</div>
    } @else {
      <div aria-busy="true" aria-label="Chargement des chaînes">
        <section class="card skeleton"><div class="bar title"></div><div class="row-bars">@for (b of [1, 2, 3, 4]; track b) { <div class="bar tall"></div> }</div></section>
      </div>
    }

    <!-- Un processus hors chaîne : son nom, sa capacité, ce que l'impact y touche (E9). -->
    <ng-template #offItem let-p let-attach="attach">
      <li [class.hit]="touchedOff().includes(p.id)">
        <!-- Livraison 2 du lot 3 (PO, 01/12 ; Haussman, (a)) : le nom d'un processus à étapes ouvre la vue en couloirs, comme le DICT. -->
        <a [routerLink]="p.hasSteps ? ['/processus', p.id, 'couloirs'] : ['/processus', p.id]">{{ p.name }}</a>
        @if (p.topCapability) { <span class="via">{{ p.topCapability }}@if (attach && editor()) {<span class="no-print"> · <a [routerLink]="['/objets', p.id]">Rattacher</a></span>}</span> }
        @if (offHit(p.id); as h) { <b class="sl-ohit">● touché : {{ h }}</b> }
        @if (p.hasSteps) { <a class="act no-print" [routerLink]="['/processus', p.id]" [attr.aria-label]="'Vue en cartes de ' + p.name">cartes</a> }
      </li>
    </ng-template>

    <!-- Un nom de la couche : pastille ; un processus ouvre son écran ; tout autre objet est désigné, par l'adresse. Le
         porteur de l'impact est en jaune doux (maquette §3, 6) ; l'objet désigné lui-même est encadré. -->
    <ng-template #nameTpl let-i let-s="col">
      @if (layer() === 'processus') {
        <a class="sl-app" [class.faded]="faded(i.capability)" [routerLink]="['/processus', i.id]">{{ i.name }}</a>
      } @else {
        <a class="sl-app" [class.faded]="faded(i.capability)" [class.carrier]="carries(s.id, i.id)" [class.designated]="impact()?.object?.id === i.id"
          [routerLink]="[]" [queryParams]="designation(i.id)" queryParamsHandling="merge" [replaceUrl]="true">{{ i.name }}</a>
      }
    </ng-template>

    <!-- Couche sous une étape : pastilles dédoublonnées, directes d'abord ; le reste derrière « + N » (tiroir). -->
    <ng-template #lineTpl let-s>
      @let line = lineOf(s);
      @if (line.direct.length || line.indirect.length) {
        <div class="sl-apps">
          @for (i of directShown(s.id, line.direct); track i.id) { <ng-container *ngTemplateOutlet="nameTpl; context: { $implicit: i, col: s }" /> }
          @if (moreDirect(s.id, line.direct.length); as m) { <button type="button" class="link sl-more" (click)="openDrawer(s, label(layer()), line.direct)">{{ m }}</button> }
          @for (gr of line.indirect; track gr.kind) {
            <button type="button" class="link sl-more" (click)="openDrawer(s, gr.label, gr.items)">+ {{ gr.items.length }} {{ gr.label }}</button>
            <span class="print sl-printed">{{ gr.label }} : {{ names(gr.items) }}</span>
          }
        </div>
      } @else {
        <p class="sl-gap">{{ empty().text }}@if (empty().link && editor()) {<span class="no-print"> · <a [routerLink]="['/objets', s.kind === 'capacite' ? s.id : s.capabilities[0]?.id ?? s.id]">Renseigner</a></span>}</p>
      }
    </ng-template>
  `,
  // Styles de la diapositive : feuille commune `slides.css` (EV-09), partagée avec l'écran du processus.
  styles: `:host { display: block; }`,
})
export class ChainsPage {
  private api = inject(Api);
  private router = inject(Router);
  session = inject(Session);
  readonly NONE = NO_LAYER;
  readonly OFF = OFF_CHAIN;
  /** Réglages portés par l'adresse (`?chaine=`, `?couche=`, `?objet=`, `?domaine=`). */
  chaine = input<string>();
  couche = input<string>();
  objet = input<string>();
  domaine = input<string>();

  grid = signal<Grid | null>(null);
  impact = signal<Impact | null>(null);
  /** Objet désigné par l'adresse, introuvable ou hors du périmètre de l'accès (revue du 28/11) : on le dit. */
  missing = signal(false);
  error = signal('');
  meta = signal<any>(null);
  panel = signal<{ chainId: string; columnId: string } | null>(null);
  expanded = signal<Set<string>>(new Set());

  /** Couches du panneau d'étape : toutes celles que l'API sert, capacités comprises. */
  panelLayers = computed(() => this.grid()?.layers ?? ['capacites', 'processus', 'applications', 'projets']);
  layers = computed(() => choosableLayers(this.panelLayers()));
  layer = computed(() => (this.couche() && this.layers().includes(this.couche()!) ? this.couche()! : NO_LAYER));
  domain = computed(() => this.domaine() ?? null);
  empty = computed(() => emptyText(this.layer()));
  /** Recherche limitée aux serveurs, applications et projets (et sans serveurs pour le lecteur « métier »). */
  searchTypes = computed(() => {
    const m = this.meta();
    if (!m) return [];
    const servers = this.grid()?.serversAvailable ?? false;
    return (m.objectTypes as any[]).filter((t) => t.roles.includes('application') || t.roles.includes('projet')
      || (servers && (t.concept === 'Node' || t.concept === 'Device'))).map((t) => t.key);
  });
  touchedSteps = computed(() => stepsByChain(this.impact()?.layer ? this.impact()!.steps : []));
  touchedChains = computed(() => new Set((this.impact()?.steps ?? []).map((t) => t.chainId)));
  open = computed(() => {
    const g = this.grid();
    return g ? openChain(g.chains.map((c) => c.id), this.chaine(), this.touchedSteps(), g.offChain.length > 0, this.touchedOff().length > 0) : null;
  });
  openedChain = computed(() => this.grid()?.chains.find((c) => c.id === this.open()) ?? null);
  touchedOff = computed(() => this.impact()?.offChain ?? []);
  offTabMark = computed(() => offMark(this.touchedOff().length));
  offSupport = computed(() => (this.grid()?.offChain ?? []).filter((p) => p.nature === 'support' || p.nature === 'pilotage'));
  offOther = computed(() => (this.grid()?.offChain ?? []).filter((p) => p.nature !== 'support' && p.nature !== 'pilotage'));
  /** Domaines de la chaîne affichée, dans l'ordre de la carte des capacités (§4.4). */
  domainsShown = computed(() => {
    const g = this.grid(), c = this.openedChain();
    return g && c ? chainDomains(this.columnsOf(c), g.domainOf, g.domains) : [];
  });
  summary = computed(() => {
    const im = this.impact();
    return im ? touchedSummary(im.object.name, im.object.typeLabel, im.steps.length, this.touchedChains().size, this.touchedOff().length) : '';
  });

  constructor() {
    this.api.get('/metamodel').then((m) => this.meta.set(m)).catch(() => {});
    this.api.get('/chaines').then((g) => this.grid.set(g)).catch((e) => this.error.set((e as Error).message));
    effect(() => {
      const id = this.objet();
      if (!id) { this.impact.set(null); this.missing.set(false); return; }
      this.missing.set(false);
      this.api.get(`/chaines/impact/${encodeURIComponent(id)}`).then((r) => this.impact.set(r)).catch(() => { this.impact.set(null); this.missing.set(true); });
    });
  }

  label(l: string): string { return LAYER_LABELS[l] ?? l; }
  via = viaText;
  /** Diapositive d'une étape : une ligne par objet, « via A, B » (E2). */
  merged = mergedItems;
  names(items: StepItem[]): string { return items.map((i) => i.name).join(', '); }
  emptyOf(l: string): string { return emptyText(l).text; }
  offHit(processId: string): string {
    return (this.impact()?.offChainSteps ?? []).filter((t) => t.processId === processId).map(offTouchText).join(' ; ');
  }
  /** « Rattacher » et « Renseigner » : pour qui peut modifier, jamais pour le lecteur ni à l'impression (E7). */
  editor = computed(() => this.session.can('contributeur'));
  mark(chainId: string): string | null { return tabMark(this.touchedSteps().get(chainId) ?? 0); }

  columnsOf(c: Chain): Column[] { return c.whole ? [...c.columns, c.whole] : c.columns; }
  /** Colonnes de la diapositive : les étapes à parts égales, « Pour toute la chaîne » un peu plus étroite (planche). */
  gridCols(c: Chain): string { return `repeat(${c.columns.length}, minmax(0, 1fr))${c.whole ? ' minmax(0, .85fr)' : ''}`; }
  lineOf(s: Column): CellLine { return cellLine(s.layers[this.layer()] ?? [], this.layer()); }

  private key(col: string, part: string): string { return `${col}|${this.layer()}|${part}`; }
  isExpanded(col: string, part: string): boolean { return this.expanded().has(this.key(col, part)); }
  directShown(col: string, items: StepItem[]): StepItem[] {
    return this.isExpanded(col, 'direct') ? items : items.slice(0, SHOWN_DIRECT);
  }
  moreDirect(col: string, count: number): string | null {
    return this.isExpanded(col, 'direct') ? null : moreDirectText(count);
  }
  expand(col: string, part: string): void { this.expanded.update((s) => new Set(s).add(this.key(col, part))); }

  private hue(cap: string | undefined | null): string | null {
    const g = this.grid();
    if (!g || !cap) return null;
    const top = g.domainOf[cap] ?? cap;
    return hueOf(g.domains.findIndex((d) => d.id === top));
  }
  fond(cap?: string | null): string | null { const h = this.hue(cap); return h ? `var(--dom-${h}-fond)` : null; }
  trait(cap?: string | null): string | null { const h = this.hue(cap); return h ? `var(--dom-${h}-trait)` : null; }
  texte(cap?: string | null): string | null { const h = this.hue(cap); return h ? `var(--dom-${h}-texte)` : null; }
  faded(cap?: string | null): boolean {
    const d = this.domain();
    if (!d || !cap) return false;
    return (this.grid()?.domainOf[cap] ?? cap) !== d;
  }

  touch(chainId: string, columnId: string): Touched | undefined {
    return this.impact()?.steps.find((t) => t.chainId === chainId && t.columnId === columnId);
  }
  isTouched(chainId: string, columnId: string): boolean { return !!this.touch(chainId, columnId); }

  panelOf(chainId: string): Column | null {
    const p = this.panel();
    if (!p || p.chainId !== chainId) return null;
    const c = this.grid()?.chains.find((x) => x.id === chainId);
    return c ? this.columnsOf(c).find((s) => s.id === p.columnId) ?? null : null;
  }
  openPanel(chainId: string, columnId: string): void {
    const p = this.panel();
    this.panel.set(p?.chainId === chainId && p.columnId === columnId ? null : { chainId, columnId });
  }

  /** Échap : ferme le panneau d'étape et rend le focus à son en-tête ; sans panneau, efface l'objet désigné. */
  onEscape(): void {
    if (this.drawer()) { this.drawer.set(null); return; }
    const p = this.panel();
    if (p) {
      this.panel.set(null);
      setTimeout(() => document.getElementById('etape-' + p.columnId)?.focus());
    } else if (this.objet()) {
      this.designate(null);
    }
  }

  private go(params: Record<string, string | null>): void {
    this.router.navigate([], { queryParams: params, queryParamsHandling: 'merge', replaceUrl: true });
  }
  setChain(id: string): void { this.panel.set(null); this.go(chainQuery(id)); }
  setLayer(l: string): void { this.go(layerQuery(l)); }
  designate(id: string | null): void { this.panel.set(null); this.go(objectQuery(id)); }
  /** Clic sur un nom de la ligne : il désigne l'objet, par l'adresse (lien et non bouton : le « · » reste collé au nom). */
  designation = objectQuery;
  /** Le nom porte-t-il l'impact sous cette étape : l'objet désigné lui-même, ou un maillon de son chemin (§4.3). */
  carries(columnId: string, itemId: string): boolean {
    const im = this.impact();
    return !!im && carriesImpact(itemId, im.object.id, this.touch(this.open() ?? '', columnId)?.via ?? []);
  }
  setDomain(id: string): void { this.go(domainQuery(this.domain(), id)); }

  // ------------------------------------------------------------------ Diapositive (EV-09, maquette §3 et §4)

  /** Les chaînes dans l'ordre, puis « Hors chaîne » : ← → les parcourent comme des diapositives. */
  order = computed(() => {
    const g = this.grid();
    return g ? [...g.chains.map((c) => c.id), ...(g.offChain.length ? [OFF_CHAIN] : [])] : [];
  });
  nameOf(id: string): string {
    return id === OFF_CHAIN ? `Hors chaîne (${this.grid()?.offChain.length ?? 0})` : this.grid()?.chains.find((c) => c.id === id)?.name ?? '';
  }
  /** La phrase de la tuile d'impact : « VM-FACT-01 touche 3 étapes sur 4 » sur la chaîne ouverte, sinon le résumé. */
  tileText = computed(() => {
    const im = this.impact(), c = this.openedChain();
    if (!im || !c || !im.layer) return this.summary();
    const steps = c.columns.filter((s) => this.isTouched(c.id, s.id)).length;
    return steps ? impactTileText(im.object.name, steps, c.columns.length, im.layer) : this.summary();
  });
  /** Étape ouverte en diapositive, avec son rang, pour « Étape 2 sur 4 » et ← →. */
  panelCol = computed(() => {
    const p = this.panel(), c = this.grid()?.chains.find((x) => x.id === p?.chainId);
    if (!p || !c) return null;
    // E1 (recette du 29/11) : « Pour toute la chaîne » n'est pas une étape : pas de numéro, pas comptée ; ← → y mènent.
    const cols = this.columnsOf(c), index = cols.findIndex((x) => x.id === p.columnId);
    return index < 0 ? null : { chain: c, col: cols[index], index, count: c.columns.length };
  });
  /** Tiroir « + N » : la liste complète d'une couche sous une étape. */
  drawer = signal<{ title: string; items: StepItem[]; col: Column } | null>(null);
  openDrawer(col: Column, group: string, items: StepItem[]): void {
    this.drawer.set({ title: `${col.kind === 'toute' ? 'Pour toute la chaîne' : col.name} · ${group}`, items, col });
  }

  /** ← → : étape voisine dans la diapositive d'étape, sinon chaîne voisine ; jamais dans un champ de saisie. */
  onArrow(e: KeyboardEvent): void {
    if ((e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') || e.altKey || e.ctrlKey || e.metaKey) return;
    const t = e.target as HTMLElement | null;
    if (t?.closest?.('input, textarea, select, [contenteditable="true"]')) return;
    const dir = e.key === 'ArrowRight' ? 1 : -1;
    const pc = this.panelCol();
    if (pc) {
      const cols = this.columnsOf(pc.chain), next = cols[pc.index + dir];
      if (next) this.panel.set({ chainId: pc.chain.id, columnId: next.id });
    } else {
      const ids = this.order(), at = ids.indexOf(this.open() ?? ''), next = ids[at + dir];
      if (next) this.setChain(next);
    }
    e.preventDefault();
  }
}
