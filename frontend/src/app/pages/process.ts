import { ProcessPassages } from './process-passages';
import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Api } from '../api';
import { Session } from '../session';
import { ScopeNote } from '../scope-note';
import { EMPTY_HINT, EMPTY_OTHER, EMPTY_OTHER_LINK } from '../step-form';
import { type FlowColumn, nonLinear, automaticText, cellLabel } from '../lanes-reading';
import { DATA_ROWS, type StepItem, dataRow, firstHosts, hueOf, noPlaceText, phaseApps, phaseHosts, triggerText, viaText } from '../chains-reading';

interface Column extends FlowColumn { id: string; name: string; kind: string; layers: Record<string, StepItem[]>; steps?: Column[]; automatic?: boolean; automaticLabel?: string | null; }
interface Place { kind: string; parentId: string; parentName: string; columnId: string; columnName: string; via: string | null; }
interface Detail {
  id: string; name: string; hasSteps: boolean; ordered: boolean; columns: Column[]; places: Place[];
  offChain: { nature: string | null; topCapability: string | null } | null;
  services: StepItem[]; capabilities: StepItem[]; triggers: StepItem[];
}

/**
 * Un processus sur son propre écran, en diapositive (EV-09 bloc 2, planche `3-apres-dict`, maquette §3 et §9). En tête : la
 * nature en petites capitales et le domaine en pastille, le titre, puis où il se place (chaîne › étape, ou sa capacité « hors de
 * toute chaîne de valeur »). Une bande « Démarre » / « Produit » (déclencheur, service rendu). Une carte par étape : qui, ce qui
 * entre, ce qui sort (« lu » et « écrit » au survol), l'application, où elle tourne (nuage : chez l'éditeur ; empilement :
 * serveur). Le lecteur « métier » n'a pas « Tourne sur » (C9).
 * Styles : feuille commune `slides.css`.
 */
@Component({
  imports: [ProcessPassages, RouterLink, NgTemplateOutlet, ScopeNote],
  // Impression en paysage (C13, recette de la 0.15.39).
  host: { class: 'print-landscape sl-page', '[class.sl-five]': 'five()' },
  template: `
    @if (detail(); as d) {
      <header class="sl-head">
        <div class="sl-titles">
          <p class="sl-kicker">Processus
            @if (domainOf(d); as dm) { <span class="sl-dom" [style.--trait]="dm.trait" [style.--sur]="dm.sur">{{ dm.name }}</span> }
          </p>
          <h1 class="sl-title">{{ d.name }}</h1>
          <p class="sl-sub">
            @if (d.places.length) {
              @for (p of d.places; track p.parentId + p.columnId; let last = $last) {
                @if (p.kind === 'chaine') {
                  <a routerLink="/chaines" [queryParams]="{ chaine: p.parentId }">{{ p.parentName }}</a> › {{ p.columnName }}
                } @else {
                  <a [routerLink]="['/processus', p.parentId]">{{ p.parentName }}</a> › {{ p.columnName }}
                }
                @if (p.via) { , via {{ p.via }} }
                @if (!last) { · }
              }
            } @else if (d.offChain && d.capabilities.length) {
              Capacité :
              @for (c of d.capabilities; track c.id; let last = $last) {<a [routerLink]="['/objets', c.id]">{{ c.name }}</a>@if (!last) {, } }
              · hors de toute chaîne de valeur
              @if (noPlace().attach && editor()) { <span class="no-print sl-act"> · <a [routerLink]="['/objets', d.id]">Rattacher</a></span> }
            } @else {
              {{ noPlace().text }}@if (noPlace().attach && editor()) { <span class="no-print sl-act"> · <a [routerLink]="['/objets', d.id]">Rattacher</a></span> }
            }
          </p>
          @if (!d.hasSteps) {
            <!-- M11 (§14.3) : même texte, même geste que la vue en couloirs vide. -->
            <div class="sl-empty"><p class="sl-sub">Aucune étape pour l'instant.@if (!blank()) { Ce processus est décrit d'un seul bloc. }</p>
              @if (editor()) { <p class="sl-empty-row no-print"><a class="sl-first" [routerLink]="['/processus', d.id, 'couloirs']" [queryParams]="{ modifier: 1 }">Saisir les étapes</a> <span>{{ emptyHint }}</span></p>
                <p class="empty-other no-print">{{ emptyOther }}<a [routerLink]="['/objets', d.id]" fragment="relations">{{ emptyOtherLink }}</a></p> }</div>
          }
          @else if (!d.ordered) { <p class="sl-sub">Ordre incomplet : l'ordre affiché n'est pas un enchaînement.</p> }
          @if (branched()) { <p class="sl-sub">Suivez les passages indiqués sous chaque nom. Les étapes de même rang appartiennent à des branches distinctes.</p> }
        </div>
        <div class="sl-pills no-print sl-act">
          <!-- M11 : les couloirs toujours, avec ou sans étape ; « Modifier » y passe d'un geste, déjà en mode modification.
               X1 (Camille) : l'en-tête des couloirs, « Modifier » à contour, et dessous les liens. -->
          @if (editor() && !branched() && !api.etat) { <a class="sl-pill ln-mode" [routerLink]="['/processus', d.id, 'couloirs']" [queryParams]="{ modifier: 1 }"><b>Modifier</b></a> }
          <span class="ln-links"><a [routerLink]="['/processus', d.id, 'couloirs']">Vue en couloirs</a> · <a [routerLink]="['/objets', d.id]">Ouvrir la fiche</a></span>
        </div>
      </header>
      @if (!servers()) { <app-scope-note text="Serveurs non affichés pour votre accès." /> }

      @if (d.triggers.length || d.services.length) {
        <div class="sl-band">
          @if (d.triggers.length) {
            <span class="sl-end">Démarre : @for (t of d.triggers; track t.id; let last = $last) {<a [routerLink]="['/objets', t.id]"><b>{{ trigger(t) }}</b></a>@if (!last) {, } }</span>
          }
          <span class="sl-rule" aria-hidden="true"></span>
          @if (d.services.length) {
            <span class="sl-end">Produit : @for (x of d.services; track x.id; let last = $last) {<a [routerLink]="['/objets', x.id]"><b>{{ x.name }}</b></a>@if (!last) {, } }</span>
          }
        </div>
      }

      <!-- Une carte par étape ; chaque rubrique est une rangée de la sous-grille, alignée d'une carte à l'autre. En plein
           écran et à l'impression (E4, Camille 29/11), une rubrique vide disparaît mais garde sa rangée. -->
      <!-- X2 (Camille) : sans étape et sans rien d'autre, pas de carte ; l'invitation à saisir les étapes suffit. -->
      @if (d.hasSteps || !blank()) {
      <ol class="sl-cards" [style.--cols]="cols(d)">
        @for (s of d.columns; track s.id; let i = $index) {
          <li class="sl-card" [class.sl-phase]="s.kind === 'phase' || five()" [style.grid-row]="'span ' + rowCount()">
            @if (d.hasSteps) {
              <div class="sl-card-head">
                <span class="sl-num" aria-hidden="true">{{ s.rank || i + 1 }}</span>
                <div class="step-title">
                  <a [routerLink]="[s.objectOnly || s.gateway ? '/objets' : '/processus', s.id]"><span class="sr">Rang {{ s.rank || i + 1 }} · </span>{{ s.name }}</a>
                  @if (branched() || s.passages?.length || hasPassages(s)) { <app-process-passages [column]="s" /> }
                </div>
              </div>
            } @else {
              <div class="sl-card-head">{{ d.name }}</div>
            }
            <div class="sl-rub sl-who" [class.empty]="!s.layers['qui']?.length && !s.automatic"><div class="sl-who-in">
              @if (s.layers['qui']?.length || s.automatic) {
                <div class="sl-who-list">
                  @for (w of s.layers['qui']; track w.id) { <span class="sl-person"><span class="sl-ini" aria-hidden="true">{{ initials(word(w)) }}</span><a [routerLink]="['/objets', w.id]" [title]="w.name">{{ word(w) }}</a></span> }
                  <!-- R1 (EV-13) : une étape automatique n'a pas d'acteur, ce n'est pas un oubli ; jamais compté comme un acteur. -->
                  @if (s.automatic) { <span class="sl-person sl-auto"><span class="sl-ini" aria-hidden="true"></span>{{ autoText(s.automaticLabel) }}</span> }
                </div>
              } @else { <ng-container *ngTemplateOutlet="gap; context: { $implicit: s.id }" /> }
            </div></div>
            <!-- Q3 (répétition DICT) : la première étape reçoit le déclencheur, la dernière rend le produit, en tête. -->
            <div class="sl-rub" [class.empty]="!cell(s, 'lit').length && !startOf(d, i).length">
              <p class="sl-k">Entre</p>
              <div class="sl-data">
                @for (t of startOf(d, i); track t.id) { <span class="sl-end-pill"><small>déclencheur</small><a [routerLink]="['/objets', t.id]">{{ t.name }}</a></span> }
                @for (x of cell(s, 'lit'); track x.id) { <span [title]="x.name + ' : ' + x.via"><a [routerLink]="['/objets', x.id]">{{ x.via === 'lu et écrit' ? x.name : word(x) }}</a></span> }
                @empty { @if (!startOf(d, i).length) { <ng-container *ngTemplateOutlet="gap; context: { $implicit: s.id }" /> } }
              </div>
            </div>
            <div class="sl-rub" [class.empty]="!cell(s, 'ecrit').length && !endOf(d, i).length">
              <p class="sl-k">Sort</p>
              <div class="sl-data out">
                @for (t of endOf(d, i); track t.id) { <span class="sl-end-pill"><small>produit</small><a [routerLink]="['/objets', t.id]">{{ t.name }}</a></span> }
                @for (x of cell(s, 'ecrit'); track x.id) { <span [title]="x.name + ' : ' + x.via"><a [routerLink]="['/objets', x.id]">{{ word(x) }}</a></span> }
                @empty { @if (!endOf(d, i).length) { <ng-container *ngTemplateOutlet="gap; context: { $implicit: s.id }" /> } }
              </div>
            </div>
            @if (unknownData()) {
              <div class="sl-rub" [class.empty]="!cell(s, 'utilise').length">
                <p class="sl-k">Utilise</p>
                <div class="sl-data">
                  @for (i of cell(s, 'utilise'); track i.id) { <span title="sens non précisé dans le modèle"><a [routerLink]="['/objets', i.id]">{{ i.name }}</a></span> }
                  @empty { <span class="sl-gap">Aucune</span> }
                </div>
              </div>
            }
            <div class="sl-rub" [class.empty]="!(s.layers['applications']?.length)">
              <p class="sl-k">Application</p>
              @for (a of apps(s); track a.id + (a.via ?? '')) {
                <div class="sl-tool"><span><a [routerLink]="['/objets', a.id]">{{ a.name }}</a>@if (via(a); as v) { <small>{{ v }}</small> }</span></div>
              } @empty { <ng-container *ngTemplateOutlet="gap; context: { $implicit: s.id }" /> }
            </div>
            @if (servers()) {
              <div class="sl-rub" [class.empty]="!knownHosts(s)">
                <p class="sl-k">Tourne sur</p>
                @let hs = firstHosts(hosts(s));
                @for (g of hs.shown; track g.host.viaKind + g.host.id + (g.host.viaId ?? '')) {
                  @let h = g.host;
                  @if (h.viaKind === 'inconnu') {
                    <ng-container *ngTemplateOutlet="gap; context: { $implicit: h.viaId }" />
                  } @else {
                    <div class="sl-tool sl-host">
                      @if (h.viaKind === 'editeur') { <span class="sl-cloud" aria-hidden="true"></span> } @else { <span class="sl-rack" aria-hidden="true"></span> }
                      <span>
                        @if (h.viaKind === 'editeur') { @if (h.id) { <a [routerLink]="['/objets', h.id]">chez l'éditeur</a> } @else { chez l'éditeur } }
                        @else { <b>chez nous</b><a class="sl-host-name" [routerLink]="['/objets', h.id]">{{ h.name }}</a> }
                        @if (hostVia(g.apps, s); as v) { <small>{{ v }}</small> }
                      </span>
                    </div>
                  }
                } @empty { <ng-container *ngTemplateOutlet="gap; context: { $implicit: s.id }" /> }
                @if (hs.more) { <p class="sl-more-hosts">et {{ hs.more }} autre{{ hs.more > 1 ? 's' : '' }} : voir la fiche de l'application</p> }
              </div>
            }
          </li>
        }
      </ol>
      }
      @if (hasEmpty(d)) { <p class="sl-hidden-note">Rubriques non renseignées non affichées</p> }
      <footer class="sl-foot sl-help no-print"><span>Qui · ce qui entre · ce qui sort · avec quoi@if (servers()) { · où ça tourne}</span><span class="sl-hint">clic sur une étape : son détail · <kbd>F</kbd> plein écran</span></footer>
    } @else if (error()) {
      <h1>Processus</h1>
      <div class="error" role="alert">{{ error() }}</div>
    } @else {
      <div class="card skeleton" aria-busy="true" aria-label="Chargement du processus">
        @for (k of [1, 2, 3]; track k) { <div class="row-bars">@for (b of [1, 2, 3, 4]; track b) { <div class="bar"></div> }</div> }
      </div>
    }
    <ng-template #gap let-id><span class="sl-gap">Non renseigné@if (editor()) {<span class="no-print sl-act"> · <a [routerLink]="['/objets', id]">Renseigner</a></span>}</span></ng-template>
  `,
  styles: `:host { display: block; } .step-title { min-width:0; overflow-wrap:anywhere } .step-title a { color:inherit }`,
})
export class ProcessPage {
  readonly api = inject(Api);
  private session = inject(Session);
  id = input<string>();
  detail = signal<Detail | null>(null);
  emptyHint = EMPTY_HINT;
  emptyOther = EMPTY_OTHER;
  emptyOtherLink = EMPTY_OTHER_LINK;
  /** Processus sans étape et sans rien d'autre : rien n'est « décrit d'un seul bloc ». */
  blank = computed(() => Object.values(this.detail()?.columns[0]?.layers ?? {}).every((x) => !x.length));
  error = signal('');
  noPlace = computed(() => noPlaceText(this.detail()?.offChain?.nature));
  /** « Rattacher » et « Renseigner » : pour qui peut modifier, jamais pour le lecteur ni à l'impression (E7). */
  branched = computed(() => nonLinear(this.detail()?.columns ?? []));
  editor = computed(() => this.session.can('contributeur'));
  /** Ligne Serveurs (EV-06 point 3) : servie par l'API sauf au lecteur « métier » (décision 012, C17), qui a le bandeau. */
  servers = computed(() => (this.detail()?.columns ?? []).some((c) => 'serveurs' in c.layers));
  /** « Utilise » seulement si le modèle tait le sens d'un accès (E12). */
  unknownData = computed(() => (this.detail()?.columns ?? []).some((c) => dataRow(c.layers['donnees'] ?? [], 'utilise').length > 0));
  /** Quatre à six cartes (DICT en phases, EV-13 R2 ; P7, où les étapes portent plus) : la diapositive se resserre pour tenir à 1920 et sur une page A4. */
  five = computed(() => { const n = this.detail()?.columns.length ?? 0; return n >= 4 && n <= 6; });
  /** Domaine de la capacité, pour la pastille de l'en-tête : couleur et nom du domaine de tête (carte des capacités). */
  private grid = signal<{ domains: { id: string; name: string }[]; domainOf: Record<string, string> } | null>(null);

  constructor() {
    effect(() => {
      const id = this.id();
      this.detail.set(null);
      this.error.set('');
      if (!id) return;
      this.api.get(`/processus/${encodeURIComponent(id)}`).then((d) => this.detail.set(d))
        .catch((e) => this.error.set((e as Error).message));
    });
    this.api.get('/chaines').then((g) => this.grid.set(g)).catch(() => undefined);
  }

  /** Rangées d'une carte : en-tête, qui, entre, sort, [utilise], application, [tourne sur]. */
  rowCount = computed(() => 5 + (this.unknownData() ? 1 : 0) + (this.servers() ? 1 : 0));
  /** Un serveur ou « chez l'éditeur » connu ; « inconnu » ne compte pas. */
  knownHosts(s: Column): boolean { return (s.layers['serveurs'] ?? []).some((h) => h.viaKind !== 'inconnu'); }
  /** Une rubrique au moins est vide : en plein écran et à l'impression, on le dit (E4). */
  /** Q3 : le déclencheur à la première étape, le produit (service rendu) à la dernière ; rien ailleurs. */
  hasPassages(s: Column) { return s.steps?.some(step => step.passages?.length); }
  startOf(d: Detail, i: number): StepItem[] { return !this.branched() && i === 0 ? d.triggers : []; }
  endOf(d: Detail, i: number): StepItem[] { return !this.branched() && i === d.columns.length - 1 ? d.services : []; }
  hasEmpty(d: Detail): boolean {
    return d.columns.some((s, i) => (!s.layers['qui']?.length && !s.automatic) || (!this.cell(s, 'lit').length && !this.startOf(d, i).length)
      || (!this.cell(s, 'ecrit').length && !this.endOf(d, i).length)
      || !s.layers['applications']?.length || (this.servers() && !this.knownHosts(s)));
  }
  autoText = automaticText;
  /** Mot d'une case (Colbert, 62727bf) : celui de la relation, sinon le nom de l'objet (gardé en infobulle). */
  word = cellLabel;
  firstHosts = firstHosts;
  /** Une seule rangée jusqu'à six cartes (EV-13, risque 4 de Colbert ; P7 : Facturer a six étapes) ; au-delà, quatre par rangée. */
  cols(d: Detail): number { const n = d.columns.length; return Math.max(1, n <= 6 ? n : 4); }
  domainOf(d: Detail): { name: string; trait: string; sur: string } | null {
    const g = this.grid(), cap = d.capabilities[0];
    if (!g || !cap) return null;
    // La capacité porte le nom de son domaine (C15) ; sinon, le domaine que l'écran des chaînes lui connaît.
    const top = g.domainOf[cap.id] ?? cap.id;
    let index = g.domains.findIndex((x) => x.name === cap.via);
    if (index < 0) index = g.domains.findIndex((x) => x.id === top);
    const h = hueOf(index);
    return h ? { name: g.domains[index].name, trait: `var(--dom-${h}-trait)`, sur: `var(--dom-${h}-sur)` } : null;
  }
  initials(name: string): string {
    const words = name.split(/[\s'’-]+/).filter((w) => w.length > 2 || /^[A-Z]/.test(w));
    return (words.length > 1 ? words[0][0] + words[1][0] : name.slice(0, 2)).toUpperCase();
  }
  /** Tourne sur : « via {applications} » seulement si la carte en a plusieurs (forme de Camille). */
  hostVia(apps: string[], s: Column): string | null {
    return this.apps(s).length > 1 && apps.length ? `via ${apps.join(', ')}` : null;
  }
  /** Carte de phase (EV-13, R2) : chaque application une fois, par son nom ; une étape garde « via le service ». */
  apps(s: Column): StepItem[] { return s.kind === 'phase' ? phaseApps(s.layers['applications'] ?? []) : s.layers['applications'] ?? []; }
  /** Carte de phase (R2) : chaque serveur une fois, avec ses applications ; une étape garde une ligne par application. */
  hosts(s: Column): { host: StepItem; apps: string[] }[] {
    const all = s.layers['serveurs'] ?? [];
    return s.kind === 'phase' ? phaseHosts(all) : all.map((h) => ({ host: h, apps: h.via ? [h.via] : [] }));
  }

  cell(s: Column, l: string): StepItem[] {
    return l in DATA_ROWS ? dataRow(s.layers['donnees'] ?? [], l) as StepItem[] : s.layers[l] ?? [];
  }
  /** L'événement nomme l'étape qu'il déclenche ; avec des phases, la première étape de la première phase (EV-13). */
  trigger(t: StepItem): string { const c = this.detail()?.columns[0]; return triggerText(t, this.branched() ? null : c?.steps?.[0]?.name ?? c?.name ?? null); }
  via(i: StepItem): string | null { return viaText(i); }
}
