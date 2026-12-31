import { downloadImage, ImageFormat } from '../diagram-image';
import { ComposePanel, DRAG_TYPE, Runner } from '../features/drawing/compose-panel';
import { Alignment } from '../features/drawing/model';
import { DrawingLayoutPanel } from '../features/qualification/drawing-layout-panel';
import { Component, ElementRef, OnDestroy, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { ScopeNote } from '../scope-note';
import { NgTemplateOutlet } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { Api, SOURCE_LABELS } from '../api';
import { DiagramNode, DiagramView, FlowPick } from '../diagram-view';
import { NoteGauge } from '../note-gauge';
import { Session } from '../session';
import { scoreAction } from '../notation';
import { NavState } from '../nav';
import { readPref, readText, writePref, writeText } from '../prefs';

/**
 * Atelier des vues : le plan occupe tout l'écran disponible. L'arborescence se replie à gauche,
 * la fiche de l'élément sélectionné s'ouvre à droite sans quitter la vue.
 */
@Component({
  imports: [ComposePanel, DrawingLayoutPanel, RouterLink, NgTemplateOutlet, DiagramView, NoteGauge, ScopeNote],
  host: { '(document:fullscreenchange)': 'syncFullscreen()', '(document:keydown.escape)': 'selected.set(null); flow.set(null)', '(document:click)': 'closeMenu($event)' },
  template: `
    <div class="workspace" #workspace>
      @if (composing() && diagram(); as d) {
        <app-compose-panel [diagram]="d" [run]="compose" [picked]="picked()" (archived)="archiveView()" />
      }
      @if (treeOpen() && !composing()) {
        <aside class="pane tree">
          <div class="pane-head">
            <h2>Cartographies</h2>
            <button type="button" class="icon" title="Replier l'arborescence" aria-label="Replier l'arborescence" (click)="setTree(false)">«</button>
          </div>
          @if (canCompose()) {
            @if (naming()) {
              <form class="newview" (submit)="createView($event)">
                <label>Nom de la nouvelle vue <input type="text" #newName autocomplete="off" (keydown.escape)="naming.set(false)" /></label>
                @if (createError()) { <span class="error" role="alert">{{ createError() }}</span> }
                <div><button type="submit" [disabled]="saving()">Créer</button> <button type="button" class="ghost" (click)="naming.set(false)">Annuler</button></div>
              </form>
            } @else { <button type="button" class="ghost newbutton" (click)="startNaming()">Nouvelle vue</button> }
          }
          <input type="search" placeholder="Chercher une vue" [value]="treeFilter()" (input)="treeFilter.set($any($event.target).value)" />
          <div class="pane-body">
            @if (treeFilter().trim()) {
              @for (d of matches(); track d.id) {
                <a [routerLink]="['/vues', d.id]" [class.on]="d.id === id()">{{ clean(d.name) }}<span class="path">{{ d.path }}</span></a>
              } @empty {
                <p class="muted small">Aucune vue ne porte ce nom.</p>
              }
            } @else {
              <ng-template #folder let-f>
                <details [open]="isOpen(f)">
                  <summary>{{ clean(f.label) || '(racine)' }} <span class="count">{{ count(f) }}</span></summary>
                  @for (d of f.diagrams; track d.id) { <a [routerLink]="['/vues', d.id]" [class.on]="d.id === id()">{{ clean(d.name) }}</a> }
                  @for (c of f.children; track $index) { <ng-container [ngTemplateOutlet]="folder" [ngTemplateOutletContext]="{ $implicit: c }" /> }
                </details>
              </ng-template>
              @for (f of roots().folders; track $index) {
                @if (count(f) > 0) { <ng-container [ngTemplateOutlet]="folder" [ngTemplateOutletContext]="{ $implicit: f }" /> }
              }
              @for (d of roots().unfiled; track d.id) { <a [routerLink]="['/vues', d.id]" [class.on]="d.id === id()">{{ clean(d.name) }}</a> }
            }
          </div>
        </aside>
      }

      <section class="plan">
        <header class="bar">
          @if (diagram(); as d) {
            <div class="title">
              <h1 [title]="d.documentation || d.name">{{ d.name }}</h1>
              <span class="muted small">{{ d.nodes.length }} éléments, {{ d.connections.length }} connexions</span>
            </div>
          } @else {
            <div class="title"><h1>Cartographies</h1></div>
          }
          @if (!treeOpen() && !composing()) { <button type="button" class="ghost" (click)="setTree(true)">Vues</button> }
          @if (diagram()?.source === 'saisie' && !diagram()?.archived && canCompose() && !editing()) { <button type="button" (click)="startComposing()">Composer</button> }
          @if (diagram(); as d) {
            <input type="search" class="find" placeholder="Repérer un élément" [value]="find()" (input)="find.set($any($event.target).value)" />
          }
          <button type="button" (click)="toggleFullscreen()">{{ fullscreen() ? 'Quitter le plein écran' : 'Plein écran' }}</button>
          @if (diagram()) {
            <details class="menu" #display>
              <summary class="btn ghost">Réglages avancés</summary>
              <div class="panel">
                <label>Rendu
                  <select (change)="setRendering($any($event.target).value)">
                    <option value="soigne" [selected]="!exact() && !byType()">Lisible (recommandé)</option>
                    <option value="types" [selected]="byType()">Selon le métamodèle</option>
                    <option value="exact" [selected]="exact()">Dessin d’origine</option>
                  </select>
                </label>
                @if (exact()) {
                <label>Couleurs
                  <select (change)="mode.set($any($event.target).value)">
                    <option value="diagramme" [selected]="mode() === 'diagramme'">Dessin d’origine</option>
                    <option value="metamodele" [selected]="mode() === 'metamodele'">Par type d'élément</option>
                  </select>
                </label>
                }
                <label>Calque
                  <select [disabled]="exact()" (change)="setLayer($any($event.target).value)">
                    <option value="" [selected]="layer() === ''">Aucun</option>
                    @for (l of diagram().layers; track l.key) { <option [value]="l.key" [selected]="layer() === l.key">{{ l.label }}</option> }
                  </select>
                </label>
                <label class="check"><input type="checkbox" [checked]="colorize()" [disabled]="exact() || layer() === ''" (change)="setColorize($any($event.target).checked)" />
                  Colorer les cartes selon le calque</label>
                <label class="check"><input type="checkbox" [checked]="dark()" (change)="setDark($any($event.target).checked)" /> Fond sombre</label>
                <p class="muted small">Le calque affiche une propriété en pastille sur les cartes. Les propriétés proposées se règlent dans le métamodèle.</p>
                @if (!editing()) {
                  <button type="button" class="ghost" [disabled]="loading() || saving() || !!exporting()" (click)="exportImage('png')">
                    {{ exporting() === 'png' ? 'Création du PNG…' : 'Exporter le cadrage en PNG' }}
                  </button>
                  <div class="formats">
                    <button type="button" class="ghost" [disabled]="loading() || saving() || !!exporting()" (click)="exportImage('svg')">En SVG</button>
                    <button type="button" class="ghost" [disabled]="loading() || saving() || !!exporting()" (click)="exportImage('pdf')">En PDF (A4)</button>
                  </div>
                  <span class="muted small">Dessin sans menus ni légende. En SVG, les lignes de texte coupées par le cadre sont omises. Protégez cette copie locale et supprimez-la après usage.</span>
                  @if (imageError()) { <span role="alert">Image indisponible. Réduisez la fenêtre ou réessayez.</span> }
                }
                <div class="actions">
                  <a class="btn ghost" [href]="api.url('/export/archimate?diagram=' + diagram().id)">Exporter vers Archi</a>
                  <!-- Droit serveur : AccessRules.cs, écriture sous /api/diagrams → contributeur. L'export est une lecture (lecteur). -->
                  @if (canArrange() && !editing()) { <button type="button" class="ghost" (click)="startEditing()">Réorganiser</button> }
                </div>
              </div>
            </details>
          }
        </header>

        @if (editing() && diagram(); as d) {
          <div class="editbar" role="toolbar" [attr.aria-label]="composing() ? 'Composer la vue' : 'Réorganiser la vue'">
            <span class="small">Glissez une forme pour la déplacer (son contenu suit), la poignée en bas à droite pour la redimensionner. Maj + clic marque les formes à aligner.
              @if (composing()) { Chaque geste est enregistré. }</span>
            <span class="aligns" role="group" aria-label="Aligner les formes marquées">
              @for (a of alignments; track a.how) { <button type="button" class="ghost" [title]="a.title" [disabled]="!plan()?.canAlign(a.how)" (click)="plan()?.align(a.how)">{{ a.label }}</button> }
            </span>
            <button type="button" class="ghost" [disabled]="d.nodes.length === 0" (click)="arrange()">Organiser automatiquement</button>
            @if (moveError()) { <span class="error" role="alert">{{ moveError() }}</span> }
            @if (composing()) {
              <button type="button" class="ghost" [disabled]="saving() || !undo().length" (click)="undoMove()">Annuler le déplacement</button>
              <button type="button" [disabled]="saving()" (click)="stopComposing()">Terminer</button>
            } @else {
            @if (d.layout) { <button type="button" class="ghost" [disabled]="saving()" (click)="resetLayout()">Revenir à la disposition d'origine</button> }
            <button type="button" class="ghost" (click)="stopEditing()">Annuler</button>
            <button type="button" [disabled]="saving() || !plan()?.dirty()" (click)="saveLayout()">Enregistrer</button>
            }
          </div>
        }
        @if (loading()) {
          <div class="empty stagelike"><p class="muted">Chargement de la vue…</p></div>
        } @else if (failed()) {
          <div class="empty">
            <p><b>La vue n'a pas pu être chargée.</b></p>
            <p><button type="button" (click)="reload()">Réessayer</button></p>
          </div>
        } @else if (diagram(); as d) {
          @if (d.source === 'drawio' && canReturnLayout() && !editing() && !saving()) {
            <app-drawing-layout-panel [id]="d.id" [updated]="returnedCount()" (applied)="refreshLayout($event)" />
          }
          @if (d.nodes.length === 0 && !composing()) {
            <div class="empty">
              <p><b>Cette vue ne contient aucun élément.</b></p>
              <p><button type="button" class="ghost" (click)="setTree(true)">Voir la liste des vues</button></p>
            </div>
          } @else {
            @if (d.nodes.length > denseThreshold) {
              <p class="dense small" role="note">Vue très chargée : utilisez « Repérer un élément » ou ouvrez une zone.</p>
            }
            @if ($any(d).scopeTrimmed) { <app-scope-note text="Des éléments d'infrastructure de ce dessin ne sont pas affichés." /> }
            <app-diagram-view #plan [composing]="composing()" (moved)="onMoved()" (dropped)="onDropped($event)" [byType]="byType()" [editing]="editing()" [diagram]="d" [selectedId]="selected()" [find]="find()" [dark]="dark()" [exact]="exact()" [layer]="layer()" [colorize]="colorize()"
              [pickedFlow]="flow()?.id ?? null" (selectFlow)="onFlow($event)"
              (select)="onSelect($event)" (openObject)="go(['/objets', $event])" (openView)="go(['/vues', $event])" />
          }
        } @else {
          <div class="empty">
            <p><b>Choisissez une vue dans l'arborescence.</b></p>
            <p class="muted">Molette pour zoomer, glisser pour se déplacer, clic sur un élément pour lire sa fiche sans quitter la vue.</p>
          </div>
        }
      </section>

      @if (flow(); as f) {
        <aside class="pane inspector" aria-label="Flux">
          <div class="pane-head">
            <h2><span class="chip">{{ f.tag }}</span> {{ f.name || '(flux sans nom)' }}</h2>
            <button type="button" class="icon" title="Fermer (Échap)" aria-label="Fermer le flux" (click)="flow.set(null)">×</button>
          </div>
          <div class="pane-body">
            <p>{{ f.source }} → {{ f.target }}</p>
            <h3>Données transportées</h3>
            @for (d of f.carried; track $index) { <div class="line">{{ d }}</div> }
            @empty { <p class="muted small">Aucune donnée du catalogue n'est rattachée à ce flux.</p> }
            <!-- Un champ attendu par la méthode et vide se montre vide : il ne disparaît pas (recette C2/C3, revue Camille L6). -->
            <h3>Échange</h3>
            <dl class="props">
              @if (f.destinationPort) { <dt>Port de destination</dt><dd>{{ f.destinationPort }}</dd> }
              <dt>Protocole</dt><dd [class.muted]="!f.protocol">{{ f.protocol || 'non renseigné' }}</dd>
              <dt>Chiffrement</dt><dd [class.muted]="!f.encryption">{{ f.encryption || 'non renseigné' }}</dd>
            </dl>
          </div>
        </aside>
      }

      @if (detail(); as o) {
        <aside class="pane inspector">
          <div class="pane-head">
            <h2><span class="swatch" [style.background]="o.effectiveVisual.fill"></span>{{ o.brief.name || '(sans nom)' }}</h2>
            <button type="button" class="icon" title="Fermer (Échap)" aria-label="Fermer la fiche" (click)="selected.set(null)">×</button>
          </div>
          <div class="pane-body">
            <p class="chips">
              <span class="chip info">{{ o.brief.typeLabel }}</span>
              <span class="chip">{{ o.brief.layerLabel }}</span>
              <span class="chip">{{ sources[o.brief.source] ?? o.brief.source }}</span>
            </p>
            @if (o.object.documentation) { <p class="doc">{{ o.object.documentation }}</p> }

            @if (score(); as s) {
              <h3>Notation d'urbanisation</h3>
              <dl class="notes">
                <dt>Criticité métier</dt><dd><app-note-gauge [value]="s.assessment.cm" /></dd>
                @for (c of s.grid.criteria; track c.code) {
                  <dt [title]="c.label">{{ c.code }} {{ c.label }}</dt><dd><app-note-gauge [value]="s.result.notes[c.code]" [lowUnder]="2" /></dd>
                }
              </dl>
              @if (s.result.computedDecision) {
                <p>Décision calculée : <span class="chip" [class.bad]="s.result.computedDecision === 'À instruire'">{{ s.result.computedDecision }}</span></p>
              } @else {
                <p class="muted small">Notation incomplète : pas de décision calculée.</p>
              }
            }

            @if (o.properties.length) {
              <h3>Propriétés</h3>
              <dl class="props">
                @for (p of o.properties; track $index) { <dt>{{ p.label }}</dt><dd>{{ p.value }}</dd> }
              </dl>
            }

            @if (o.projects.length) {
              <h3>Projets qui le touchent</h3>
              @for (p of o.projects; track p.projectId) {
                <div class="line"><a [routerLink]="['/projets', p.projectId]">{{ p.projectName }}</a> <span class="chip">{{ p.nature }}</span></div>
              }
            }

            <h3>Relations ({{ o.outgoing.length + o.incoming.length }})</h3>
            @for (r of o.outgoing.slice(0, 12); track r.id) {
              <div class="line"><span class="muted">{{ r.typeLabel }} →</span> <a href="" (click)="focusOn(r.other?.id, $event)">{{ r.other?.name }}</a></div>
            }
            @for (r of o.incoming.slice(0, 12); track r.id) {
              <div class="line"><a href="" (click)="focusOn(r.other?.id, $event)">{{ r.other?.name }}</a> <span class="muted">→ {{ r.typeLabel }}</span></div>
            }
            @if (o.outgoing.length > 12 || o.incoming.length > 12) { <p class="muted small">Liste abrégée : la fiche complète les montre toutes.</p> }

            @if (o.diagrams.length > 1) {
              <h3>Aussi présent dans</h3>
              @for (v of o.diagrams; track v.id) {
                @if (v.id !== id()) { <div class="line"><a [routerLink]="['/vues', v.id]">{{ v.name }}</a></div> }
              }
            }
          </div>
          <div class="pane-foot">
            <a class="btn" [routerLink]="['/objets', o.brief.id]">Ouvrir la fiche</a>
            <a class="btn ghost" routerLink="/impact" [queryParams]="{ objet: o.brief.id }">Analyser l'impact</a>
            @if (scoreLabel(o); as label) { <a class="btn ghost" [routerLink]="['/portefeuille', o.brief.id]">{{ label }}</a> }
          </div>
        </aside>
      }
    </div>
  `,
  styles: `
    .workspace { display: flex; height: 100%; background: var(--bg); }
    .pane { flex: none; display: flex; flex-direction: column; background: var(--card); min-height: 0; }
    .pane.tree { width: 300px; border-right: 1px solid var(--line); }
    .pane.inspector { width: 360px; border-left: 1px solid var(--line); }
    .pane-head { display: flex; align-items: flex-start; gap: 8px; padding: 14px 14px 10px; }
    .pane-head h2 { flex: 1; margin: 0; font-size: 16px; line-height: 1.25; overflow-wrap: anywhere; }
    .newview, .newbutton { margin: 0 14px 10px; }
    .newview, .newview label { display: grid; gap: 6px; font-size: 13px; }
    .formats { display: flex; gap: 8px; }
    .editbar span.aligns { flex: 0 1 auto; min-width: 0; display: flex; gap: 4px; flex-wrap: wrap; }
    .editbar span.error { flex: 1 1 100%; }
    .pane > input { margin: 0 14px 10px; }
    .pane-body { flex: 1; overflow: auto; padding: 0 14px 14px; }
    .pane-foot { display: flex; gap: 8px; padding: 12px 14px; border-top: 1px solid var(--line); }
    button.icon { border: 0; background: transparent; color: var(--muted); font-size: 18px; line-height: 1; padding: 4px 8px; }
    button.icon:hover { background: var(--accent-soft); color: var(--ink); }

    .tree details { margin-left: 10px; }
    .tree .pane-body > details { margin-left: 0; }
    .tree summary { padding: 4px 0; font-weight: 600; }
    .tree .count { color: var(--muted); font-weight: 400; font-size: 12px; margin-left: 4px; }
    .tree a { display: block; padding: 4px 8px 4px 14px; border-radius: 5px; text-decoration: none; color: var(--ink); font-size: 13px; }
    .tree a:hover { background: var(--accent-soft); }
    .tree a.on { background: var(--accent); color: var(--sur-accent); }
    .tree a .path { display: block; font-size: 11px; opacity: .7; }

    .plan { flex: 1; min-width: 0; display: flex; flex-direction: column; }
    .bar { display: flex; align-items: center; gap: 10px; padding: 8px 14px; background: var(--card); border-bottom: 1px solid var(--line); flex-wrap: wrap; }
    .bar .title { flex: 1 1 260px; min-width: 0; }
    /* Le titre passe en premier et s'affiche en entier, sur deux lignes si besoin. */
    .bar h1 { margin: 0; font-size: 17px; line-height: 1.2; overflow-wrap: anywhere; display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 2; overflow: hidden; }
    .bar .title span { display: block; white-space: nowrap; }
    .bar .find { width: 21ch; }
    .menu { position: relative; }
    .menu summary { list-style: none; padding: 6px 12px; }
    .menu summary::-webkit-details-marker { display: none; }
    .menu[open] summary { background: var(--accent-soft); border-color: var(--accent); }
    .menu .panel { position: absolute; right: 0; top: calc(100% + 6px); z-index: 5; width: 300px; padding: 14px; display: grid; gap: 10px;
      background: var(--card); border: 1px solid var(--line); border-radius: 10px; box-shadow: 0 8px 24px #14262d2e; }
    .menu label { display: grid; gap: 3px; font-size: 12.5px; color: var(--muted); }
    .menu label.check { display: flex; align-items: center; gap: 7px; color: var(--ink); font-size: 13.5px; }
    .menu select { width: 100%; }
    .menu p { margin: 0; }
    .menu .actions { display: flex; gap: 8px; flex-wrap: wrap; padding-top: 6px; border-top: 1px solid var(--line); }
    .dense { margin: 0; padding: 6px 14px; background: var(--warn-soft); border-bottom: 1px solid var(--warn-soft); }
    app-diagram-view { flex: 1; }
    .editbar { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; padding: 8px 14px; background: var(--accent-soft); border-bottom: 1px solid var(--line-fort); }
    .editbar span { flex: 1; min-width: 240px; }
    .empty { flex: 1; display: grid; place-content: center; text-align: center; padding: 24px; }
    .empty p { margin: 0 0 6px; max-width: 46ch; }

    .inspector h3 { margin: 18px 0 6px; font-size: 12.5px; color: var(--muted); font-weight: 600; }
    .inspector .chips { margin: 0 0 10px; display: flex; gap: 4px; flex-wrap: wrap; }
    .inspector .doc { margin: 0; white-space: pre-wrap; }
    .inspector dl { margin: 0; }
    .inspector dl.props dt { color: var(--muted); font-size: 12px; margin-top: 8px; }
    .inspector dl.props dd { margin: 0; white-space: pre-wrap; overflow-wrap: anywhere; }
    .inspector dl.notes { display: grid; grid-template-columns: 1fr auto; gap: 5px 12px; align-items: center; margin-bottom: 10px; }
    .inspector dl.notes dt { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .inspector dl.notes dd { margin: 0; }
    .inspector .line { padding: 3px 0; border-bottom: 1px solid var(--line); overflow-wrap: anywhere; }
  `,
})
export class ViewsPage implements OnDestroy {
  api = inject(Api);
  private router = inject(Router);
  private workspace = viewChild.required<ElementRef<HTMLElement>>('workspace');
  private display = viewChild<ElementRef<HTMLDetailsElement>>('display');
  plan = viewChild<DiagramView>('plan');
  session = inject(Session);
  scoreLabel(o: { scorable?: boolean; hasAssessment: boolean }): string | null { return scoreAction(!!o.scorable, o.hasAssessment, this.session.can('contributeur')); }
  private nav = inject(NavState);
  editing = signal(false);
  loading = signal(false);
  failed = signal(false);
  /** Au-delà, une note invite à repérer un élément ou à ouvrir une zone (seuil à confirmer, maquette du tracé des liens). */
  readonly denseThreshold = 150;
  saving = signal(false);
  exporting = signal<ImageFormat | null>(null);
  imageError = signal(false);

  async exportImage(format: ImageFormat): Promise<void> {
    const view = this.plan();
    const diagram = this.diagram();
    if (!view || !diagram || this.loading() || this.editing() || this.saving() || this.exporting()) return;
    this.exporting.set(format);
    this.imageError.set(false);
    try {
      const image = await view.image(format);
      if (view === this.plan() && diagram === this.diagram() && !this.editing()) downloadImage(image, format);
    } catch {
      this.imageError.set(true);
    } finally {
      this.exporting.set(null);
    }
  }

  /** Composer (EF-60) : seulement une vue dessinée ici ; les autres gardent leur maître. Droit serveur : contributeur. */
  composing = signal(false);
  naming = signal(false);
  createError = signal('');
  moveError = signal('');
  picked = signal<{ id: string; n: number } | null>(null);
  private newName = viewChild<ElementRef<HTMLInputElement>>('newName');
  private panel = viewChild(ComposePanel);
  private queue: Promise<unknown> = Promise.resolve();
  private picks = 0;
  undo = signal<Record<string, unknown>[]>([]);
  canCompose = computed(() => this.session.can('contributeur') && !this.session.business() && !this.session.apercu() && !this.api.etat && !this.session.statique());
  readonly alignments: { how: Alignment; label: string; title: string }[] = [
    { how: 'gauche', label: 'À gauche', title: 'Aligner les bords gauches' },
    { how: 'haut', label: 'En haut', title: 'Aligner les bords hauts' },
    { how: 'colonne', label: 'En colonne', title: 'Centrer sur une même verticale' },
    { how: 'ligne', label: 'En ligne', title: 'Centrer sur une même horizontale' },
    { how: 'repartir-x', label: 'Répartir en largeur', title: 'Même espace entre au moins trois formes, de gauche à droite' },
    { how: 'repartir-y', label: 'Répartir en hauteur', title: 'Même espace entre au moins trois formes, de haut en bas' },
  ];

  startNaming(): void {
    this.createError.set('');
    this.naming.set(true);
    setTimeout(() => this.newName()?.nativeElement.focus());
  }

  async createView(event: Event): Promise<void> {
    event.preventDefault();
    this.saving.set(true);
    this.createError.set('');
    try {
      const d = await this.api.post('/diagrams', { name: this.newName()?.nativeElement.value ?? '' });
      this.naming.set(false);
      this.tree.set(await this.api.get('/folders'));
      // La fiche de la vue est une autre route : l'intention voyage avec la navigation.
      await this.router.navigate(['/vues', d.id], { state: { composer: d.id } });
    } catch (e: any) { this.createError.set(e.message); }
    finally { this.saving.set(false); }
  }

  startComposing(): void {
    this.startEditing();
    this.picked.set(null);
    this.moveError.set('');
    this.undo.set([]);
    this.composing.set(true);
  }

  async stopComposing(): Promise<void> {
    await this.queue;
    this.composing.set(false);
    this.stopEditing();
  }

  /** Les écritures d'une vue passent l'une après l'autre : la dernière réponse reçue est toujours la plus récente. */
  perform: Runner = (op) => {
    const id = this.id();
    const next = this.queue.then(async () => {
      this.saving.set(true);
      try {
        const d = await op();
        if (this.id() === id && d?.id === id) this.diagram.set(d);
        return null;
      } catch (e: any) {
        // Une autre personne a pu changer la vue : montrer ce qu'elle est maintenant.
        const now = await this.api.get(`/diagrams/${id}?visuel=metamodele`).catch(() => null);
        if (now && this.id() === id) { this.plan()?.discard(); this.diagram.set(now); }
        return (e.message as string) || 'Modification impossible.';
      } finally { this.saving.set(false); }
    });
    this.queue = next;
    return next;
  };

  /** Geste du panneau. Il peut agrandir un cadre ou déplacer une forme : les déplacements d'avant ne s'annulent plus. */
  compose: Runner = async (op) => {
    const problem = await this.perform(op);
    if (!problem) this.undo.set([]);
    return problem;
  };

  async onMoved(): Promise<void> {
    const d = this.diagram();
    const view = this.plan();
    if (!this.composing() || !d || !view) return;
    const boxes = view.draft();
    if (!Object.keys(boxes).length) return;
    this.moveError.set((await this.perform(async () => {
      // Relu à son tour dans la file : la position d'avant ce geste, pas d'avant les précédents.
      const before = Object.fromEntries(this.diagram().nodes.filter((n: any) => boxes[n.id]).map((n: any) => [n.id, { x: n.x, y: n.y, w: n.w, h: n.h }]));
      const saved = await this.api.put(`/diagrams/${d.id}/layout`, { boxes });
      this.undo.update((u) => [...u.slice(-19), before]);
      view.settle(boxes);
      return saved;
    })) ?? '');
  }

  /** Annule le dernier déplacement ; une forme retirée depuis est ignorée. */
  async undoMove(): Promise<void> {
    const last = this.undo().at(-1);
    if (!last) return;
    this.undo.update((u) => u.slice(0, -1));
    this.moveError.set((await this.perform(() => {
      const d = this.diagram();
      const here = new Set(d.nodes.map((n: any) => n.id));
      return this.api.put(`/diagrams/${d.id}/layout`, { boxes: Object.fromEntries(Object.entries(last).filter(([id]) => here.has(id))) });
    })) ?? '');
  }

  arrange(): void {
    this.plan()?.arrange();
    this.onMoved();
  }

  onDropped(drop: { event: DragEvent; x: number; y: number; parentId: string | null }): void {
    const id = drop.event.dataTransfer?.getData(DRAG_TYPE);
    if (id) this.panel()?.add(id, '', { x: drop.x, y: drop.y, parentId: drop.parentId });
  }

  async archiveView(): Promise<void> {
    const id = this.id();
    const problem = await this.perform(() => this.api.delete(`/diagrams/${id}`));
    if (problem) return this.moveError.set(problem);
    this.composing.set(false);
    this.editing.set(false);
    this.tree.set(await this.api.get('/folders'));
    this.go(['/vues']);
  }

  id = input<string>();
  tree = signal<any>(null);
  diagram = signal<any>(null);
  /** En rendu fidèle, utiliser les couleurs du dessin source par défaut. */
  byType = signal(false);
  mode = signal('diagramme');
  find = signal('');
  treeFilter = signal('');
  treeOpen = signal(readPref('vues.arbre', true));
  dark = signal(readPref('vues.sombre', false));
  exact = signal(readPref('vues.exact', false));
  /** Calque choisi par l'utilisateur ; mémorisé dans son navigateur, sans toucher à la vue. */
  layer = signal(readText('vues.calque', 'cm'));
  colorize = signal(readPref('vues.colorer', false));
  fullscreen = signal(false);
  /** Identifiant de l'objet sélectionné dans le plan, et sa fiche chargée. */
  selected = signal<string | null>(null);
  /** Flux dont le panneau est ouvert (clic sur sa pastille). */
  flow = signal<FlowPick | null>(null);
  detail = signal<any>(null);
  score = signal<any>(null);
  sources = SOURCE_LABELS;

  /**
   * Réorganiser écrit la disposition : c'est le seul droit du menu « Réglages avancés ». Il suit la table du serveur
   * (AccessRules.cs, écriture sous /api/diagrams → contributeur). Rendu, couleurs, calque et fond sombre sont des
   * préférences d'affichage ouvertes à tous ; l'export vers Archi est une lecture (note-role-architecte-colbert).
   */
  private returnPanel = viewChild(DrawingLayoutPanel);
  readonly returnedCount = signal<number | null>(null);
  readonly canReturnLayout = computed(() => this.session.can('administrateur') && !this.session.business()
    && !this.session.apercu() && !this.api.etat && !this.session.statique());
  canArrange = computed(() => this.session.can('contributeur') && !this.returnPanel()?.busy());
  private visual = computed(() => this.exact() ? this.mode() : 'metamodele');

  /** Arborescence affichée : la racine « Views » d'Archi est masquée, ses dossiers remontent d'un niveau. */
  roots = computed(() => {
    const t = this.tree();
    const folders: any[] = [];
    const unfiled: any[] = [...(t?.unfiled ?? [])];
    for (const f of t?.folders ?? []) {
      if (/^(views?|vues)$/i.test((f.label ?? '').trim())) {
        folders.push(...f.children);
        unfiled.push(...f.diagrams);
      } else folders.push(f);
    }
    return { folders, unfiled };
  });

  /** Toutes les vues à plat, avec leur chemin de dossiers, pour la recherche par nom. */
  private flat = computed(() => {
    const out: { id: string; name: string; path: string }[] = [];
    const walk = (f: any, path: string[]) => {
      const here = f.label ? [...path, this.clean(f.label)] : path;
      for (const d of f.diagrams) out.push({ id: d.id, name: d.name, path: here.join(' / ') });
      for (const c of f.children) walk(c, here);
    };
    for (const f of this.roots().folders) walk(f, []);
    for (const d of this.roots().unfiled) out.push({ id: d.id, name: d.name, path: '' });
    return out;
  });
  matches = computed(() => {
    const q = this.treeFilter().trim().toLowerCase();
    return this.flat().filter((d) => d.name.toLowerCase().includes(q)).slice(0, 80);
  });

  constructor() {
    this.api.get('/folders').then((t) => this.tree.set(t));
    effect(() => {
      const id = this.id();
      this.visual();
      untracked(() => {
        this.editing.set(false);
        this.composing.set(false);
        this.returnedCount.set(null);
        this.load();
      });
    });
    // Une vue ouverte prend la place : le menu passe en rail et l'arborescence se replie ; « Vues » la rouvre.
    effect(() => {
      const open = !!this.id();
      untracked(() => {
        this.nav.force(open);
        this.treeOpen.set(open ? false : readPref('vues.arbre', true));
      });
    });
    // Changer de vue vide la recherche et la sélection, sauf si l'objet sélectionné y figure aussi.
    effect(() => {
      const d = this.diagram();
      const current = untracked(this.selected);
      this.find.set('');
      this.flow.set(null);
      if (d && current && !d.nodes.some((n: DiagramNode) => n.elementId === current)) this.selected.set(null);
    });
    effect(() => {
      const id = this.selected();
      this.detail.set(null);
      this.score.set(null);
      if (!id) return;
      this.api.get(`/objects/${id}`).then((o) => {
        if (this.selected() !== id) return;
        this.detail.set(o);
        if (o.hasAssessment) this.api.get(`/portfolio/${id}`).then((s) => this.selected() === id && this.score.set(s));
      });
    });
  }

  ngOnDestroy(): void {
    this.nav.force(false);
  }

  /** Charge la vue demandée ; l'état « chargement » ne montre jamais une carte partielle. */
  private async load(): Promise<void> {
    const id = this.id();
    this.failed.set(false);
    if (!id) {
      this.loading.set(false);
      return this.diagram.set(null);
    }
    this.loading.set(true);
    try {
      const d = await this.api.get(`/diagrams/${id}?visuel=${this.visual()}`);
      if (this.id() === id) {
        this.diagram.set(d);
        if (history.state?.composer === id && this.canCompose() && d.source === 'saisie') {
          // Une seule fois : recharger la page rouvre la vue en lecture.
          history.replaceState({ ...history.state, composer: null }, '');
          this.startComposing();
        }
      }
    } catch {
      if (this.id() === id) {
        this.diagram.set(null);
        this.failed.set(true);
      }
    } finally {
      if (this.id() === id) this.loading.set(false);
    }
  }

  refreshLayout(updated: number): void {
    this.returnedCount.set(updated);
    this.reload();
  }

  reload(): void {
    this.load();
  }

  /** Libellé affiché sans le préfixe numérique (« 01 - ») qui ne sert qu'au tri dans Archi. */
  clean(label: string | null | undefined): string {
    return (label ?? '').replace(/^\s*\d+(\.\d+)*\s*[-–—._)]\s*/, '');
  }

  startEditing(): void {
    this.selected.set(null);
    this.flow.set(null);
    this.moveError.set('');
    this.editing.set(true);
  }

  stopEditing(): void {
    this.plan()?.discard();
    this.editing.set(false);
  }

  async saveLayout(): Promise<void> {
    const d = this.diagram();
    const view = this.plan();
    if (!d || !view) return;
    this.saving.set(true);
    try {
      await this.api.put(`/diagrams/${d.id}/layout`, { boxes: view.layoutToSave() });
      this.editing.set(false);
      this.diagram.set(await this.api.get(`/diagrams/${d.id}?visuel=${this.visual()}`));
    } catch (e: any) { this.moveError.set(e.message); }
    finally {
      this.saving.set(false);
    }
  }

  async resetLayout(): Promise<void> {
    const d = this.diagram();
    if (!d || !confirm('Revenir à la disposition d\'origine ? Les déplacements enregistrés pour cette vue seront perdus.')) return;
    this.saving.set(true);
    try {
      await this.api.delete(`/diagrams/${d.id}/layout`);
      this.editing.set(false);
      this.diagram.set(await this.api.get(`/diagrams/${d.id}?visuel=${this.visual()}`));
    } finally {
      this.saving.set(false);
    }
  }

  onSelect(node: DiagramNode | null): void {
    if (this.composing()) { if (node) this.picked.set({ id: node.id, n: ++this.picks }); return; }
    this.flow.set(null);
    this.selected.set(node?.elementId ?? null);
  }

  /** Clic sur la pastille d'un flux : son panneau remplace la fiche d'objet. */
  onFlow(f: FlowPick): void {
    this.selected.set(null);
    this.flow.set(f);
  }

  /** Depuis la fiche : sélectionne l'objet lié s'il est sur le plan, sinon ouvre sa fiche complète. */
  focusOn(id: string | undefined, event: Event): void {
    event.preventDefault();
    if (!id) return;
    if (this.diagram()?.nodes.some((n: DiagramNode) => n.elementId === id)) this.selected.set(id);
    else this.go(['/objets', id]);
  }

  setTree(open: boolean): void {
    this.treeOpen.set(open);
    writePref('vues.arbre', open);
  }

  setDark(dark: boolean): void {
    this.dark.set(dark);
    writePref('vues.sombre', dark);
  }

  /** Un clic hors du menu Affichage le referme. */
  closeMenu(event: Event): void {
    const menu = this.display()?.nativeElement;
    if (menu?.open && !menu.contains(event.target as Node)) menu.open = false;
  }

  setRendering(value: string): void {
    this.byType.set(value === 'types');
    const exact = value === 'exact';
    this.exact.set(exact);
    writePref('vues.exact', exact);
  }

  setLayer(key: string): void {
    this.layer.set(key);
    writeText('vues.calque', key);
  }

  setColorize(on: boolean): void {
    this.colorize.set(on);
    writePref('vues.colorer', on);
  }

  toggleFullscreen(): void {
    if (document.fullscreenElement) document.exitFullscreen();
    else this.workspace().nativeElement.requestFullscreen().catch(() => undefined); // refusé par le navigateur : on reste en fenêtre
  }

  syncFullscreen(): void {
    this.fullscreen.set(document.fullscreenElement !== null);
  }

  /** Nombre de vues dans le dossier, sous-dossiers compris. */
  count(f: any): number {
    return f.diagrams.length + f.children.reduce((sum: number, c: any) => sum + this.count(c), 0);
  }

  isOpen(f: any): boolean {
    const id = this.id();
    const contains = (x: any): boolean => x.diagrams.some((d: any) => d.id === id) || x.children.some(contains);
    return this.count(f) <= 12 || contains(f);
  }

  go(commands: unknown[]): void {
    this.router.navigate(commands);
  }
}
