import { OriginsPanel } from '../features/origins/origins-panel';
import { GroupPanel } from '../features/groups/group-panel';
import { GlyphPicker } from '../glyph-picker';
import { glyphPath } from '../glyphs';
import { ProjectHeader } from './project-header';
import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { ScopeNote } from '../scope-note';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Mark } from '../projection';
import { Api, SOURCE_LABELS } from '../api';
import { Session } from '../session';
import { Documents } from '../documents';
import { Access } from '../access';
import { Deadline } from '../deadline';
import { shownValue } from '../access-model';
import { DOCUMENTS } from '../documents-model';
import { ObjectForm } from './object-form';
import { ObjectRelations } from './object-relations';
import { ObjectValidation } from '../object-validation';
import { HistoryRefresh, ObjectHistory } from '../object-history';
import { cardProperties } from '../object-card';
import { decisionTone } from '../decision-tone';
import { decisionHint, scoreAction } from '../notation';
import { NotFoundPage } from './not-found';
import { DataMaster } from '../data-master';
import { DrawioLinkSearch } from '../drawio-link-search';

/**
 * Fiche d'un objet (maquette carte objet §6, addendum du 27/11) : titre, type et provenance, actions, propriétés de premier
 * plan et décision, puis sections repliées ; relations et historique. Le bloc d'analyse d'impact est retiré : la page
 * d'analyse répond mieux (règles de la 0.15.14). Le visuel propre à l'élément passe dans les réglages avancés.
 */
@Component({
  imports: [OriginsPanel, GroupPanel, GlyphPicker, ProjectHeader, RouterLink, ObjectValidation, ObjectHistory, ObjectForm, ObjectRelations, Mark, ScopeNote, NotFoundPage, DataMaster, DrawioLinkSearch, Documents, Access, Deadline],
  template: `
    @if (missing()) {
      <!-- Lien vers un objet hors de l'accès : le serveur répond comme pour un objet inexistant, sans trahir son existence
           (décision 012). L'écran ne peut donc pas trancher entre les deux, et le dit. -->
      <app-not-found />
    }
    @if (d(); as d) {
      @if (isProject(d.brief.typeKey) && session.shows('projets') && !session.statique() && !d.object.archived) {
        <app-project-header [id]="d.brief.id" [name]="d.brief.name" active="fiche"><app-mark [id]="d.brief.id" /></app-project-header>
      } @else {
        <h1><svg width="22" height="22" viewBox="0 0 16 16" style="vertical-align:middle" aria-hidden="true"><path [attr.d]="glyphPath(d.effectiveVisual.icon)" stroke="currentColor" fill="none" stroke-width="1.25"/></svg>{{ d.brief.name || '(sans nom)' }}<app-mark [id]="d.brief.id" /></h1>
      }
      <!-- Fiche (maquette carte objet §6, addendum du 27/11) : titre, type et provenance, puis les actions. -->
      <p class="lead" style="max-width: none">
        <span class="chip info" [title]="d.concept ? 'Concept ArchiMate : ' + d.concept : ''">{{ d.brief.typeLabel }}</span>
        @if (d.brief.source === 'archi') {
          <span class="chip" title="Nom, description, propriétés et relations venus d'Archi : à modifier dans Archi">Maîtrisée dans Archi</span>
        } @else { <span class="chip">Source : {{ sources[d.brief.source] ?? d.brief.source }}</span> }
        <span class="chip">{{ d.brief.status }}</span>
        @if (d.object.archived) { <span class="chip bad">Archivé</span> }
        @if (updated(d.object); as u) { <span class="muted small" style="margin-left: 4px">{{ u }}</span> }
        @if (canEdit() && !session.statique()) {
          <span class="muted small" style="margin-left: 4px">· {{ reviewed(d.object) }}</span>
          <button type="button" class="link small" style="margin-left: 4px" (click)="markReviewed(d.brief.id)">Marquer revu</button>
        }
      </p>
      <div class="actions">
        @if (canSeeOrigins()) {
          <button type="button" class="ghost" [attr.aria-expanded]="originsOpen()" aria-controls="origines"
            (click)="originsOpen.set(!originsOpen())">Origine des valeurs</button>
        }
        @if (groupsAvailable()) {
          @if (retourGroupe()) { <a class="btn ghost" [routerLink]="['/objets', retourGroupe()]" [queryParams]="{ groupe: 1 }">← Retour au groupe</a> }
          @if (!d.object.archived && groupe() !== '1') {
            <a class="btn ghost" [routerLink]="['/objets', d.brief.id]" [queryParams]="{ groupe: 1 }">Groupe dynamique</a>
          }
        }
        @if (canEdit() && !editing() && !confirmArchive()) { <button type="button" (click)="editing.set(true)">Modifier</button> }
        <!-- Actions selon le type (inventaire des liens de Camille, F4) : le serveur dit lesquelles ont un sens. -->
        @if (d.lineageLabel) { <a class="btn ghost" [routerLink]="['/parcours', d.brief.id]">{{ d.lineageLabel === 'Voir le parcours' ? 'Voir la circulation' : d.lineageLabel }}</a> }
        @if (d.impactUseful) { <a class="btn ghost" routerLink="/impact" [queryParams]="{ objet: d.brief.id }">Analyser l'impact</a> }
        @if (isProcess(d.brief.typeKey)) { <a class="btn ghost" [routerLink]="['/processus', d.brief.id]">Étapes du processus</a> }
        @if (d.chain) { <a class="btn ghost" routerLink="/chaines" [queryParams]="{ chaine: d.chain }">Chaîne de valeur</a> }
        @if (d.onChains) { <a class="btn ghost" routerLink="/chaines" [queryParams]="{ objet: d.brief.id }">Chaînes et processus</a> }
        @if (score(d); as label) { <a class="btn ghost" [routerLink]="['/portefeuille', d.brief.id]">{{ label }}</a> }
        @if (canEdit() && !editing() && !confirmArchive() && d.object.source !== 'archi') {
          <button type="button" class="ghost right" (click)="confirmArchive.set(true)">Archiver</button>
        }
      </div>
      @if (canSeeOrigins() && originsOpen()) {
        <app-origins-panel [id]="d.brief.id" (changed)="changed()" (close)="originsOpen.set(false)" />
      }
      @if (groupsAvailable() && groupe() === '1' && !d.object.archived && meta()) {
        <app-group-panel [id]="d.brief.id" [meta]="meta()" />
      }
      <app-object-validation [objectId]="d.brief.id" (changed)="load()" />
      @if (notice()) { <div class="note" role="status">{{ notice() }}
        @if (undoAlias()) { <button type="button" class="ghost" (click)="undo()">Défaire</button> }</div> }
      @if (confirmArchive()) {
        <div class="note" role="alert">
          Archiver cet objet ? Il ne sera plus proposé dans les listes ni dans les analyses, mais ses données restent conservées.
          <div class="confirm"><button type="button" (click)="archive()">Archiver l'objet</button> <button type="button" class="ghost" (click)="confirmArchive.set(false)">Annuler</button></div>
        </div>
      }
      <div class="card">
        @if (editing() && meta(); as m) {
          @if (d.object.source === 'archi') {
            <p class="note">Cet objet est maîtrisé dans Archi : son nom, sa description et les propriétés issues d'Archi s'y modifient, sinon le prochain import les écraserait. Son type, son responsable et les propriétés propres à l'outil restent modifiables ici.</p>
          }
          <app-object-form [meta]="m" [object]="d.object" (saved)="saved()" (cancelled)="editing.set(false)" />
        } @else {
          @if (d.missingRequired.length) {
            <p class="note warn-note">
              Propriété(s) obligatoire(s) à renseigner :
              @for (p of d.missingRequired; track p.key) { <span class="chip warn">{{ p.label }}</span> }
            </p>
          }
          @if (d.object.documentation) { <p class="doc">{{ d.object.documentation }}</p> }
          <dl class="kv">
            @if (d.dataMaster) { <div appDataMaster [dataId]="d.brief.id" [dataName]="d.brief.name" [card]="d.dataMaster" [canEdit]="canEdit()" [appType]="appType()" (changed)="changed()"></div> }
            @if (d.object.owner) { <dt>Responsable applicatif</dt><dd>{{ d.object.owner }}</dd> }
            @for (p of props().front; track p.key) {
              <dt>{{ p.label }}</dt><dd>{{ shown(p.value) }}</dd>
            }
            @if (d.decision) { <dt>Décision</dt><dd><span [class]="tone(d.decision)">{{ d.decision }}</span></dd> }
            @else if (hint(d); as h) {
              <dt>Décision</dt><dd><i class="muted">{{ h }}</i>@if (canEdit()) { · <a [routerLink]="['/portefeuille', d.brief.id]">{{ d.hasAssessment ? 'Compléter' : 'Noter' }}</a> }</dd>
            }
            @if (d.aliases?.length) {
              <dt>Autres noms</dt>
              <dd class="aliases">
                @for (a of d.aliases; track a.name) {
                  <span class="alias">{{ a.name }}@if (a.origin) { <span class="muted small"> · {{ a.origin }}</span> }
                    @if (canEdit()) { <button type="button" class="alias-x" (click)="removeAlias(a.name)" [attr.aria-label]="'Retirer l’autre nom « ' + a.name + ' »'" title="Retirer cet autre nom"><svg viewBox="0 0 16 16" width="12" height="12" aria-hidden="true"><path d="M4 4l8 8M12 4l-8 8" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/></svg></button> }
                  </span>
                }
              </dd>
            }
          </dl>
          <app-deadline [objectId]="d.brief.id" />
          <app-access [objectId]="d.brief.id" [canEdit]="canEdit()" />
          <app-documents [objectId]="d.brief.id" [value]="documents()" [canEdit]="canEdit()" (changed)="changed()" />
          <details>
            <summary>Autres propriétés ({{ props().rest.length + 1 + d.folders.length }})</summary>
            <dl class="kv">
              @for (p of props().rest; track p.key) {
                <dt>{{ p.label }}</dt><dd>{{ shown(p.value) }}</dd>
              }
              @for (f of d.folders; track f) { <dt>Dossier</dt><dd>{{ f }}</dd> }
              <dt>Identifiant</dt><dd class="small muted">{{ d.brief.id }}</dd>
            </dl>
          </details>
          @if (d.projects.length) {
            <details>
              <summary>Projets qui la touchent ({{ d.projects.length }})</summary>
              @for (p of d.projects; track p.projectId) {
                <div><a [routerLink]="['/projets', p.projectId]">{{ p.projectName }}</a> <span class="chip">{{ p.nature }}</span></div>
              }
            </details>
          }
          @if (d.diagrams.length) {
            <details>
              <summary>{{ d.diagrams.length > 1 ? 'Présente dans ' + d.diagrams.length + ' vues' : 'Présente dans 1 vue' }}</summary>
              <div class="views">
                @for (v of d.diagrams; track v.id) { <div><a [routerLink]="['/vues', v.id]">{{ v.name }}</a></div> }
              </div>
            </details>
          }
        }
      </div>
      @if (d.masterOf && (d.masterOf.length || canEdit())) {
        <!-- EV-23 D2 (maquette de Camille §3) : les données dont l'application fait foi ; repliée au-delà de 6. -->
        <details class="card" [open]="d.masterOf.length <= 6">
          <summary>Données dont elle est maître ({{ d.masterOf.length }})</summary>
          @for (x of d.masterOf; track x.id; let last = $last) { <a [routerLink]="['/objets', x.id]">{{ x.name }}</a>@if (!last) { · } }
          @if (!d.masterOf.length) { <i class="muted">aucune déclarée</i> }
          @if (canEdit()) {
            @if (masterSearch()) {
              <app-drawio-link-search [label]="d.brief.name" [typeKey]="dataType()" typeLabel="donnée" (picked)="masterFor($event.object)" (cancelled)="masterSearch.set(false)" />
            } @else { · <button type="button" class="link" (click)="masterSearch.set(true)">Désigner une donnée…</button> }
            @if (masterAsk(); as q) {
              <div class="note" role="group" aria-label="Remplacer ou ajouter">{{ q.text }}
                <div class="ma-actions"><button type="button" (click)="masterFor(q.data, 'remplacer')">Remplacer (l'ancien devient une copie, en relais)</button>
                  <button type="button" (click)="masterFor(q.data, 'ajouter')">Ajouter un maître de plus</button>
                  <button type="button" class="ghost" (click)="masterAsk.set(null)">Annuler</button></div>
              </div>
            }
          }
        </details>
      }
      @if ($any(d).scopeTrimmed) { <app-scope-note text="Des relations vers l'infrastructure ne sont pas affichées." /> }
      @if (meta(); as m) {
        <app-object-relations id="relations" [objectId]="d.brief.id" [objectName]="d.brief.name" [objectTypeKey]="d.brief.typeKey" [archived]="d.object.archived"
          [outgoing]="d.outgoing" [incoming]="d.incoming" [meta]="m" (changed)="changed()" />
      }
      <app-object-history [objectId]="d.brief.id" />
      <!-- O3 : le visuel propre à l'élément quitte la fiche, réservé au valideur et à l'administrateur. -->
      @if (session.can('valideur')) {
        <details class="card advanced">
          <summary>Réglages avancés</summary>
          <h2>Visuel de cet élément</h2>
          <p class="muted small">Par défaut, l'élément prend le visuel de son type. Un réglage ici ne vaut que pour lui, dans toutes les vues affichées avec les couleurs du métamodèle.</p>
          <dl class="kv" style="grid-template-columns: 110px 1fr">
            <dt>Pictogramme</dt><dd><app-glyph-picker [icon]="d.object.visualOverride?.icon" (pick)="setVisual({ icon: $event })" /></dd>
            <dt>Couleur de fond</dt>
            <dd><input type="color" [value]="d.effectiveVisual.fill" (change)="setVisual({ fill: $any($event.target).value })" />
              @if (d.object.visualOverride?.fill) { <span class="chip warn">propre à l'élément</span> } @else { <span class="chip">du type</span> }</dd>
            <dt>Forme</dt>
            <dd>
              <select (change)="setVisual({ shape: $any($event.target).value })">
                @for (s of shapes; track s) { <option [selected]="d.effectiveVisual.shape === s">{{ s }}</option> }
              </select>
            </dd>
          </dl>
          @if (d.object.visualOverride) { <button class="ghost" style="margin-top: 10px" (click)="resetVisual()">Revenir au visuel du type</button> }
        </details>
      }
    }
  `,
  styles: `
    .link { background: none; border: 0; padding: 0; margin-left: 6px; color: var(--accent); font: inherit; text-decoration: underline; cursor: pointer; }
    .ma-actions { display: flex; gap: 8px; margin-top: 8px; flex-wrap: wrap; }
    .aliases { display: flex; flex-wrap: wrap; gap: 4px 14px; }
    .alias { white-space: nowrap; }
    .alias-x { background: none; border: 0; padding: 0 4px; color: var(--muted); line-height: 1; cursor: pointer; vertical-align: middle; }
    .alias-x:hover { color: var(--bad); background: none; }
    .actions { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; margin: -4px 0 14px; }
    .actions .right { margin-left: auto; }
    .doc { white-space: pre-wrap; margin-top: 0; }
    details { margin-top: 10px; }
    summary { cursor: pointer; color: var(--accent); font-weight: 500; }
    .views { max-height: 180px; overflow: auto; margin-top: 6px; }
    .advanced summary { font-size: 14px; }
    .confirm { display: flex; gap: 8px; margin-top: 8px; }
    button.link.small { background: none; border: 0; padding: 0; color: var(--accent); text-decoration: underline; cursor: pointer; font-size: 12px; }
    .warn-note { background: var(--warn-soft); display: flex; gap: 6px; align-items: center; flex-wrap: wrap; }
  `,
})
export class ObjectPage {
  readonly glyphPath = glyphPath;
  /** « Mis à jour le … par … » (exigence EF-05) ; rien tant que l'objet ne porte pas de date. */
  updated(o: { updatedAt?: string; updatedBy?: string | null }): string {
    const at = o.updatedAt ? new Date(o.updatedAt) : null;
    if (!at || at.getFullYear() < 2000) return '';
    return `Mis à jour le ${at.toLocaleDateString('fr-FR')}` + (o.updatedBy ? ` par ${o.updatedBy}` : '');
  }

  shown(v: string | null | undefined): string { return shownValue(v); }

  /** « Revu le » (032 §2 point 3) : une date à part, que l'import ne touche pas. */
  reviewed(o: { reviewedAt?: string | null }): string {
    return o.reviewedAt ? `revu le ${new Date(o.reviewedAt).toLocaleDateString('fr-FR')}` : 'jamais revu';
  }

  async markReviewed(id: string): Promise<void> {
    try { await this.api.post('/objects/revu', { ids: [id] }); this.changed(); } catch { /* le bandeau d'erreur de la fiche suffit */ }
  }

  private api = inject(Api);
  private router = inject(Router);
  private route = inject(ActivatedRoute);
  session = inject(Session);
  /** Objet introuvable pour un accès sans l'infrastructure : on l'explique au lieu de renvoyer à la liste. */
  missing = signal(false);
  private changes = inject(HistoryRefresh);
  id = input.required<string>();
  readonly originsOpen = signal(false);
  readonly canSeeOrigins = computed(() => this.session.can('administrateur') && !this.session.statique() &&
    !this.session.apercu() && !this.api.etat && !this.session.business() && !this.d()?.object.archived &&
    !this.editing() && !this.confirmArchive());
  groupe = input<string>();
  retourGroupe = input<string>();
  readonly groupsAvailable = computed(() => !this.session.business() && !this.session.statique() && !this.api.etat && !this.session.apercu());
  d = signal<any>(null);
  meta = signal<any>(null);
  /** Un processus a son écran d'étapes (EV-06, revue de Camille §4.5). */
  isProject(typeKey: string): boolean {
    return !!this.meta()?.objectTypes.some((t: {key:string; roles:string[]}) => t.key === typeKey && t.roles.includes('projet'));
  }
  isProcess(typeKey: string): boolean {
    return !!(this.meta()?.objectTypes as any[] | undefined)?.find((t) => t.key === typeKey)?.roles.includes('processus');
  }
  editing = signal(false);
  confirmArchive = signal(false);
  notice = signal('');
  // Droit serveur : AccessRules.cs, écriture sous /api/objects → contributeur.
  canEdit = computed(() => this.session.can('contributeur') && !this.d()?.object.archived);
  hint(d: { scorable?: boolean; hasAssessment: boolean }): string | null { return decisionHint(!!d.scorable, d.hasAssessment); }
  // La notation vit dans le Portefeuille : hors d'une vue qui le montre, le bouton mènerait à une page absente.
  score(d: { scorable?: boolean; hasAssessment: boolean }): string | null {
    return this.session.shows('portefeuille') ? scoreAction(!!d.scorable, d.hasAssessment, this.canEdit()) : null;
  }
  // EV-05 R4 : les autres noms (ae.alias) ont leur ligne, avec leur provenance ; pas en propriété brute.
  /** EV-23 : premier type au rôle donné, pour filtrer la recherche (« tous les types » reste possible). */
  private typeWith(role: string): string | null {
    return (this.meta()?.objectTypes as any[] | undefined)?.find((t) => !t.archived && t.roles.includes(role))?.key ?? null;
  }
  appType = computed(() => this.typeWith('application'));
  dataType = computed(() => this.typeWith('donnee'));
  masterSearch = signal(false);
  masterAsk = signal<{ text: string; data: { id: string; name: string } } | null>(null);

  /** EV-23 D1, depuis la fiche de l'application : la même route ; s'il y a déjà un maître, la question du serveur, sans défaut. */
  async masterFor(data: { id: string; name: string }, mode?: 'remplacer' | 'ajouter'): Promise<void> {
    this.masterSearch.set(false);
    this.masterAsk.set(null);
    try {
      const r = await this.api.put(`/objects/${data.id}/maitre`, { applicationId: this.id(), mode });
      this.notice.set(`${data.name} : ${r.message}`);
      this.changed();
    } catch (e) {
      const text = e instanceof Error ? e.message : 'La désignation a échoué.';
      if (!mode && text.includes('remplacer ou ajouter')) this.masterAsk.set({ text: `${data.name} : ${text}`, data });
      else this.say(text);
    }
  }
  // EV-23 : « Source maîtresse » en texte a sa ligne « Maître » ; pas en propriété brute.
  /** La valeur brute de « Documents » : la section la lit, elle ne va pas dans les propriétés (forme de Camille). */
  documents = computed<string | null>(() => (this.d()?.properties ?? []).find((p: any) => p.key === DOCUMENTS)?.value ?? null);
  props = computed(() => cardProperties((this.d()?.properties ?? []).filter((p: any) => p.key !== 'ae.alias' && p.key !== DOCUMENTS && !(this.d()?.dataMaster && p.key === 'data.master')), this.session.can('administrateur'), this.d()?.object.owner ? 1 : 0));
  sources = SOURCE_LABELS;
  shapes = ['rectangle', 'arrondi', 'ellipse'];

  constructor() {
    this.api.get('/metamodel').then((m) => this.meta.set(m));
    effect(() => {
      this.id();
      this.d.set(null);
      this.originsOpen.set(false);
      // « Corriger → » depuis Mes saisies ouvre la fiche en modification (`?modifier=1`).
      this.editing.set(this.route.snapshot.queryParamMap.get('modifier') === '1');
      this.confirmArchive.set(false);
      this.load();
    });
  }

  saved(): void {
    this.editing.set(false);
    this.say('Modifications enregistrées.');
    this.changed();
  }

  /** Après une écriture faite depuis la fiche : elle se relit, et prévient le bandeau de validation et l'historique. */
  changed(): void {
    this.changes.bump();
    this.load();
  }

  async archive(): Promise<void> {
    try {
      await this.api.delete(`/objects/${this.id()}`);
      this.router.navigate(['/referentiel']);
    } catch (e) {
      this.confirmArchive.set(false);
      this.say(e instanceof Error ? e.message : 'L\'archivage a échoué.');
    }
  }

  private say(message: string): void {
    this.notice.set(message);
    this.undoAlias.set(false);
    setTimeout(() => this.notice.set(''), 5000);
  }

  /** R4 : « Annuler » après le retrait d'un autre nom (même annulation que les saisies, POST /plan/annulation). */
  undoAlias = signal(false);

  async removeAlias(name: string): Promise<void> {
    try {
      const r = await this.api.post(`/objects/${this.id()}/autres-noms/retrait`, { name });
      this.notice.set(r.message);
      this.undoAlias.set(true);
      this.changed();
    } catch (e) {
      this.say(e instanceof Error ? e.message : 'Le retrait a échoué.');
    }
  }

  async undo(): Promise<void> {
    try {
      await this.api.post('/plan/annulation', {});
      this.say('Retrait annulé : l\'autre nom est rendu.');
      this.changed();
    } catch (e) {
      this.say(e instanceof Error ? e.message : 'L\'annulation a échoué.');
    }
  }

  private generation = 0;
  load(): void {
    const current = ++this.generation;
    this.missing.set(false);
    this.api.get(`/objects/${this.id()}`).then((d) => {
      if (current !== this.generation) return;
      this.d.set(d);
      // X2 (Camille) : « renseignez d'abord ce qui entre… » ouvre la fiche sur ses relations (#relations).
      if (this.route.snapshot.fragment === 'relations') setTimeout(() => document.getElementById('relations')?.scrollIntoView({ block: 'start' }));
    }).catch(() => {
      if (current !== this.generation) return;
      if (this.session.business()) this.missing.set(true);
      else this.router.navigate(['/referentiel']);
    });
  }

  tone = decisionTone;

  async setVisual(change: Record<string, string | null>): Promise<void> {
    const current = this.d().object.visualOverride ?? {};
    await this.api.put(`/objects/${this.id()}`, { visualOverride: { ...current, ...change } });
    this.changed();
  }

  async resetVisual(): Promise<void> {
    await this.api.put(`/objects/${this.id()}`, { clearVisualOverride: true });
    this.changed();
  }
}
