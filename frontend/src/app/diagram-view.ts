import { diagramImage, ImageFormat } from "./diagram-image";
import { align, Alignment, needed, shapeAt } from './features/drawing/model';
import { Component, ElementRef, OnDestroy, computed, effect, input, output, signal, viewChild, untracked } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { glyphPath } from './glyphs';
import { autoLayout, Box, snap } from './auto-layout';
import { Point, Rect, Side, bezier, bezierMiddle, contains, facingSides, polylineMiddle, portPoint, roundedPath } from './geometry';
import { RouteRequest, routeAll } from './routing';
import { LABEL_MIN_FONT, LabelFit, Measure, canvasMeasure, fitLabel } from './label-fit';
import { grownHeight, roomBelow } from './card-grow';
import { layerColors, layerLegend, layerOf } from './archi-layer';

export interface DiagramNode {
  id: string; kind: string; elementId: string | null; name: string; typeLabel: string | null;
  x: number; y: number; w: number; h: number; fill: string; stroke: string; textColor: string;
  fontSize: number; bold: boolean; shape: string; typeShape?: string | null; hasChildren: boolean; viewRefId: string | null; outlined?: boolean; parentId?: string | null; mark?: string | null; replaces?: string | null; drawn?: string | null;
  template: string | null; glyph: string | null; layers: Record<string, string> | null; concept?: string | null;
}
interface Connection {
  id: string; sourceNodeId: string; targetNodeId: string; bendpoints: Point[];
  lineStyle: string; softLine: string; head: string; flow: boolean; color: string; orthogonal?: boolean; mark?: string | null;
  name: string | null; typeKey: string | null; typeLabel: string | null;
  destinationPort?: string | null; protocol: string | null; encryption: string | null; carried: string[] | null; code?: string | null;
}
export interface DiagramLayer { key: string; label: string; kind: string; }
/** Flux choisi d'un clic sur sa pastille : ce que le panneau en affiche. */
export interface FlowPick {
  id: string; tag: string; name: string | null; source: string; target: string;
  destinationPort?: string | null; protocol: string | null; encryption: string | null; carried: string[];
}

/** Nœud prêt à dessiner : aspect, police et placement du texte calculés une fois par vue. */
interface NodeView extends DiagramNode {
  look: 'zone' | 'carte' | 'rond' | 'note' | 'exact';
  shown: string;          // couleur de fond affichée (celle du calque si la coloration est active)
  radius: number;
  contour?: 'hexagone' | 'ellipse';
  font: number;           // taille du nom, en unités du plan
  fit: LabelFit;          // nom rangé dans sa case, au zoom 1 : lignes coupées entre deux mots (charte §2.1)
  text: Rect;             // boîte du nom
  left: boolean;          // nom aligné à gauche (pictogramme devant) ou centré
  glyphBox: Rect | null;
  header: number;         // zone : hauteur libre au-dessus du premier élément contenu
  badge: string | null;   // valeur du calque
  themed?: boolean;       // couleurs du thème (mode Lisible) : trait de la couche, pas la teinte assombrie
  innerZones: string[];   // zone : identifiants des zones qu'elle contient
  room: number;           // carte : hauteur libre sous elle, où son nom peut descendre (palier 3)
  innerCards: string[];   // zone : identifiants des éléments (hors zones) qu'elle contient
}
interface Wire {
  id: string; path: string; color: string; dash: string | null; head: string | null; tail: string | null;
  flow: boolean; mid: Point; tag: string | null; lock: boolean; label: string[]; title: string;
  name: string | null; destinationPort?: string | null; protocol: string | null; encryption: string | null; carried: string[];
  sourceId: string; targetId: string;
  mark: string | null;  // état projeté : ajouté, modifié, retiré
  crowded: boolean;   // libellé ou pastille qui tomberait sur une carte : montré seulement quand le lien est en vue
}
interface Overlay { id: string; x: number; y: number; font: number; vertical: boolean; legend: boolean; text: string; }

const MARGIN = 32;
const CHAR = 0.56;          // largeur moyenne d'un caractère, en fraction de la taille de police
const MIN_SCREEN_TEXT = 9;  // en dessous, un texte est masqué plutôt qu'affiché illisible
const MIN_OPEN_SCALE = 0.7; // zoom d'ouverture minimal : en dessous, les noms des cartes ne se lisent plus
const NOTE_COLORS = ['#cfe6d6', '#f4e6a6', '#f4bd86', '#e58a78'];
const CATEGORY_COLORS = ['#bcdcf5', '#f6d6a8', '#cdebc5', '#f3c4d3', '#d9cdf3', '#f5efaa', '#bfe8e4', '#e3d5c5'];
const DECISION_COLORS: Record<string, string> = {
  Maintenir: '#cdebc5', 'Moderniser / Migrer': '#f6d6a8', 'Éliminer': '#f1b3aa', 'Tolérer': '#bcdcf5', 'À instruire': '#d9cdf3',
};
const NEUTRAL = '#e9edee';
const NORMAL: Record<Side, Point> = { N: { x: 0, y: -1 }, E: { x: 1, y: 0 }, S: { x: 0, y: 1 }, W: { x: -1, y: 0 } };

/**
 * Affichage d'une vue en SVG, sur toute la surface disponible.
 *
 * Rendu soigné (par défaut) : les positions d'Archi sont gardées, le dessin suit une grammaire courte.
 * Trois gabarits de nœud (carte, rond, zone), des liens courbes accrochés au côté qui fait face à leur cible,
 * un style par type de relation, une pastille sur les flux, et aucun texte affiché sous 9 px à l'écran.
 * Rendu exact : géométrie, polices et points de cassure d'Archi, pour vérifier une vue.
 *
 * Ordre de dessin : zones, traits des liens, boîtes, puis pastilles et lien sélectionné : un lien ne barre jamais une boîte.
 * Navigation : molette pour zoomer autour du pointeur, glisser pour déplacer, double-clic sur le fond pour recadrer.
 * À l'ouverture, jamais sous 70 % : une vue trop grande s'ouvre sur son coin haut gauche.
 * Lecture seule dans ce lot ; l'édition graphique relève du lot « modélisation ».
 */
@Component({
  selector: 'app-diagram-view',
  imports: [NgTemplateOutlet],
  host: { '[class.dark]': 'dark()' },
  template: `
    <div class="stage" #stage [class.editing]="editing()" [class.grabbing]="panning()" [style.background-size]="gridSize()" [style.background-position]="gridPosition()"
      (wheel)="onWheel($event)" (pointerdown)="onDown($event)" (pointermove)="onMove($event)" (pointerup)="onUp($event)"
      (pointercancel)="onUp($event)" (dragover)="onDragOver($event)" (drop)="onDrop($event)" (click)="onBackgroundClick()" (dblclick)="fit()">
      <svg width="100%" height="100%" role="img" [attr.aria-label]="diagram().name">
        <defs>
          <marker id="m-fleche" viewBox="0 0 12 12" refX="11" refY="6" markerWidth="11" markerHeight="11" markerUnits="userSpaceOnUse" orient="auto-start-reverse">
            <path d="M1,1.5 L11,6 L1,10.5 z" fill="context-stroke" />
          </marker>
          <marker id="m-ouverte" viewBox="0 0 12 12" refX="11" refY="6" markerWidth="11" markerHeight="11" markerUnits="userSpaceOnUse" orient="auto-start-reverse">
            <path d="M2,1.5 L11,6 L2,10.5" fill="none" stroke="context-stroke" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" />
          </marker>
          <marker id="m-triangle" viewBox="0 0 14 14" refX="13" refY="7" markerWidth="13" markerHeight="13" markerUnits="userSpaceOnUse" orient="auto-start-reverse">
            <path class="hollow" d="M1.5,1.5 L13,7 L1.5,12.5 z" stroke="context-stroke" stroke-width="1.4" stroke-linejoin="round" />
          </marker>
          <marker id="m-losange" viewBox="0 0 16 10" refX="1" refY="5" markerWidth="15" markerHeight="9" markerUnits="userSpaceOnUse" orient="auto">
            <path d="M1,5 L8,1 L15,5 L8,9 z" fill="context-stroke" />
          </marker>
          <marker id="m-losange-creux" viewBox="0 0 16 10" refX="1" refY="5" markerWidth="15" markerHeight="9" markerUnits="userSpaceOnUse" orient="auto">
            <path class="hollow" d="M1,5 L8,1 L15,5 L8,9 z" stroke="context-stroke" stroke-width="1.3" stroke-linejoin="round" />
          </marker>
          <marker id="m-point" viewBox="0 0 8 8" refX="1" refY="4" markerWidth="7" markerHeight="7" markerUnits="userSpaceOnUse" orient="auto">
            <circle cx="4" cy="4" r="3" fill="context-stroke" />
          </marker>
        </defs>
        <!-- Ordre des calques, du fond vers le dessus : zones, traits, boîtes, pastilles et lien sélectionné, surcouches.
             Un lien passe sous une boîte qui n'est pas l'une de ses extrémités, jamais dessus. -->
        <ng-template #nodeShape let-n>
            <svg:g class="node" [class]="n.look" [class.link]="n.elementId || n.viewRefId" [class.themed]="n.themed" [class.selected]="n.elementId && n.elementId === selectedId()"
              [class.dim]="isDimmed(n)" [class.moving]="movingIds().has(n.id)" [class.marked]="marked().has(n.id)"
              [attr.tabindex]="editing() ? 0 : null" [attr.role]="editing() ? 'button' : null" [attr.aria-pressed]="editing() ? marked().has(n.id) : null"
              [attr.aria-label]="editing() ? 'Forme ' + n.name : null" (keydown)="onNodeKey(n, $event)" [attr.data-mark]="n.mark || null" (click)="pick(n, $event)" (dblclick)="open(n, $event)"
              (pointerdown)="onNodeDown(n, $event, 'move')">
              @if (!n.contour && (n.look === 'carte' || n.look === 'rond')) {
                <rect class="shadow" [attr.x]="n.x" [attr.y]="n.y + 2" [attr.width]="n.w" [attr.height]="n.h + extraOf(n)" [attr.rx]="n.radius" />
              }
              @if (n.contour === 'hexagone') {
                <polygon class="body" [attr.points]="hexagon(n)" [style.fill]="n.shown" [style.stroke]="edge(n)" />
              } @else if (n.contour === 'ellipse' || (n.shape === 'ellipse' && (n.look === 'exact' || n.look === 'note'))) {
                <ellipse class="body" [attr.cx]="n.x + n.w / 2" [attr.cy]="n.y + (n.h + extraOf(n)) / 2" [attr.rx]="n.w / 2" [attr.ry]="(n.h + extraOf(n)) / 2"
                  [style.fill]="n.shown" [style.stroke]="edge(n)" />
              } @else if (n.shape === 'losange' && (n.look === 'exact' || n.look === 'note')) {
                <polygon class="body" [attr.points]="diamond(n)" [style.fill]="n.shown" [style.stroke]="edge(n)" />
              } @else {
                <rect class="body" [attr.x]="n.x" [attr.y]="n.y" [attr.width]="n.w" [attr.height]="n.h + extraOf(n)" [attr.rx]="n.radius"
                  [style.fill]="n.shown" [style.stroke]="n.kind === 'Label' && !n.outlined ? 'none' : edge(n)" />
              }
              @if (glyphOf(n); as g) {
                @if (showGlyph(n)) {
                  @if (n.look === 'rond') {
                    <circle class="disc" [attr.cx]="g.x + g.w / 2" [attr.cy]="g.y + g.h / 2" [attr.r]="g.w * 0.72" [style.stroke]="edge(n)" />
                  }
                  <path class="glyph" [attr.d]="glyph(n)" [attr.transform]="'translate(' + g.x + ' ' + g.y + ') scale(' + g.w / 16 + ')'" [style.stroke]="ink(n)" />
                }
              }
              @if (showName(n)) {
                <foreignObject [attr.x]="textOf(n).x" [attr.y]="textOf(n).y" [attr.width]="textOf(n).w" [attr.height]="textOf(n).h">
                  <div class="label" [class.top]="n.look === 'zone'" [class.left]="leftOf(n)" [style.color]="n.look === 'zone' && dark() ? null : n.textColor"
                    [style.font-size.px]="fontOf(n)" [style.font-weight]="weightOf(n)"
                    [title]="(n.typeLabel ? n.typeLabel + ' : ' + n.name : n.name) + (n.replaces ? ' (remplace ' + n.replaces + ' à cette étape)' : '') + (n.drawn ? ' · dessiné : « ' + n.drawn + ' »' : '')">
                    @for (line of fitOf(n).lines; track $index) { <span>{{ line }}</span> }
                  </div>
                </foreignObject>
              }
              @if (n.badge && showBadge(n)) {
                <g class="badge" [attr.transform]="'translate(' + (n.x + n.w - 5) + ' ' + n.y + ') scale(' + fontOf(n) / 14 + ')'">
                  <rect [attr.x]="-badgeWidth(n)" y="-8" [attr.width]="badgeWidth(n)" height="16" rx="8" [style.stroke]="edge(n)" />
                  <text [attr.x]="-badgeWidth(n) / 2" y="3.6" text-anchor="middle">{{ n.badge }}</text>
                </g>
              }
            </svg:g>
        </ng-template>
        <g [attr.transform]="transform()">
          @for (n of zoneNodes(); track n.id) { <ng-container [ngTemplateOutlet]="nodeShape" [ngTemplateOutletContext]="{ $implicit: n }" /> }
          @for (c of wires(); track c.id) {
            <g class="wire" [attr.data-mark]="c.mark" [class.flow]="c.flow" [class.dim]="selectedNodeIds().size > 0 && !isAttached(c)">
              <path [attr.d]="c.path" fill="none" [style.stroke]="c.color" [attr.stroke-dasharray]="c.dash"
                [attr.marker-end]="c.head ? 'url(#m-' + c.head + ')' : null" [attr.marker-start]="c.tail ? 'url(#m-' + c.tail + ')' : null">
                <title>{{ c.title }}</title>
              </path>
            </g>
          }
          @for (n of boxNodes(); track n.id) { <ng-container [ngTemplateOutlet]="nodeShape" [ngTemplateOutletContext]="{ $implicit: n }" /> }
          @for (c of wires(); track c.id) {
            <g class="wire top" [attr.data-mark]="c.mark" [class.flow]="c.flow" [class.on]="isAttached(c)" [class.dim]="selectedNodeIds().size > 0 && !isAttached(c)">
              @if (isAttached(c)) {
                <path [attr.d]="c.path" fill="none" [style.stroke]="c.color" [attr.stroke-dasharray]="c.dash"
                  [attr.marker-end]="c.head ? 'url(#m-' + c.head + ')' : null" [attr.marker-start]="c.tail ? 'url(#m-' + c.tail + ')' : null">
                  <title>{{ c.title }}</title>
                </path>
              }
              @if (c.flow && !exact()) {
                <g [attr.transform]="'translate(' + c.mid.x + ' ' + c.mid.y + ') scale(' + tagScale() + ')'">
                  <!-- Tout flux porte une pastille, même sur une carte : son code, sinon un numéro ; clic : le panneau du flux. -->
                  @if (showTags()) {
                    <g class="pastille" [class.picked]="pickedFlow() === c.id" (click)="pickFlow(c, $event)" (dblclick)="$event.stopPropagation()" (pointerdown)="$event.stopPropagation()">
                      <title>{{ c.title }}</title>
                      <rect class="tag pill" [attr.x]="-tagWidth(c) / 2" y="-8" [attr.width]="tagWidth(c)" height="16" rx="8" [style.stroke]="c.color" />
                      @if (c.lock) { <path class="lock" [style.stroke]="c.color" [attr.transform]="'translate(' + (-tagWidth(c) / 2 + 5) + ' -5)'" d="M2 4.5h6v5H2zM3.5 4.5V3a1.5 1.5 0 0 1 3 0v1.5" /> }
                      <text class="tagtext" [style.fill]="c.color" [attr.x]="c.lock ? 5 : 0" y="3.4" text-anchor="middle">{{ c.tag }}</text>
                    </g>
                  } @else {
                    <circle class="tag" r="4" [style.fill]="c.color"><title>{{ c.title }}</title></circle>
                  }
                  @if (showFlowLabel(c)) {
                    <text class="flowlabel" text-anchor="middle">
                      @for (line of c.label; track $index) { <tspan x="0" [attr.y]="21 + $index * 12">{{ line }}</tspan> }
                    </text>
                  }
                </g>
              } @else if (c.label.length && showFlowLabel(c)) {
                <text class="flowlabel" text-anchor="middle" [attr.transform]="'translate(' + c.mid.x + ' ' + (c.mid.y - 5) + ') scale(' + tagScale() + ')'">{{ c.label[0] }}</text>
              }
            </g>
          }
          @if (editing()) {
            @for (n of nodes(); track n.id) {
              <rect class="grip" [attr.x]="n.x + n.w - 6" [attr.y]="n.y + n.h - 6" width="12" height="12" rx="2"
                (pointerdown)="onNodeDown(n, $event, 'size')"><title>Redimensionner</title></rect>
            }
          }
          @for (o of overlays(); track o.id) {
            <text class="overlay" [class.edge]="o.legend" [attr.text-anchor]="o.legend ? 'start' : 'middle'" dominant-baseline="central" [attr.font-size]="o.font"
              [attr.transform]="'translate(' + o.x + ' ' + o.y + ')' + (o.vertical ? ' rotate(-90)' : '')">{{ o.text }}</text>
          }
        </g>
      </svg>

      @if (legend() || marks().length) {
        <div class="legend" (pointerdown)="$event.stopPropagation()">
          @for (m of marks(); track m) { <span><i class="mark" [attr.data-mark]="m"></i>{{ m }} à cette étape</span> }
         @if (legend(); as l) {
          @if (l.badge) { <span class="badge-key"><i class="pill-key round">1</i>{{ l.badge }}</span> }
          @if (l.flows) { <span class="badge-key"><i class="pill-key">F1</i>{{ l.flows }}</span> }
          @if (l.flows && l.lock) {
            <span class="badge-key"><svg class="lock-key" width="16" height="14" viewBox="0 0 10 10" aria-hidden="true"><path class="lock" stroke="var(--ink)" d="M2 4.5h6v5H2zM3.5 4.5V3a1.5 1.5 0 0 1 3 0v1.5" /></svg>chiffré</span>
          }
          @if (l.title) { <b>{{ l.title }}</b> }
          @for (e of l.entries; track e.label) { <span><i [class.layer-key]="!!e.border" [style.background]="e.color" [style.border-color]="e.border"></i>{{ e.label }}</span> }
         }
        </div>
      }
      <div class="dock" (pointerdown)="$event.stopPropagation()" (click)="$event.stopPropagation()" (dblclick)="$event.stopPropagation()">
        <button type="button" title="Zoom avant" aria-label="Zoom avant" (click)="zoomBy(1.25)">+</button>
        <span>{{ percent() }} %</span>
        <button type="button" title="Zoom arrière" aria-label="Zoom arrière" (click)="zoomBy(0.8)">−</button>
        <button type="button" class="wide" title="Afficher toute la vue (double-clic sur le fond)" (click)="fit()">Tout voir</button>
        <button type="button" class="wide" title="Taille réelle" (click)="actualSize()">1:1</button>
      </div>
    </div>
  `,
  styles: `
    :host { display: block; height: 100%; min-height: 0; --stage: var(--surface); --dot: var(--line); --zone-ink: var(--ink); --flow: var(--accent); --link: var(--muted); }
    :host(.dark) { --stage: #0f1e24; --dot: #2a3f47; --zone-ink: #e4ecee; --flow: #6fc3d8; --link: #91a6ae; }
    .stage { position: relative; height: 100%; overflow: hidden; cursor: grab; touch-action: none; user-select: none;
      background-color: var(--stage); background-image: radial-gradient(var(--dot) 1px, transparent 1.4px); }
    .stage.grabbing { cursor: grabbing; }
    .stage.editing { cursor: default; background-size: 10px 10px; }
    .stage.editing .node { cursor: move; }
    .stage.editing .node.moving .body { stroke: var(--accent); stroke-width: 2; }
    .stage.editing .node.marked .body { stroke: var(--accent) !important; stroke-width: 3; }
    .stage.editing .node:focus-visible { outline: none; }
    .stage.editing .node:focus-visible .body { stroke: var(--signal) !important; stroke-width: 3.5; }
    .node[data-mark='ajouté'] .body { stroke: var(--ok) !important; stroke-width: 3; }
    .node[data-mark='modifié'] .body { stroke: var(--warn) !important; stroke-width: 3; }
    .node[data-mark='retiré'] { opacity: .45; }
    .node[data-mark='retiré'] .body { stroke: var(--bad) !important; stroke-width: 2; stroke-dasharray: 6 4; }
    .node[data-mark='retiré'] .label span { text-decoration: line-through; }
    .wire[data-mark='ajouté'] path { stroke: var(--ok) !important; stroke-width: 2.4; }
    .wire[data-mark='modifié'] path { stroke: var(--warn) !important; stroke-width: 2.4; }
    .wire[data-mark='retiré'] { opacity: .35; }
    .wire[data-mark='retiré'] path { stroke: var(--bad) !important; stroke-dasharray: 5 4; }
    .grip { fill: var(--card); stroke: var(--accent); stroke-width: 1.2; vector-effect: non-scaling-stroke; cursor: nwse-resize; }
    svg { display: block; }

    .node.link { cursor: pointer; }
    .node .body { stroke-width: 1; vector-effect: non-scaling-stroke; }
    .node .shadow { fill: var(--ink); opacity: .14; }
    :host(.dark) .node .shadow { fill: #000; opacity: .45; }
    .node.zone > .body { fill-opacity: .28; stroke-width: 1.2; }
    /* Mode Lisible (T5) : la zone est une surface pleine du thème, son titre à l'encre. */
    .node.zone.themed > .body { fill-opacity: 1; stroke-width: 1.5; }
    :host(.dark) .node.zone.themed > .body { fill-opacity: .15; }
    :host(.dark) .node.zone > .body { fill-opacity: .15; }
    .node.zone:not(.link) > .body { stroke-dasharray: 5 4; }
    .node.link:hover > .body { stroke-width: 2.2; }
    .node.selected > .body { stroke: var(--signal) !important; stroke-width: 3; }
    .node.dim { opacity: .18; }
    .glyph { fill: none; stroke-width: 1.35; stroke-linecap: round; stroke-linejoin: round; }
    .disc { fill: var(--card); fill-opacity: .7; stroke-width: 1; vector-effect: non-scaling-stroke; }
    .badge rect { fill: var(--card); stroke-width: 1; vector-effect: non-scaling-stroke; }
    .badge text { font: 600 10px var(--display); fill: var(--ink); }

    .label { height: 100%; display: flex; flex-direction: column; align-items: center; justify-content: center; text-align: center;
      line-height: 1.16; overflow: hidden; font-family: var(--display); }
    .exact .label { font-family: 'Segoe UI', system-ui, sans-serif; }
    .label span { display: block; max-width: 100%; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .label.left { align-items: flex-start; text-align: left; }
    .label.top { align-items: flex-start; justify-content: flex-start; text-align: left; color: var(--zone-ink); }

    .wire path { stroke-width: 1.4; vector-effect: non-scaling-stroke; }
    .wire.flow path { stroke-width: 1.9; }
    .hollow { fill: var(--stage); }
    .tag { stroke: var(--stage); stroke-width: 1.5; }
    /* Pastille de flux: fond clair, bordure et texte de la couleur du lien, pour se détacher du trait comme des cartes. */
    .tag.pill { fill: var(--card, #fff); stroke-width: 1.4; }
    :host(.dark) .tag.pill { fill: var(--stage); }
    .tagtext { font: 700 8.5px var(--display); letter-spacing: .02em; }
    .lock { fill: none; stroke-width: 1.2; }
    .pastille { cursor: pointer; }
    .pastille.picked .tag.pill { stroke: var(--signal) !important; stroke-width: 2.6; }
    .legend .badge-key { display: flex; align-items: center; gap: 6px; }
    .legend i.pill-key { font: 600 10px var(--display); font-style: normal; display: inline-grid; place-items: center;
      width: auto; min-width: 18px; padding: 0 4px; height: 16px; border-radius: 8px; border: 1px solid var(--muted); background: var(--card); color: var(--ink); }
    .legend i.pill-key.round { width: 16px; min-width: 0; padding: 0; border-radius: 50%; }
    .flowlabel { font: 10px var(--display); fill: var(--zone-ink); paint-order: stroke; stroke: var(--stage); stroke-width: 3.5px; stroke-linejoin: round; }
    .wire.on path { stroke: var(--signal) !important; stroke-width: 2.6; }
    .wire.dim { opacity: .22; }
    .overlay { font-family: var(--display); font-weight: 600; fill: var(--zone-ink);
      paint-order: stroke; stroke: var(--stage); stroke-opacity: .85; stroke-width: .28em; stroke-linejoin: round; pointer-events: none; }
    .overlay.edge { stroke-opacity: 1; stroke-width: .5em; }

    .legend, .dock { position: absolute; bottom: 14px; background: var(--card, #fff); border: 1px solid var(--line, #d9e0e2); border-radius: 10px;
      box-shadow: var(--ombre); cursor: default; }
    .legend { left: 14px; padding: 8px 12px; display: flex; flex-direction: column; gap: 4px; max-width: 260px; font-size: 12px; }
    .legend b { font-size: 12px; }
    .legend span { display: flex; align-items: center; gap: 7px; }
    .legend i { width: 12px; height: 12px; border-radius: 3px; border: 1px solid #0002; flex: none; }
    /* R7 (Camille, 29/11) : la pastille d'une couche est un rectangle, pas une case à cocher. */
    .legend i.layer-key { width: 22px; height: 12px; border-radius: 4px; border-width: 1.5px; border-style: solid; cursor: default; }
    .legend i.mark { width: 22px; background: var(--card); border: 3px solid var(--ok); }
    .legend i.mark[data-mark='modifié'] { border-color: var(--warn); }
    .legend i.mark[data-mark='retiré'] { border: 2px dashed var(--bad); }
    .dock { right: 14px; display: flex; flex-direction: column; align-items: stretch; gap: 2px; padding: 4px; }
    .dock button { border: 0; background: transparent; color: var(--ink); min-width: 34px; height: 30px; padding: 0 6px; border-radius: 6px;
      font-size: 17px; line-height: 1; }
    .dock button.wide { font-size: 11.5px; font-weight: 600; }
    .dock button:hover { background: var(--accent-soft, #e0eef2); }
    .dock span { text-align: center; font-size: 11px; color: var(--muted, #5c6c73); font-variant-numeric: tabular-nums; }
  `,
})
export class DiagramView implements OnDestroy {
  diagram = input.required<any>();
  /** Identifiant de l'objet sélectionné : toutes ses occurrences et leurs connexions sont mises en évidence. */
  selectedId = input<string | null>(null);
  /** Texte recherché : les éléments qui ne le contiennent pas sont estompés. */
  find = input('');
  dark = input(false);
  /** Rendu exact : géométrie, polices et points de cassure d'Archi. */
  exact = input(false);
  byType = input(false);
  /** Calque : clé de la propriété affichée en pastille sur les cartes ('' = aucun). */
  layer = input('');
  /** Colore les cartes selon la valeur du calque. */
  colorize = input(false);
  /** Mode réorganisation : les nœuds se déplacent et se redimensionnent ; la disposition reste un brouillon jusqu'à l'enregistrement. */
  editing = input(false);
  draft = signal<Record<string, Box>>({});
  movingIds = signal<Set<string>>(new Set());
  /** Composer une vue de l'outil : un clic choisit la forme, un déplacement s'enregistre aussitôt, un objet se dépose. */
  composing = input(false);
  /** Formes choisies ensemble (Maj + clic) pour être alignées. */
  marked = signal<ReadonlySet<string>>(new Set());
  moved = output<void>();
  dropped = output<{ event: DragEvent; x: number; y: number; parentId: string | null }>();
  private framedId: string | null = null;
  dirty = computed(() => Object.keys(this.draft()).length > 0);
  private nodeDrag: { mode: 'move' | 'size'; x: number; y: number; origin: Map<string, Box>; lead: string; moved: boolean } | null = null;

  /** Nœuds à leur place du moment : position enregistrée, retouchée par le brouillon en cours. */
  private placed = computed<DiagramNode[]>(() => {
    const d = this.draft();
    return (this.diagram().nodes as DiagramNode[]).map((n) => (d[n.id] ? { ...n, ...d[n.id] } : n));
  });

  select = output<DiagramNode | null>();
  /** Flux dont le panneau est ouvert (sa pastille est mise en avant). */
  pickedFlow = input<string | null>(null);
  selectFlow = output<FlowPick>();
  openObject = output<string>();
  openView = output<string>();

  /** Échelle et décalage du plan, en pixels d'écran. */
  scale = signal(1);
  private offset = signal<Point>({ x: 0, y: 0 });
  panning = signal(false);
  percent = computed(() => Math.round(this.scale() * 100));
  transform = computed(() => `translate(${this.offset().x} ${this.offset().y}) scale(${this.scale()})`);
  gridSize = computed(() => {
    const step = 24 * this.scale();
    return `${step}px ${step}px`;
  });
  gridPosition = computed(() => `${this.offset().x}px ${this.offset().y}px`);

  /** Pastilles et libellés de flux grossissent quand on dézoome, jusqu'à 3,2 fois, pour rester lisibles. */
  tagScale = computed(() => Math.min(3.2, Math.max(1, 1 / this.scale())));
  showTags = computed(() => this.scale() * this.tagScale() >= 0.8);

  private stage = viewChild.required<ElementRef<HTMLElement>>('stage');
  image(format: ImageFormat = 'png'): Promise<Blob> { return diagramImage(this.stage().nativeElement, format); }
  private observer?: ResizeObserver;
  /**
   * Cadrage à refaire seul quand la surface change, tant que l'utilisateur n'a ni zoomé ni déplacé :
   * « ouverture » (cadrage d'ouverture, jamais sous 70 %) ou « tout » (toute la vue, demandé par l'utilisateur).
   */
  private framing: 'ouverture' | 'tout' | null = 'ouverture';
  private drag: { x: number; y: number; origin: Point; moved: boolean } | null = null;
  private justDragged = false;
  private clickTimer?: ReturnType<typeof setTimeout>;

  private activeLayer = computed<DiagramLayer | null>(
    () => ((this.diagram().layers ?? []) as DiagramLayer[]).find((l) => l.key === this.layer()) ?? null,
  );

  /** Couleur de chaque valeur du calque, dans l'ordre de la légende. */
  private layerColors = computed(() => {
    const layer = this.activeLayer();
    const colors = new Map<string, string>();
    if (!layer) return colors;
    const values = new Set<string>();
    for (const n of this.diagram().nodes as DiagramNode[]) {
      const v = n.layers?.[layer.key];
      if (v) values.add(v);
    }
    const sorted = [...values].sort((a, b) => a.localeCompare(b, 'fr', { numeric: true }));
    sorted.forEach((v, i) => {
      if (layer.kind === 'note') colors.set(v, NOTE_COLORS[Math.min(NOTE_COLORS.length, Math.max(1, Math.round(+v))) - 1]);
      else colors.set(v, (layer.key === 'decision' && DECISION_COLORS[v]) || CATEGORY_COLORS[i % CATEGORY_COLORS.length]);
    });
    return colors;
  });

  legend = computed(() => {
    const layer = this.activeLayer();
    // Les pastilles de flux ont leur ligne de légende, calque ou non (revue Camille L2).
    const wires = this.exact() ? [] : this.wires().filter((w) => w.flow);
    const flows = wires.length ? 'Flux : code ou numéro, cliquez pour ses données' : null;
    // Le cadenas est dessiné comme sur les pastilles : un caractère emoji dépend des polices du poste.
    const lock = wires.some((w) => w.lock);
    if (this.exact()) return flows ? { title: null, badge: null, flows, lock, entries: [] } : null;
    // Mode Lisible : les cartes portent la couleur de leur couche, qu'une légende nomme (charte §1, demande de Camille du
    // 29/11), sauf quand un calque coloré remplace ces couleurs. « Comme dans Archi » : pas de légende des couches.
    const themed = layer && this.colorize() ? [] : layerLegend(this.nodes().filter((n) => n.themed && (n.look !== 'zone' || layerOf(n.concept) !== 'autre')).map((n) => n.concept))
      .map((e) => ({ label: e.label, color: e.fill, border: e.stroke }));
    const themedTitle = themed.length ? 'Couches' : null;
    if (!layer) return flows || themed.length ? { title: themedTitle, badge: null, flows, lock, entries: themed } : null;
    // Une pastille de calque porte toujours une légende visible, pour tous les profils (charte §3.4).
    const badges = this.nodes().some((n) => n.badge);
    const scale = layer.key === 'cm' ? ', de 1 (faible) à 4 (vitale)' : '';
    const badge = badges ? `Pastille : ${layer.label.toLowerCase()}${scale}` : null;
    if (!this.colorize()) return badge || flows || themed.length ? { title: themedTitle, badge, flows, lock, entries: themed } : null;
    const entries = [...this.layerColors()].map(([label, color]) => ({ label, color, border: null as string | null }));
    return { title: layer.label, badge, flows, lock, entries: [...entries, { label: 'Sans valeur', color: NEUTRAL, border: null }] };
  });

  /** État projeté : ce que veulent dire les contours vert, orange et rouge. */
  marks = computed(() => {
    const d = this.diagram();
    const seen = new Set([...d.nodes, ...d.connections].map((x: any) => x.mark));
    return ['ajouté', 'modifié', 'retiré'].filter((m) => seen.has(m));
  });

  nodes = computed<NodeView[]>(() => {
    this.fontTick();
    const all = this.placed();
    const exact = this.exact();
    const layer = this.activeLayer();
    const colors = this.layerColors();
    const colorize = this.colorize() && !exact && layer !== null;
    // Un nœud qui en contient d'autres (imbriqués ou simplement posés dessus) devient une zone.
    const inside = (n: DiagramNode) => all.filter((o) => o !== n && contains(n, o) && o.w * o.h < n.w * n.h);
    const zones = new Set(all.filter((n) => n.hasChildren || inside(n).length > 0).map((n) => n.id));
    const views = all.map((n) => {
      if (this.byType() && n.typeShape) n = { ...n, shape: n.typeShape };
      const kids = zones.has(n.id) ? inside(n) : [];
      const isZone = zones.has(n.id) || (!exact && n.template === 'zone');
      const look: NodeView['look'] = isZone ? 'zone' : exact ? 'exact' : !n.elementId ? 'note' : n.template === 'rond' && n.w >= 1.6 * n.h ? 'rond' : 'carte';
      const value = layer && n.elementId ? (n.layers?.[layer.key] ?? null) : null;
      // Mode « Lisible » (T5, décision de Camille du 29/11) : la couleur de la couche du thème, la même que sur Chaînes et
      // processus ; la couleur propre posée dans Archi est ignorée. Zones : surface et filet. « Comme dans Archi » : inchangé.
      // E3 (Haussman et Camille, 29/11) : une zone garde le fond --surface ; son bord prend le trait de sa couche (une chaîne
      // de valeur en --poste-trait), son titre reste à l'encre (contraste) ; regroupement et sans concept : --line-fort.
      const themed = exact || this.byType() ? null : isZone ? { fill: 'var(--surface)', stroke: layerColors(layerOf(n.concept)).stroke } : n.elementId ? layerColors(layerOf(n.concept)) : null;
      if (themed) n = { ...n, fill: themed.fill, stroke: themed.stroke, textColor: 'var(--ink)' };
      const view: NodeView = {
        ...n, look, hasChildren: isZone, themed: !!themed,
        // Calque coloré : une carte sans valeur garde sa teinte, très estompée, pour ne pas concurrencer les autres.
        shown: colorize && look !== 'zone' && n.elementId ? (value ? colors.get(value)! : `color-mix(in srgb, ${n.fill} 22%, ${NEUTRAL})`) : n.fill,
        radius: n.kind === 'Label' ? 3 : look === 'zone' ? 9 : look === 'rond' ? n.h / 2 : look === 'exact' ? (n.shape === 'arrondi' ? 12 : 2) : Math.min(8, n.h / 5),
        font: n.fontSize * 1.33, fit: { font: n.fontSize * 1.33, lines: [], truncated: false }, innerCards: [], left: false, glyphBox: null, badge: exact || look === 'zone' ? null : shorten(value, 16),
        text: { x: n.x + 6, y: n.y + 2, w: n.w - 12, h: n.h - 4 },
        header: kids.length ? Math.max(0, Math.min(...kids.map((k) => k.y)) - n.y) : n.h,
        innerZones: kids.filter((k) => zones.has(k.id)).map((k) => k.id), room: 0,
      };
      // Petite forme de dessin (losange, cercle) : comme dans draw.io, son texte peut déborder de part et d'autre.
      if (look === 'note' && n.w < 70) view.text = { x: n.x + n.w / 2 - 50, y: n.y - 4, w: 100, h: n.h + 8 };
      if (look === 'zone') layoutZone(view, exact);
      else if (look === 'carte' && this.byType()) {
        view.radius = n.shape === 'arrondi' ? Math.min(n.h / 3, 14) : 2;
        if (n.shape === 'hexagone' || n.shape === 'ellipse') {
          view.contour = n.shape;
          // Inscrire le contenu dans la forme sans déplacer les ancrages des flux.
          const dx = n.shape === 'ellipse' ? n.w * .15 : bevel(n);
          const dy = n.shape === 'ellipse' ? n.h * .15 : 0;
          const inner = { ...view, x:n.x + dx, y:n.y + dy, w:n.w - 2*dx, h:n.h - 2*dy };
          layoutCard(inner);
          Object.assign(view, { text:inner.text, left:inner.left, glyphBox:inner.glyphBox, fit:inner.fit, font:inner.font });
        } else layoutCard(view);
      } else if (look === 'carte' || look === 'rond') layoutCard(view);
      else layoutPlain(view);
      return view;
    });
    for (const z of views) if (zones.has(z.id)) z.innerCards = inside(z).filter((k) => !zones.has(k.id)).map((k) => k.id);
    // Palier 3 (charte §2.1, revue Camille L1) : place libre sous chaque carte, où son nom peut descendre au zoom courant.
    if (!exact) {
      const rects: Rect[] = views.map((v) => ({ x: v.x, y: v.y, w: v.w, h: v.h }));
      views.forEach((v, i) => { if (v.look === 'carte' || v.look === 'rond') v.room = roomBelow(rects[i], rects); });
    }
    return views;
  });

  /** Calque 1 : les zones (groupements, fonds), sous les liens. */
  zoneNodes = computed(() => this.nodes().filter((n) => n.look === 'zone'));
  /** Calque 3 : les boîtes (cartes, ronds, notes), au-dessus des liens. */
  boxNodes = computed(() => this.nodes().filter((n) => n.look !== 'zone'));

  selectedNodeIds = computed(() => {
    const id = this.selectedId();
    return new Set(id ? this.nodes().filter((n) => n.elementId === id).map((n) => n.id) : []);
  });

  box = computed(() => {
    const ns = this.nodes();
    if (ns.length === 0) return { x: 0, y: 0, w: 400, h: 200 };
    const x = Math.min(...ns.map((n) => n.x));
    const y = Math.min(...ns.map((n) => n.y));
    return { x, y, w: Math.max(...ns.map((n) => n.x + n.w)) - x, h: Math.max(...ns.map((n) => n.y + n.h)) - y };
  });

  /**
   * Tracé des liens, calculé une fois par disposition (pas à chaque zoom).
   * Rendu lisible : liens orthogonaux qui contournent les cartes par les couloirs (voir routing.ts) ; pendant un
   * déplacement, un coude simple, recalculé à chaque mouvement sans coût. Rendu exact : géométrie d'Archi.
   */
  private traced = computed<Wire[]>(() => {
    const byId = new Map(this.nodes().map((n) => [n.id, n]));
    const dark = this.dark();
    const exact = this.exact();
    const moved = this.draft();
    const dragging = this.movingIds().size > 0;
    const drawn = (this.diagram().connections as Connection[])
      // Un nœud déplacé rend caducs les points de passage dessinés pour l'ancienne position.
      .map((c) => (moved[c.sourceNodeId] || moved[c.targetNodeId] ? { ...c, bendpoints: [] } : c))
      .map((c) => ({ c, s: byId.get(c.sourceNodeId), t: byId.get(c.targetNodeId) }))
      .filter((e): e is { c: Connection; s: NodeView; t: NodeView } => !!e.s && !!e.t) // extrémité portée par une autre connexion : non dessinée
      // Rendu lisible : pas de lien entre un élément et la zone qui le contient, l'imbrication le dit déjà (charte §3.3).
      .filter((e) => exact || e.s.id === e.t.id || !(contains(e.s, e.t) || contains(e.t, e.s)));

    // Rendu lisible : chaque lien s'accroche au côté qui fait face à l'autre extrémité, et les liens d'un même côté s'y répartissent.
    const sides = new Map<string, [Side, Side]>();
    const slots = new Map<string, { id: string; along: number }[]>();
    if (!exact) {
      for (const { c, s, t } of drawn) {
        const pair = facingSides(s, t);
        sides.set(c.id, pair);
        const push = (node: NodeView, side: Side, other: NodeView, end: string) => {
          const key = node.id + side;
          const along = side === 'E' || side === 'W' ? other.y + other.h / 2 : other.x + other.w / 2;
          slots.set(key, [...(slots.get(key) ?? []), { id: c.id + end, along }]);
        };
        push(s, pair[0], t, '>');
        push(t, pair[1], s, '<');
      }
      for (const list of slots.values()) list.sort((a, b) => a.along - b.along);
    }
    const port = (node: NodeView, side: Side, id: string): Point => {
      const list = slots.get(node.id + side)!;
      return portPoint(node, side, list.findIndex((e) => e.id === id), list.length);
    };

    // Lignes brisées de tous les liens, d'un seul calcul pour que les liens d'un même couloir s'écartent.
    let routed: Map<string, Point[]> | null = null;
    if (!exact && !dragging) {
      const requests: RouteRequest[] = [];
      for (const { c, s, t } of drawn) {
        if (s.id === t.id) continue;
        const [a, b] = sides.get(c.id)!;
        requests.push({ id: c.id, from: { at: port(s, a, c.id + '>'), dir: NORMAL[a] }, to: { at: port(t, b, c.id + '<'), dir: NORMAL[b] } });
      }
      routed = routeAll(requests, this.boxNodes());
    }

    // Pastille d'un flux : son code, sinon un numéro court dans l'ordre de la vue (charte §3.3).
    let number = 0;
    return drawn.map(({ c, s, t }) => {
      let path: string;
      let mid: Point;
      const points = routed?.get(c.id);
      if (points) {
        path = roundedPath(points, 6);
        mid = polylineMiddle(points);
      } else if (!exact && (dragging || c.orthogonal) && s.id !== t.id) {
        // Pendant un déplacement : un coude simple, sans recherche de chemin.
        const pts = elbow(s, t);
        path = roundedPath(pts, 6);
        mid = polylineMiddle(pts);
      } else if (exact) {
        const centre = (n: DiagramNode) => ({ x: n.x + n.w / 2, y: n.y + n.h / 2 });
        const via = c.bendpoints;
        const pts = [borderPoint(s, via[0] ?? centre(t)), ...via, borderPoint(t, via[via.length - 1] ?? centre(s))];
        path = roundedPath(pts, 8);
        mid = polylineMiddle(pts);
      } else {
        // Lien d'une forme vers elle-même : la courbe d'origine.
        const [a, b] = sides.get(c.id)!;
        const p = port(s, a, c.id + '>');
        const q = port(t, b, c.id + '<');
        path = bezier(p, a, q, b, true);
        mid = bezierMiddle(p, a, q, b, true);
      }
      const custom = luminance(c.color) > 0.25; // couleur choisie dans Archi : on la garde
      const line = exact ? c.lineStyle : c.softLine;
      const head = exact ? 'fleche' : c.head;
      return {
        id: c.id, path, mid, flow: c.flow,
        color: custom ? c.color : exact ? (dark ? '#9db3bb' : '#40535b') : c.flow ? 'var(--flow)' : 'var(--link)',
        dash: line === 'tirets' ? '7 5' : line === 'pointillés' ? '2 4' : null,
        head: head === 'aucune' || head.startsWith('losange') ? null : head === 'point' ? 'fleche' : head,
        tail: exact ? null : head.startsWith('losange') || head === 'point' ? head : null,
        // Sans code, « F » et un numéro : la pastille reste un rectangle et ne se confond pas avec le rond d'un calque (L2).
        tag: c.flow ? [c.code?.trim() || 'F' + ++number, c.destinationPort].filter(Boolean).join(' · ') : null,
        name: c.name, destinationPort: c.destinationPort, protocol: c.protocol, encryption: c.encryption, carried: c.carried ?? [],
        lock: !!c.encryption && !/^(non|aucun|none|no)$/i.test(c.encryption.trim()),
        label: wrap(c.name, 30, 2),
        title: [
          [c.typeLabel ?? c.typeKey, c.name].filter(Boolean).join(' : '),
          c.destinationPort ? 'Port de destination : ' + c.destinationPort : '',
          c.protocol ? 'Protocole : ' + c.protocol : '',
          c.encryption ? 'Chiffrement : ' + c.encryption : '',
          c.carried?.length ? 'Transporte : ' + c.carried.join(', ') : '',
        ].filter(Boolean).join('\n'),
        sourceId: s.id, targetId: t.id, mark: c.mark ?? null,
        crowded: false,
      };
    });
  });

  wires = computed<Wire[]>(() => {
    const list = this.traced().map((w) => ({ ...w }));
    // Nom d'un flux qui tomberait sur une carte, une pastille ou un autre nom : il passe au survol, la pastille reste
    // (charte §3.3). Il revient quand le lien est mis en avant.
    const k = this.tagScale();
    const hit = (a: Rect, b: Rect) => a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y;
    const taken: Rect[] = this.boxNodes().map((n) => ({ x: n.x, y: n.y, w: n.w, h: n.h }));
    for (const w of list) {
      if (!w.flow) continue;
      const tagW = w.tag ? this.tagWidth(w) * k : 8 * k;
      taken.push({ x: w.mid.x - tagW / 2, y: w.mid.y - 8 * k, w: tagW, h: 16 * k });
    }
    for (const w of list) {
      const textW = Math.max(0, ...w.label.map((l) => l.length)) * 6.2 * k;
      if (textW === 0) continue;
      const top = w.flow ? w.mid.y + 10 * k : w.mid.y - 15 * k;
      const box = { x: w.mid.x - textW / 2, y: top, w: textW, h: 12 * w.label.length * k };
      w.crowded = taken.some((b) => hit(box, b));
      if (!w.crowded) taken.push(box);
    }
    return list;
  });

  /**
   * Titres de zones posés en surimpression quand leur bandeau est trop petit pour être lu, comme les noms de régions
   * d'une carte routière. Une zone cède la place à celles qu'elle contient dès que l'une d'elles devient lisible.
   */
  overlays = computed<Overlay[]>(() => {
    if (this.exact()) return [];
    const k = this.scale();
    const byId = new Map(this.nodes().map((n) => [n.id, n]));
    const zones = this.nodes().filter((n) => n.look === 'zone' && n.name);
    const centred = new Map<string, Overlay>();
    const legends: Overlay[] = [];
    for (const z of zones) {
      if (z.font * k >= MIN_SCREEN_TEXT) continue; // le bandeau se lit : pas de surimpression
      // Assez large : le titre se pose à cheval sur le bord supérieur, comme la légende d'un cadre.
      const edgeFont = 11.5 / k;
      const room = Math.floor((z.w * 0.86) / (CHAR * edgeFont));
      const contentReads = z.innerCards.some((id) => this.showName(byId.get(id)!));
      if (room >= Math.min(z.name.length, 12) || (contentReads && room >= 5)) {
        legends.push({ id: z.id, x: z.x + Math.min(z.w * 0.04, 14 / k), y: z.y, font: edgeFont, vertical: false, legend: true, text: shorten(z.name, room)! });
        continue;
      }
      if (contentReads) continue; // trop étroite pour un titre, et l'écrire en travers masquerait des noms lisibles
      // Trop étroite et contenu illisible à cette échelle : le titre s'inscrit en grand, couché si la zone est en hauteur.
      const flat = Math.min((z.w * 0.9) / (CHAR * z.name.length), z.h * 0.5);
      const tall = Math.min((z.h * 0.9) / (CHAR * z.name.length), z.w * 0.5);
      const font = Math.min(Math.max(flat, tall), 17 / k);
      if (font * k < 10) continue;
      centred.set(z.id, { id: z.id, x: z.x + z.w / 2, y: z.y + z.h / 2, font, vertical: tall > flat, legend: false, text: z.name });
    }
    return [...legends, ...zones.filter((z) => centred.has(z.id) && !z.innerZones.some((id) => centred.has(id))).map((z) => centred.get(z.id)!)];
  });

  /** Relevé quand la police du thème est chargée : les noms sont recoupés avec ses vraies mesures (T5). */
  private fontTick = signal(0);

  constructor() {
    themeFontReady().then(() => this.fontTick.update((v) => v + 1));
    // À l'ouverture d'une vue : toute la vue si elle reste lisible, sinon son coin haut gauche à 70 %.
    effect(() => {
      const d = this.diagram();
      // La même vue, modifiée ou réenregistrée, garde le cadrage de l'utilisateur.
      const same = this.framedId === d.id;
      this.framedId = d.id;
      // En composition, un geste plus récent que cette réponse reste à enregistrer : settle retire ceux qui le sont.
      if (!same || !untracked(this.composing)) this.draft.set({});
      if (same) return;
      this.marked.set(new Set());
      this.framing = 'ouverture';
      requestAnimationFrame(() => this.frame());
    });
    effect(() => {
      this.observer?.disconnect();
      this.observer = new ResizeObserver(() => {
        if (this.framing === 'ouverture') this.frame();
        else if (this.framing === 'tout') this.fit();
      });
      this.observer.observe(this.stage().nativeElement);
    });
  }

  ngOnDestroy(): void {
    this.observer?.disconnect();
  }

  // ---- Zoom sémantique : ce qui ne se lirait pas à l'écran n'est pas affiché.

  showName(n: NodeView): boolean {
    return n.name.length > 0 && (n.look === 'exact' || n.look === 'note' || this.exact() || this.fontOf(n) * this.scale() >= (n.look === 'zone' ? MIN_SCREEN_TEXT : 7.5));
  }

  /** Taille du nom à l'écran. */
  fontOf(n: NodeView): number {
    return this.fitOf(n).font;
  }

  private zoomFits = new WeakMap<NodeView, { target: number; fit: LabelFit; extra: number; text?: Rect; glyph?: Rect | null }>();
  /** Cartes où aboutit un lien dessiné : elles gardent leur hauteur, sans quoi le lien finirait dans la carte agrandie. */
  private wired = computed(() => new Set(this.traced().flatMap((w) => [w.sourceId, w.targetId])));

  /** Hauteur ajoutée à la carte au zoom courant (palier 3), 0 le plus souvent. */
  extraOf(n: NodeView): number {
    this.fitOf(n);
    return this.zoomFits.get(n)?.extra ?? 0;
  }

  /** Cadre du nom au zoom courant : celui de la carte, ou plus haut, voire sur toute la largeur (palier 3). */
  textOf(n: NodeView): Rect {
    this.fitOf(n);
    const z = this.zoomFits.get(n);
    const t = z?.text ?? n.text;
    return { x: t.x, y: t.y, w: t.w, h: t.h + (z?.extra ?? 0) };
  }

  glyphOf(n: NodeView): Rect | null {
    this.fitOf(n);
    const z = this.zoomFits.get(n);
    return z && z.glyph !== undefined ? z.glyph : n.glyphBox;
  }

  leftOf(n: NodeView): boolean {
    this.fitOf(n);
    return this.zoomFits.get(n)?.text ? false : n.left;
  }

  /**
   * Nom rangé pour le zoom courant. Quand on dézoome, il grossit pour rester lisible (11 px à l'écran), toujours
   * coupé entre deux mots ; s'il ne tient plus en entier, il est abrégé à la fin d'un mot, à condition qu'au moins un
   * mot de six caractères ou plus reste visible. Sinon, il garde sa taille et le zoom sémantique le masque.
   */
  fitOf(n: NodeView): LabelFit {
    if (n.look !== 'carte' && n.look !== 'rond') return n.fit;
    // 11 px à l'écran, ce que le lecteur voit (charte §2.1, précisé par Camille le 29/11).
    const target = Math.round((LABEL_MIN_FONT / this.scale()) * 4) / 4;
    if (n.font >= target && !n.fit.truncated) return n.fit;
    const cached = this.zoomFits.get(n);
    if (cached && cached.target === target) return cached.fit;
    const measure = measureFor(n);
    let fit = n.fit;
    let cut = n.fit.truncated;
    if (n.font < target) {
      const grown = fitLabel(n.name, n.text.w, n.text.h, { max: target, min: target, floor: target, measure });
      const fits = grown.lines.length > 0 && grown.lines.every((l) => measure(l) * grown.font <= n.text.w + 0.5);
      const visible = grown.lines.join(' ').replace(/ ?…$/, '').length;
      fit = fits && (!grown.truncated || visible >= 6) ? grown : n.fit;
      cut = !fits || grown.truncated;
    }
    let extra = 0;
    // Palier 3 (charte §2.1, revue Camille L1) : avant d'abréger, la carte grandit vers le bas dans la place libre, si
    // aucun lien dessiné n'y aboutit. La disposition enregistrée ne change pas.
    let text: Rect | undefined;
    let glyph: Rect | null | undefined;
    if (cut && n.room > 0 && !this.wired().has(n.id)) {
      const size = Math.max(target, n.fit.font);
      let whole: LabelFit | null = null;
      const tryWidth = (width: number) => grownHeight(n.text.h, n.room, (height) => {
        // La carte grandit : c'est la hauteur, et non le plafond de trois lignes, qui borne le nom.
        const f = fitLabel(n.name, width, height, { max: size, min: size, floor: size, maxLines: 6, measure });
        const ok = !f.truncated && f.lines.length > 0 && f.lines.every((l) => measure(l) * f.font <= width + 0.5);
        if (ok) whole = f;
        return ok;
      });
      let h = tryWidth(n.text.w);
      // Un mot plus large que la place laissée à droite du pictogramme : comme dans layoutCard, le pictogramme passe en
      // coin et le nom prend la largeur.
      if (h === null && n.left && n.look === 'carte') {
        const pad = Math.max(5, Math.min(12, n.h * 0.16));
        h = tryWidth(n.w - 2 * pad);
        if (h !== null) {
          text = { x: n.x + pad, y: n.text.y, w: n.w - 2 * pad, h: n.text.h };
          const g = Math.max(9, Math.min(n.h * 0.2, 16));
          glyph = n.h >= 44 && n.w >= 70 ? { x: n.x + 5, y: n.y + 5, w: g, h: g } : null;
        }
      }
      if (h !== null && whole) { fit = whole; extra = h - n.text.h; } else { text = undefined; glyph = undefined; }
    }
    this.zoomFits.set(n, { target, fit, extra, text, glyph });
    return fit;
  }

  showGlyph(n: NodeView): boolean {
    const g = this.glyphOf(n);
    return g !== null && g.w * this.scale() >= 9;
  }

  showBadge(n: NodeView): boolean {
    return this.fontOf(n) * 0.72 * this.scale() >= 7;
  }

  showFlowLabel(c: Wire): boolean {
    return c.label.length > 0 && (this.isAttached(c) || (this.scale() >= 0.5 && !c.crowded));
  }

  badgeWidth(n: NodeView): number {
    return (n.badge?.length ?? 0) * 5.6 + 14;
  }

  tagWidth(c: Wire): number {
    return (c.tag?.length ?? 0) * 6.4 + 12 + (c.lock ? 10 : 0);
  }

  glyph(n: NodeView): string {
    return glyphPath(n.glyph);
  }

  /** Échelle qui cadre toute la vue, plafonnée à 125 %. */
  private fitScale(): number {
    const el = this.stage().nativeElement;
    const b = this.box();
    return Math.max(0.05, Math.min(1.25, (el.clientWidth - 2 * MARGIN) / b.w, (el.clientHeight - 2 * MARGIN) / b.h));
  }

  /** Cadre toute la vue (« Tout voir », double-clic sur le fond), sans jamais l'agrandir au-delà de 125 %. */
  fit(): void {
    const el = this.stage().nativeElement;
    const b = this.box();
    const scale = this.fitScale();
    this.scale.set(scale);
    this.offset.set({ x: (el.clientWidth - b.w * scale) / 2 - b.x * scale, y: (el.clientHeight - b.h * scale) / 2 - b.y * scale });
    this.framing = 'tout';
  }

  /**
   * Cadrage d'ouverture : on n'ouvre jamais une vue sous le zoom où les noms restent lisibles (70 %).
   * Si elle ne tient pas à ce zoom, on l'ouvre en haut à gauche ; « Tout voir » montre l'ensemble.
   */
  frame(): void {
    if (this.fitScale() >= MIN_OPEN_SCALE) {
      this.fit();
    } else {
      const b = this.box();
      this.scale.set(MIN_OPEN_SCALE);
      this.offset.set({ x: MARGIN - b.x * MIN_OPEN_SCALE, y: MARGIN - b.y * MIN_OPEN_SCALE });
    }
    this.framing = 'ouverture';
  }

  actualSize(): void {
    const el = this.stage().nativeElement;
    this.zoomAt(1 / this.scale(), el.clientWidth / 2, el.clientHeight / 2);
  }

  zoomBy(factor: number): void {
    const el = this.stage().nativeElement;
    this.zoomAt(factor, el.clientWidth / 2, el.clientHeight / 2);
  }

  /** Zoome en gardant fixe le point d'écran (px, py). */
  private zoomAt(factor: number, px: number, py: number): void {
    const before = this.scale();
    const after = Math.min(4, Math.max(0.05, before * factor));
    const o = this.offset();
    this.offset.set({ x: px - ((px - o.x) * after) / before, y: py - ((py - o.y) * after) / before });
    this.scale.set(after);
    this.framing = null;
  }

  onWheel(event: WheelEvent): void {
    event.preventDefault();
    const rect = this.stage().nativeElement.getBoundingClientRect();
    this.zoomAt(Math.exp(-event.deltaY * 0.0015), event.clientX - rect.left, event.clientY - rect.top);
  }

  /** Le clic qui suit un relâchement n'est pas un choix ; un nouvel appui le redevient aussitôt. */
  private ignoreClick(): void {
    this.justDragged = true;
    clearTimeout(this.clickTimer);
    this.clickTimer = setTimeout(() => (this.justDragged = false), 80);
  }

  onDown(event: PointerEvent): void {
    this.justDragged = false;
    if (event.button !== 0) return;
    this.drag = { x: event.clientX, y: event.clientY, origin: this.offset(), moved: false };
  }

  onMove(event: PointerEvent): void {
    const nd = this.nodeDrag;
    if (nd) {
      const dx = (event.clientX - nd.x) / this.scale();
      const dy = (event.clientY - nd.y) / this.scale();
      if (!nd.moved && Math.hypot(dx, dy) * this.scale() < 3) return;
      nd.moved = true;
      const lead = nd.origin.get(nd.lead)!;
      const next = { ...this.draft() };
      if (nd.mode === 'size') {
        next[nd.lead] = { ...lead, w: Math.max(30, snap(lead.w + dx)), h: Math.max(20, snap(lead.h + dy)) };
      } else {
        // Le nœud saisi se cale sur la grille ; ce qu'il contient le suit du même pas.
        const sx = snap(lead.x + dx) - lead.x;
        const sy = snap(lead.y + dy) - lead.y;
        for (const [id, b] of nd.origin) next[id] = { ...b, x: b.x + sx, y: b.y + sy };
      }
      this.draft.set(next);
      this.movingIds.set(new Set(nd.origin.keys()));
      return;
    }
    const d = this.drag;
    if (!d) return;
    const dx = event.clientX - d.x;
    const dy = event.clientY - d.y;
    if (!d.moved && Math.hypot(dx, dy) < 4) return; // en dessous de 4 px, c'est un clic
    if (!d.moved) {
      d.moved = true;
      this.panning.set(true);
      this.stage().nativeElement.setPointerCapture(event.pointerId);
    }
    this.offset.set({ x: d.origin.x + dx, y: d.origin.y + dy });
    this.framing = null;
  }

  onUp(event: PointerEvent): void {
    if (this.nodeDrag) {
      this.stage().nativeElement.releasePointerCapture(event.pointerId);
      if (this.nodeDrag.moved) {
        this.ignoreClick();
        this.moved.emit();
      } else {
        // Le pointeur est capturé par le plan : le clic n'atteindrait pas la forme.
        this.ignoreClick();
        const n = this.placed().find((x) => x.id === this.nodeDrag!.lead);
        if (n && event.type === 'pointerup') this.choose(n, event.shiftKey);
      }
      this.nodeDrag = null;
      this.movingIds.set(new Set());
      return;
    }
    if (this.drag?.moved) {
      this.stage().nativeElement.releasePointerCapture(event.pointerId);
      this.ignoreClick();
    }
    this.drag = null;
    this.panning.set(false);
  }

  onBackgroundClick(): void {
    if (this.editing() && !this.justDragged) this.marked.set(new Set());
    if (!this.justDragged) this.select.emit(null);
  }

  /** Début d'un déplacement (le nœud et tout ce qu'il contient) ou d'un redimensionnement, en mode réorganisation. */
  onNodeDown(n: DiagramNode, event: PointerEvent, mode: 'move' | 'size'): void {
    this.justDragged = false;
    if (!this.editing() || event.button !== 0) return;
    event.stopPropagation();
    const all = this.placed();
    const ids = mode === 'size' ? [n.id] : [n.id, ...this.descendants(n.id, all)];
    const byId = new Map(all.map((x) => [x.id, x]));
    const origin = new Map(ids.map((id) => { const x = byId.get(id)!; return [id, { x: x.x, y: x.y, w: x.w, h: x.h }] as [string, Box]; }));
    this.nodeDrag = { mode, x: event.clientX, y: event.clientY, origin, lead: n.id, moved: false };
    this.stage().nativeElement.setPointerCapture(event.pointerId);
  }

  private choose(n: DiagramNode, mark: boolean): void {
    if (mark) this.toggleMark(n.id);
    else if (this.composing()) this.select.emit(n);
  }

  private toggleMark(id: string): void {
    this.marked.update((m) => { const next = new Set(m); if (!next.delete(id)) next.add(id); return next; });
  }

  /** Au clavier, en réorganisation : Entrée choisit, Maj + Entrée ou Espace marque pour aligner, les flèches déplacent. */
  onNodeKey(n: DiagramNode, event: KeyboardEvent): void {
    if (!this.editing()) return;
    const step = ({ ArrowLeft: [-10, 0], ArrowRight: [10, 0], ArrowUp: [0, -10], ArrowDown: [0, 10] } as Record<string, [number, number]>)[event.key];
    if (step) {
      const all = this.placed();
      const ids = new Set([n.id, ...this.descendants(n.id, all)]);
      this.draft.update((d) => ({ ...d, ...Object.fromEntries(all.filter((x) => ids.has(x.id)).map((x) => [x.id, { x: x.x + step[0], y: x.y + step[1], w: x.w, h: x.h }])) }));
      this.moved.emit();
    } else if (event.key === ' ' || (event.key === 'Enter' && event.shiftKey)) this.toggleMark(n.id);
    else if (event.key === 'Enter') { if (this.composing()) this.select.emit(n); else this.toggleMark(n.id); }
    else return;
    event.preventDefault();
    event.stopPropagation();
  }

  canAlign(how: Alignment): boolean { return this.marked().size >= needed(how); }

  /** Aligne ou répartit les formes marquées ; comme un déplacement, cela reste un brouillon jusqu'à l'enregistrement. */
  align(how: Alignment): void {
    const boxes = align(this.placed(), this.marked(), how);
    if (Object.keys(boxes).length === 0) return;
    this.draft.update((d) => ({ ...d, ...boxes }));
    this.moved.emit();
  }

  onDragOver(event: DragEvent): void {
    if (!this.composing()) return;
    event.preventDefault();
    if (event.dataTransfer) event.dataTransfer.dropEffect = 'copy';
  }

  onDrop(event: DragEvent): void {
    if (!this.composing()) return;
    event.preventDefault();
    const rect = this.stage().nativeElement.getBoundingClientRect();
    const x = Math.round((event.clientX - rect.left - this.offset().x) / this.scale());
    const y = Math.round((event.clientY - rect.top - this.offset().y) / this.scale());
    this.dropped.emit({ event, x, y, parentId: shapeAt(this.placed(), x, y)?.id ?? null });
  }

  private descendants(id: string, all: DiagramNode[]): string[] {
    const out: string[] = [];
    const walk = (p: string) => all.filter((x) => x.parentId === p).forEach((x) => { out.push(x.id); walk(x.id); });
    walk(id);
    return out;
  }

  /** Disposition calculée (organisation automatique), posée comme brouillon. */
  arrange(): void {
    const all = this.diagram().nodes as DiagramNode[];
    const boxes = autoLayout(
      all.map((n) => ({ id: n.id, parentId: n.parentId ?? null, w: n.w, h: n.h, zone: n.hasChildren, element: !!n.elementId, label: n.name ?? '' })),
      (this.diagram().connections as Connection[]).map((c) => ({ source: c.sourceNodeId, target: c.targetNodeId })));
    this.draft.set(boxes);
    requestAnimationFrame(() => this.fit());
  }

  /** Positions à enregistrer : toutes celles du brouillon, plus celles déjà enregistrées qu'il ne touche pas. */
  layoutToSave(): Record<string, Box> {
    const d = this.draft();
    // À une étape de scénario, les objets ajoutés sont montrés sans appartenir à la vue enregistrée.
    return Object.fromEntries(this.placed().filter((n) => !n.id.startsWith('ajout-')).map((n) => [n.id, d[n.id] ?? { x: n.x, y: n.y, w: n.w, h: n.h }]));
  }

  /** Positions enregistrées : elles quittent le brouillon, sauf si un geste les a changées entre-temps. */
  settle(sent: Record<string, Box>): void {
    this.draft.update((d) => Object.fromEntries(Object.entries(d).filter(([id, b]) => sent[id] !== b)));
  }

  discard(): void {
    this.draft.set({});
  }

  pick(n: DiagramNode, event: Event): void {
    event.stopPropagation();
    if (this.justDragged || this.editing()) return;
    if (n.elementId) this.select.emit(n);
    else if (n.viewRefId) this.openView.emit(n.viewRefId);
    else this.select.emit(null);
  }

  pickFlow(c: Wire, event: Event): void {
    event.stopPropagation();
    if (this.justDragged || this.editing()) return;
    const byId = new Map(this.nodes().map((n) => [n.id, n]));
    this.selectFlow.emit({
      id: c.id, tag: c.tag ?? '', name: c.name, source: byId.get(c.sourceId)?.name ?? '', target: byId.get(c.targetId)?.name ?? '',
      destinationPort: c.destinationPort, protocol: c.protocol, encryption: c.encryption, carried: c.carried,
    });
  }

  open(n: DiagramNode, event: Event): void {
    event.stopPropagation();
    if (this.editing()) return;
    if (n.elementId) this.openObject.emit(n.elementId);
  }

  hexagon(n: NodeView): string {
    const {x, y, w} = n;
    const h = n.h + this.extraOf(n);
    const b = bevel(n);
    return [[x+b,y],[x+w-b,y],[x+w,y+h/2],[x+w-b,y+h],[x+b,y+h],[x,y+h/2]].join(' ');
  }

  diamond(n: NodeView): string {
    const cx = n.x + n.w / 2, cy = n.y + n.h / 2;
    return `${cx},${n.y} ${n.x + n.w},${cy} ${cx},${n.y + n.h} ${n.x},${cy}`;
  }

  isDimmed(n: NodeView): boolean {
    const q = this.find().trim().toLowerCase();
    return q.length > 0 && n.look !== 'zone' && !n.name.toLowerCase().includes(q);
  }

  isAttached(c: Wire): boolean {
    const ids = this.selectedNodeIds();
    return ids.has(c.sourceId) || ids.has(c.targetId);
  }

  /** Contour : la couleur de fond assombrie, pour que chaque forme garde sa teinte sans cerne noir. */
  edge(n: NodeView): string {
    if (n.themed && !this.colorize()) return n.stroke;
    return `color-mix(in srgb, ${n.shown} 58%, ${this.dark() ? '#ffffff' : 'var(--ink)'})`;
  }

  /** Trait du pictogramme : la teinte de la famille, nettement assombrie. */
  ink(n: NodeView): string {
    return n.themed && !this.colorize() ? n.stroke : `color-mix(in srgb, ${n.shown} 30%, var(--ink))`;
  }
  weightOf = weightOf;
}

/** Police du rendu exact (Archi) ; le mode Lisible prend celle du thème (`--display`, Nunito), lue au moment de mesurer. */
const EXACT_FAMILY = "'Segoe UI', system-ui, sans-serif";
function displayFamily(): string {
  const v = typeof document === 'undefined' ? '' : getComputedStyle(document.documentElement).getPropertyValue('--display').trim();
  return v || EXACT_FAMILY;
}
/** Graisse du nom (T5, Camille 29/11) : 800 zone, 700 carte (800 si Archi la met en gras), 400 note et rendu exact. */
export function weightOf(n: { bold: boolean; look: string }): number {
  return n.look === 'exact' ? (n.bold ? 650 : 400) : n.look === 'zone' ? 800 : n.look === 'note' ? 400 : n.bold ? 800 : 700;
}
const measures = new Map<string, Measure>();
/** Mesure du nom avec la police et la graisse qu'il aura à l'écran. */
function measureFor(n: NodeView): Measure {
  const weight = weightOf(n), family = n.look === 'exact' ? EXACT_FAMILY : displayFamily();
  const key = weight + '|' + family;
  let m = measures.get(key);
  if (!m) measures.set(key, (m = canvasMeasure(weight, family)));
  return m;
}
/** La police du thème arrive après le premier rendu : on vide les mesures et on recalcule une fois qu'elle est là. */
export function themeFontReady(): Promise<void> {
  if (typeof document === 'undefined' || !document.fonts) return Promise.resolve();
  return document.fonts.load('600 16px ' + displayFamily()).then(() => { measures.clear(); }, () => undefined);
}

/** Carte ou rond : pictogramme devant le nom si la forme est allongée, sinon nom centré et pictogramme en coin. */
function bevel(n: DiagramNode): number { return Math.min(n.w * .18, n.h * .25); }

function layoutCard(n: NodeView): void {
  const pad = Math.max(5, Math.min(12, n.h * 0.16));
  const wide = n.w >= 2 * n.h;
  if (wide) {
    const g = Math.max(11, Math.min(n.h * 0.44, 30));
    const inset = n.look === 'rond' ? (n.h - g) / 2 : pad;
    n.glyphBox = { x: n.x + inset, y: n.y + (n.h - g) / 2, w: g, h: g };
    n.text = { x: n.x + inset + g + pad * 0.8, y: n.y + 2, w: n.w - inset - g - pad * 1.8, h: n.h - 4 };
    n.left = true;
  } else {
    const g = Math.max(9, Math.min(n.h * 0.2, 16));
    n.glyphBox = n.h >= 44 && n.w >= 70 ? { x: n.x + 5, y: n.y + 5, w: g, h: g } : null;
    n.text = { x: n.x + pad, y: n.y + 2, w: n.w - 2 * pad, h: n.h - 4 };
  }
  // La plus grande police à laquelle le nom tient entre deux mots, sur trois lignes au plus, plafonnée à 30 % de la
  // hauteur de la forme ; puis 11 px au minimum ; puis abrégé à la fin d'un mot (charte §2.1).
  const max = Math.max(LABEL_MIN_FONT, Math.min(n.h * 0.3, 44));
  const measure = measureFor(n);
  let fit = fitLabel(n.name, n.text.w, n.text.h, { max, measure });
  // Forme allongée dont le nom ne tient pas derrière le pictogramme (tronqué ou sous 11 px) : le pictogramme passe en
  // coin, le nom prend la largeur.
  if (wide && (fit.truncated || fit.font < LABEL_MIN_FONT)) {
    const g = Math.max(9, Math.min(n.h * 0.2, 16));
    const text = { x: n.x + pad, y: n.y + 2, w: n.w - 2 * pad, h: n.h - 4 };
    const roomy = fitLabel(n.name, text.w, text.h, { max, measure });
    // Un nom entier l'emporte sur un nom abrégé, puis la plus grande police.
    if (Number(!roomy.truncated) * 1000 + roomy.font > Number(!fit.truncated) * 1000 + fit.font) {
      fit = roomy;
      n.text = text;
      n.left = false;
      n.glyphBox = n.h >= 44 && n.w >= 70 && n.look === 'carte' ? { x: n.x + 5, y: n.y + 5, w: g, h: g } : null;
    }
  }
  n.fit = fit;
  n.font = fit.font;
}

/** Note, forme de dessin, rendu « Comme dans Archi » : la police d'Archi est gardée, le nom est coupé entre deux mots. */
function layoutPlain(n: NodeView): void {
  n.fit = fitLabel(n.name, n.text.w, n.text.h, { max: n.font, min: n.font, floor: n.font, maxLines: 99, measure: measureFor(n) });
}

/** Zone : titre en haut à gauche, dans l'espace laissé libre au-dessus des éléments contenus. */
function layoutZone(n: NodeView, exact: boolean): void {
  n.left = true;
  if (exact) {
    n.text = { x: n.x + 6, y: n.y + 4, w: n.w - 12, h: Math.min(n.h, n.fontSize * 4) };
    n.fit = fitLabel(n.name, n.text.w, n.text.h, { max: n.font, min: n.font, floor: n.font, maxLines: 99, measure: measureFor(n) });
    return;
  }
  const room = n.header < n.h ? n.header : n.h * 0.3;
  n.font = Math.max(9, Math.min(room * 0.62, n.fontSize * 1.33 * 1.5, n.h * 0.2, 30));
  n.text = { x: n.x + 8, y: n.y + Math.max(2, (room - n.font * 1.25) / 2), w: n.w - 16, h: n.font * 1.3 };
  n.fit = fitLabel(n.name, n.text.w, n.text.h, { max: n.font, min: n.font, floor: n.font, maxLines: 1, measure: measureFor(n) });
}

/** Coude à angles droits entre deux formes : sortie par le côté qui fait face, segment du milieu perpendiculaire. */
function elbow(s: Rect, t: Rect): Point[] {
  const sc = { x: s.x + s.w / 2, y: s.y + s.h / 2 };
  const tc = { x: t.x + t.w / 2, y: t.y + t.h / 2 };
  const dx = tc.x - sc.x;
  const dy = tc.y - sc.y;
  // Formes l'une au-dessus de l'autre (recouvrement horizontal) : départ vertical.
  const vertical = Math.min(s.x + s.w, t.x + t.w) > Math.max(s.x, t.x) || Math.abs(dy) > Math.abs(dx) * 1.5;
  if (vertical) {
    const a = { x: sc.x, y: dy >= 0 ? s.y + s.h : s.y };
    const b = { x: tc.x, y: dy >= 0 ? t.y : t.y + t.h };
    if (Math.abs(a.x - b.x) < 1) return [a, b];
    const my = (a.y + b.y) / 2;
    return [a, { x: a.x, y: my }, { x: b.x, y: my }, b];
  }
  const a = { x: dx >= 0 ? s.x + s.w : s.x, y: sc.y };
  const b = { x: dx >= 0 ? t.x : t.x + t.w, y: tc.y };
  if (Math.abs(a.y - b.y) < 1) return [a, b];
  const mx = (a.x + b.x) / 2;
  return [a, { x: mx, y: a.y }, { x: mx, y: b.y }, b];
}

/** Point du bord du nœud sur le segment qui relie son centre au point visé (rendu exact). */
function borderPoint(n: Rect, toward: Point): Point {
  const cx = n.x + n.w / 2;
  const cy = n.y + n.h / 2;
  const dx = toward.x - cx;
  const dy = toward.y - cy;
  if (dx === 0 && dy === 0) return { x: cx, y: cy };
  const k = Math.min(dx === 0 ? Infinity : n.w / 2 / Math.abs(dx), dy === 0 ? Infinity : n.h / 2 / Math.abs(dy));
  return { x: Math.round(cx + dx * Math.min(k, 1)), y: Math.round(cy + dy * Math.min(k, 1)) };
}

function luminance(hex: string): number {
  const m = /^#([0-9a-f]{6})$/i.exec(hex);
  if (!m) return 1;
  const v = parseInt(m[1], 16);
  return (0.299 * (v >> 16) + 0.587 * ((v >> 8) & 255) + 0.114 * (v & 255)) / 255;
}

/** Abrège à la fin d'un mot (charte §2.1) ; un mot seul trop long est le seul cas coupé, faute de mieux. */
function shorten(text: string | null | undefined, max: number): string | null {
  if (!text) return null;
  if (text.length <= max) return text;
  const head = text.slice(0, max - 1);
  const cut = head.lastIndexOf(' ');
  return (cut > 0 ? head.slice(0, cut) : head).trimEnd() + '…';
}

/** Coupe un libellé aux espaces en lignes d'au plus « width » caractères ; le surplus est abrégé. */
function wrap(text: string | null, width: number, maxLines: number): string[] {
  if (!text) return [];
  const lines: string[] = [];
  let current = '';
  for (const word of text.trim().split(/\s+/)) {
    if (current && (current + ' ' + word).length > width) {
      lines.push(current);
      current = word;
    } else current = current ? current + ' ' + word : word;
  }
  if (current) lines.push(current);
  if (lines.length > maxLines) {
    lines.length = maxLines;
    lines[maxLines - 1] = shorten(lines[maxLines - 1] + ' …', width)!;
  }
  return lines.map((l) => shorten(l, width + 2)!);
}
