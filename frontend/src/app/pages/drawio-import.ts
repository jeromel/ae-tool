import { DrawingChanges } from '../features/qualification/drawing-changes';
import { needsReview, tokens, type Removed, type Withdrawal } from '../features/qualification/drawing-reconciliation';
import { BpmnPreview } from '../features/qualification/bpmn-preview';
import { DrawingSessions } from '../features/qualification/drawing-sessions';
import { reconcile } from '../features/qualification/drawing-resume';
import type { Rule } from '../features/qualification/rules';
import { Session } from '../session';
import { Qualification } from '../features/qualification/qualification';
import { Component, ElementRef, computed, effect, inject, signal, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, Brief } from '../api';
import { ENDS_DRAWN, type DrawioChoice, type DrawioVersion, aliasPhrase, aliasable, bucket, isNewOrChanged, keptPhrase, looksLikeName, mergeRelations, openPhrase, recomputed, incomplete as rowIncomplete, summary, undecided, versionGroups } from '../drawio-choices';
import { DrawioLinkSearch } from '../drawio-link-search';

interface Candidate { id: string; name: string; typeLabel: string | null; }
interface Item {
  bpmnKind?: string; condition?: string; gateway?: string;
  container?: string; shape?: string; properties?: Record<string,string>;
  key: string; page: string; kind: 'objet' | 'relation'; label: string;
  concept: string | null; conceptHow: string | null; typeKey: string | null; typeLabel: string | null;
  proposal: Action; targetId: string | null; reason: string; candidates: Candidate[];
  sourceKey: string | null; targetKey: string | null;
  /** R1 : objets au nom proche, proposés sans lien (le premier s'affiche, « Autre… » ouvre la recherche). */
  suggestions?: Candidate[];
  /** R4 : l'autre nom par lequel la forme a été reconnue. */
  alias?: string | null;
  /** R3 : nouveau, modifié ou inchangé depuis l'import précédent de la page ; libellé précédent si modifié. */
  change?: string | null;
  previous?: string | null;
  /** R3 : « désigne aussi un autre objet » cochée à l'import précédent. */
  alsoOther?: boolean;
}
interface Analysis { removed?: Removed[]; withdrawals?: Withdrawal[]; file: string; pages: { id: string; name: string; shapes: number; links: number }[]; items: Item[]; anomalies: any[]; versions?: DrawioVersion[]; }
type Action = 'lier' | 'créer' | 'dessin';
type Choice = DrawioChoice;
type Filter = 'changes' | 'tout' | 'decider' | 'lier' | 'créer' | 'dessin' | 'autres-noms';

/**
 * Import d'un dessin draw.io : l'analyse propose, l'utilisateur ajuste forme par forme, puis l'import applique.
 * Rien n'est écrit avant le bouton « Importer ».
 */
@Component({
  providers: [DrawingSessions],
  imports: [DrawingChanges, BpmnPreview, Qualification, RouterLink, DrawioLinkSearch],
  template: `
    <h1>Importer un dessin draw.io</h1>
    <p class="lead">Chaque page du dessin devient une vue. Les formes reconnues sont reliées aux objets du référentiel ; les autres restent du dessin.
      Rien n'est créé sans votre accord, et les objets créés partent en validation.</p>
    @if (error()) { <div class="error">{{ error() }}</div> }

    <div class="card">
      <h2>1. Choisir le fichier</h2>
      <p class="muted small">Fichier .drawio ou .xml, ou image .drawio.svg enregistrée comme « SVG modifiable ». Les formes de la bibliothèque ArchiMate de draw.io
        sont reconnues ; une forme peut aussi porter, dans ses données, l'identifiant d'un objet (<code>ae.id</code>) ou son type (<code>archimate.type</code>).</p>
      <label class="btn">Choisir le fichier<input type="file" accept=".drawio,.xml,.svg" hidden (change)="analyse($event)" /></label>
      @if (canSave()) {
        <button type="button" class="ghost" [disabled]="busy()" (click)="listSessions()">Mes sessions de dessin</button>
        @if (sessions.list(); as list) {
          @for (s of list; track s.id) {
            <button type="button" class="ghost" [disabled]="busy()" (click)="resume(s.id)">Reprendre {{s.name}} · v{{s.version}}</button>
          } @empty { <p>Aucune session enregistrée.</p> }
        }
        @if (analysis()) {
          <div class="tools">
            <label>Nom de la session <input maxlength="120" [value]="sessions.name()" (input)="sessions.name.set($any($event.target).value)" /></label>
            <button type="button" [disabled]="busy() || !dirty() || !sessions.name().trim() || pendingReview().length > 0"
              (click)="saveSession()">Enregistrer la session</button>
            <span role="status">{{dirty() ? 'Modifications non enregistrées' : 'Version enregistrée · ' + sessions.current()?.version}}</span>
          </div>
          <div class="small muted">Le dessin complet (10 Mo maximum), les règles ajoutées et les décisions sont enregistrés sur le serveur sans importer le dessin.</div>
        }
      }
      @if (busy()) { <span class="muted small" style="margin-left: 10px">Lecture en cours…</span> }
    </div>

    @if (analysis(); as a) {
      <div class="card">
        <h2>2. Vérifier les propositions <span class="muted small">· {{ a.file }}, {{ a.pages.length }} page(s)</span></h2>
        @if (pendingReview().length) {
          <p class="note">{{pendingReview().length}} décision(s) à revoir après réanalyse. Choisissez une action sur chaque ligne signalée avant de sauvegarder ou d’importer.</p>
        }
        <app-bpmn-preview [items]="a.items" />
        <app-qualification [(rules)]="rules" [drawing]="true" [rows]="objects()" [types]="objectTypes()" (accept)="prepare($event)" />
        @if (prepared()) { <p role="status">{{prepared()}}</p> }
        <!-- R3 (Camille §2) : avant le tableau, puisque la réponse change ce qu'il propose ; pas de fenêtre modale. -->
        @for (g of groups(); track g.file) {
          <fieldset class="di-version" [disabled]="busy()">
            <legend>Cette page est-elle une nouvelle version d'un dessin déjà importé ?</legend>
            @if (g.pages.length === 1) {
              @let v = g.pages[0];
              <p>La page « {{ v.pageName }} » porte le même identifiant que la vue « {{ v.viewName }} », importée depuis {{ v.previousFile }}@if (v.previousDate) { le {{ v.previousDate }}}.
                Le fichier en cours est {{ a.file }}.<br />{{ kept(v) }}</p>
            } @else {
              <p>{{ g.pages.length }} pages de ce fichier ressemblent à {{ g.file }}@if (g.pages[0].previousDate) {, importé le {{ g.pages[0].previousDate }}}. Le fichier en cours est {{ a.file }}.</p>
            }
            @if (g.pages.length === 1 || !byPage().has(g.file)) {
              <label class="di-radio"><input type="radio" [name]="'same-' + g.file" [checked]="g.pages[0].same" (change)="answer(g.pages, true)" />
                Oui, nouvelle version du même dessin : mettre à jour {{ g.pages.length === 1 ? 'cette vue' : 'ces vues' }} et reprendre mes choix précédents</label>
              <label class="di-radio"><input type="radio" [name]="'same-' + g.file" [checked]="!g.pages[0].same" (change)="answer(g.pages, false)" />
                Non, c'est un autre dessin : créer {{ g.pages.length === 1 ? 'une nouvelle vue' : 'de nouvelles vues' }}</label>
            } @else {
              @for (v of g.pages; track v.pageId) {
                <div class="di-page"><b>{{ v.pageName }}</b> · {{ kept(v) }}
                  <label class="di-radio"><input type="radio" [name]="'same-' + v.pageId" [checked]="v.same" (change)="answer([v], true)" /> Oui, nouvelle version</label>
                  <label class="di-radio"><input type="radio" [name]="'same-' + v.pageId" [checked]="!v.same" (change)="answer([v], false)" /> Non, autre dessin</label>
                </div>
              }
            }
            <div class="di-version-acts">
              @if (g.pages.length === 1) {
                <a class="btn ghost" [href]="'vues/' + g.pages[0].viewId" target="_blank" rel="noopener">Voir la vue existante<svg class="di-ico" viewBox="0 0 16 16" width="13" height="13" aria-hidden="true"><path d="M6 3H3v10h10v-3M9 3h4v4M13 3 7.5 8.5" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg><span class="di-sr">(nouvel onglet)</span></a>
              } @else if (!byPage().has(g.file)) {
                <button type="button" class="di-see" (click)="unfold(g.file)">répondre page par page</button>
              }
            </div>
          </fieldset>
        }
        <app-drawing-changes [data]="a" [(checked)]="checked" [busy]="busy() || refreshingLinks()" />
        <div class="tools" style="flex-wrap: wrap; gap: 8px">
          @for (f of filters; track f.key) {
            @if ((f.key !== 'créer' || count('créer') > 0) && (f.key !== 'changes' || reimport())) {
              <button type="button" class="btn" [class.ghost]="filter() !== f.key" (click)="filter.set(f.key)">{{ f.label }} ({{ count(f.key) }})</button>
            }
          }
          @if (filter() === 'autres-noms') { <button type="button" class="btn">Autres noms retenus ({{ aliasCount() }})</button> }
        </div>
        @if (a.anomalies.length) {
          <details style="margin: 10px 0"><summary>{{ a.anomalies.length }} point(s) à vérifier</summary>
            @for (x of a.anomalies; track $index) { <div class="small">{{ x.message }}</div> }
          </details>
        }
        <!-- §0.6 : le tableau prend la hauteur de la page (en-tête collant), rien n'est coupé ; la recherche s'ouvre en sous-ligne. -->
        <div class="di-table">
          <table>
            <tr><th>Page</th><th>Forme ou lien</th>@if (typed()) { <th>Reconnu comme</th> }<th style="width: 150px">Que faire</th><th style="width: 300px">Avec</th><th>Pourquoi</th></tr>
            @for (i of shown(); track i.key) {
              <tr [attr.data-key]="i.key" [class.di-flash]="flash().has(i.key)">
                <td class="small muted">{{ i.page }}</td>
                <td>@if (i.kind === 'relation') { <span class="muted small">lien · </span> }{{ display(i) }}
                  @if (i.change === 'nouveau' || i.change === 'modifié') { <span class="di-change">{{ i.change }}</span> }
                  @if (i.change === 'modifié' && i.previous) { <div class="muted small">était « {{ i.previous }} »</div> }</td>
                @if (typed()) { <td class="small">{{ i.concept ?? i.shape ?? '—' }}@if (i.container) { <div>Dans {{ i.container }}</div> }@if (i.conceptHow) { <div class="muted">{{ i.conceptHow }}</div> }</td> }
                <td>
                  <select class="di-act" [class.di-open]="pending(i)" (change)="setAction(i, $any($event.target).value)" [attr.aria-label]="'Que faire de ' + (i.label || display(i))">
                    @if (pending(i)) { <option value="" disabled selected>À décider</option> }
                    <option value="lier" [disabled]="i.kind === 'relation' && i.candidates.length === 0" [selected]="choice(i).action === 'lier'">Lier</option>
                    <option value="créer" [selected]="choice(i).action === 'créer'">Créer</option>
                    <option value="dessin" [selected]="choice(i).action === 'dessin' && !pending(i)">Garder comme dessin</option>
                  </select>
                </td>
                <td>
                  @switch (choice(i).action) {
                    @case ('lier') {
                      @if (choice(i).picked; as p) {
                        <button type="button" class="di-picked" (click)="openSearch(i)" [attr.aria-label]="'Changer l’objet relié à « ' + i.label + ' »'">
                          <b>{{ p.name }}</b> <span>{{ p.typeLabel }}</span></button>
                        <div class="di-mine">choisi par vous</div>
                      } @else if (i.kind === 'objet' && !i.candidates.length) {
                        <button type="button" class="ghost" (click)="openSearch(i)">Relier à un objet…</button>
                      } @else {
                        <select (change)="setTarget(i, $any($event.target).value)" aria-label="Objet ou relation à lier">
                          @if (!choice(i).targetId) { <option value="">Choisir…</option> }
                          @for (c of i.candidates; track c.id) { <option [value]="c.id" [selected]="c.id === choice(i).targetId">{{ c.name }}@if (c.typeLabel) { — {{ c.typeLabel }} }</option> }
                        </select>
                        @if (i.alias && choice(i).targetId === i.targetId) {
                          <span class="di-alias" role="img" [title]="'reconnu par un autre nom : ' + i.alias" [attr.aria-label]="'reconnu par un autre nom : ' + i.alias"><svg class="di-ico" viewBox="0 0 16 16" width="14" height="14" aria-hidden="true"><path d="M3.5 6.5a5 5 0 1 1 1.2 5.3" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/><path d="M2.5 3v4h4" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg></span> }
                        @if (i.kind === 'objet') { <button type="button" class="ghost di-other" (click)="openSearch(i)">Autre…</button> }
                      }
                      @if (choice(i).alsoOther) { <div class="di-half">désigne aussi un autre objet : non relié</div> }
                      @if (canKeepAlias(i)) {
                        <label class="di-keepname"><input type="checkbox" [checked]="!!choice(i).keepAlias" (change)="setKeepAlias(i, $any($event.target).checked)" />
                          Retenir « {{ i.label }} » comme autre nom de {{ targetName(i) }}</label>
                      }
                    }
                    @case ('créer') {
                      <select (change)="setType(i, $any($event.target).value)" aria-label="Type à créer">
                        @if (!choice(i).typeKey) { <option value="">Choisir un type…</option> }
                        @for (t of (i.kind === 'objet' ? objectTypes() : relationTypes()); track t.key) { <option [value]="t.key" [selected]="t.key === choice(i).typeKey">{{ t.label }}</option> }
                      </select>
                    }
                    @default {
                      @if (i.kind === 'objet' && i.suggestions?.length) {
                        <div class="di-sugg">proposé : <b>{{ i.suggestions![0].name }}</b> <span>{{ i.suggestions![0].typeLabel }}</span></div>
                        <div class="di-sugg-acts">
                          <button type="button" class="ghost" (click)="take(i)" [attr.aria-label]="'Prendre ' + i.suggestions![0].name + ' pour « ' + i.label + ' »'">Prendre</button>
                          <button type="button" class="ghost" (click)="openSearch(i)">Autre…</button>
                        </div>
                      } @else if (i.kind === 'objet' && i.label) {
                        <button type="button" class="ghost" (click)="openSearch(i)">Relier à un objet…</button>
                      } @else if (endsLinked(i)) { <span class="muted small">{{ ends(i) }} (à créer)</span>
                      } @else { <span class="muted small">{{ i.kind === 'relation' ? 'reste un trait du dessin' : '—' }}</span> }
                    }
                  }
                </td>
                <td class="small muted">{{ why(i) }}
                  @if (reviewReasons().get(i.key); as reason) {
                    @if (!choices()[i.key]) {
                      <div class="error">{{reason}}</div>
                      <button type="button" class="ghost" (click)="setAction(i, 'dessin')">Laisser en dessin</button>
                    }
                  }
                  @if (!choices()[i.key] && i.proposal !== 'dessin' && !incomplete(i)) {
                    <button class="ghost" type="button" (click)="setAction(i, i.proposal)">Valider cette proposition</button>
                  }
                </td>
              </tr>
              @if (open() === i.key) {
                <tr class="sub"><td [attr.colspan]="typed() ? 6 : 5">
                  <app-drawio-link-search [label]="i.label" [typeKey]="i.typeKey" [typeLabel]="i.typeLabel" [also]="choices()[i.key]?.alsoOther ?? null"
                    (picked)="pick(i, $event.object, $event.alsoOther)" (cancelled)="closeSearch(i)" />
                </td></tr>
              }
            } @empty { <tr><td [attr.colspan]="typed() ? 6 : 5" class="muted">{{ filter() === 'decider' ? 'Plus rien à décider.' : 'Rien dans cette catégorie.' }}</td></tr> }
          </table>
        </div>
      </div>

      <div class="card di-foot" role="region" aria-label="3. Importer">
        <p class="small di-bilan"><b>3. Importer</b> · {{ bilan().head }}
          @if (a.withdrawals?.length) { · <b>{{ withdraw().length }} lien(s) à archiver</b> }
          @if (bilan().aliases) { · {{ bilan().aliases }} · <button type="button" class="di-see" (click)="seeAliases()">voir</button> }
          @if (bilan().open) { · {{ bilan().open }} }</p>
        <p class="di-live" role="status" aria-live="polite">{{ announce() }}</p>
        @if (unreviewed().length) {
          <button type="button" class="ghost" (click)="review(true)">Valider les {{unreviewed().length}} propositions (toutes pages)</button>
          <button type="button" class="ghost" (click)="review(false)">Les garder en dessin</button>
        }
        <button type="button" class="btn" [disabled]="busy() || refreshingLinks() || !!unreviewed().length || !!pendingReview().length" (click)="apply()">Importer</button>
      </div>
    }

    @if (report(); as r) {
      <div class="card">
        <h2>Import terminé</h2>
        @for (c of entries(r.counts); track c[0]) {
          <div class="small">{{ c[0] }} : {{ c[1].added }} ajouté(s), {{ c[1].updated }} modifié(s), {{ c[1].unchanged }} inchangé(s)@if (c[1].archived) {, {{ c[1].archived }} archivé(s)}</div>
        }
        @for (n of r.notes; track $index) { <div class="small muted">{{ n }}</div> }
        @for (x of r.anomalies; track $index) { <div class="small" [class.error]="x.severity === 'erreur'">{{ x.message }}</div> }
        <p style="margin-top: 10px">
          @for (v of r.views ?? []; track v) { <a class="btn ghost" [routerLink]="['/vues', v]">Ouvrir la vue</a> }
          <a routerLink="/validations" style="margin-left: 8px">Objets en attente de validation</a>
        </p>
      </div>
    }
  `,
  styles: `
    .di-table th { top: 0; }
    .di-picked { background: transparent; color: var(--ink); border: 1px solid var(--line); text-align: left; font-weight: 400; white-space: normal; }
    .di-picked b { font-weight: 600; }
    .di-picked span { font-size: 12px; color: var(--muted); margin-left: 6px; }
    .di-mine { font-size: 12px; color: var(--muted); margin-top: 2px; }
    .di-other { margin-left: 6px; }
    select.di-open { color: var(--muted); }
    .di-sugg { color: var(--muted); }
    .di-sugg b { font-weight: 600; }
    .di-sugg span { font-size: 12px; margin-left: 4px; }
    .di-sugg-acts { display: flex; gap: 8px; margin-top: 4px; }
    .di-alias { margin-left: 6px; color: var(--muted); cursor: help; display: inline-flex; vertical-align: middle; }
    .di-keepname { display: flex; gap: 6px; align-items: center; margin-top: 4px; font-size: 12.5px; color: var(--muted); }
    .di-half { margin-top: 4px; font-size: 12.5px; color: var(--warn, #a15c00); font-weight: 600; }
    tr.sub td { background: var(--surface); }
    .di-foot { position: sticky; bottom: 0; z-index: 2; box-shadow: 0 -6px 16px #14262d1f; display: flex; align-items: center; gap: 16px;
      padding-top: 10px; padding-bottom: 10px; }
    .di-bilan { margin: 0; flex: 1; }
    .di-live, .di-sr { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    @keyframes di-flash { from { box-shadow: inset 4px 0 0 var(--accent); background: var(--accent-soft); } to { box-shadow: inset 4px 0 0 transparent; background: transparent; } }
    tr.di-flash > td { animation: di-flash 1.6s ease-out; }
    .di-version { border: 1px solid var(--line); border-radius: 8px; padding: 10px 14px 12px; margin: 10px 0 14px; background: var(--surface); }
    .di-version legend { font-weight: 600; padding: 0 6px; }
    .di-version p { margin: 4px 0 8px; }
    .di-radio { display: flex; gap: 8px; align-items: baseline; margin: 4px 0; }
    .di-page { margin: 6px 0; }
    .di-page .di-radio { display: inline-flex; margin-left: 14px; }
    .di-version-acts { margin-top: 8px; }
    .di-version-acts .di-ico { margin-left: 6px; vertical-align: -2px; }
    .di-change { margin-left: 6px; font-size: 12px; padding: 1px 6px; border-radius: 9px; background: var(--accent-soft); color: var(--accent); }
    .di-see { background: none; border: 0; padding: 0; color: var(--accent); font: inherit; text-decoration: underline; cursor: pointer; }
  `,
})
export class DrawioImportPage {
  private api = inject(Api);
  private session = inject(Session);
  readonly sessions = inject(DrawingSessions);
  readonly rules = signal<Rule[]>([]);
  readonly reviewReasons = signal(new Map<string,string>());
  readonly pendingReview = computed(() => [...this.reviewReasons().keys()].filter(k => !this.choices()[k]));
  readonly canSave = computed(() => this.session.can('contributeur') && !this.session.business() &&
    !this.session.apercu() && !this.session.statique() && !this.api.etat);
  private state() {
    return {fileName:this.fileName, content:this.content, rules:this.rules(), choices:this.choices(), sameDrawing:this.sameDrawing()};
  }
  readonly dirty = computed(() => !this.sessions.current() || this.sessions.saved() !== this.sessions.fingerprint(this.state()));

  private replaceAllowed() {
    return !this.analysis() || !this.dirty() || window.confirm('Quitter ce dessin et abandonner les changements non enregistrés ?');
  }
  private async operate(fn: () => Promise<void>) {
    if (this.busy() || !this.canSave()) return;
    this.busy.set(true);
    this.error.set('');
    try { await fn(); }
    catch (e) { this.error.set((e as Error).message); }
    finally { this.busy.set(false); }
  }
  listSessions() { return this.operate(() => this.sessions.refresh()); }
  saveSession() { return this.operate(() => this.sessions.save(this.state())); }
  resume(id: string) {
    if (!this.replaceAllowed()) return;
    return this.operate(async () => {
      const {data,info} = await this.sessions.load(id);
      const query = {name:data.fileName,content:data.content,sameDrawing:data.sameDrawing};
      const read = (decisions: Record<string,Choice>) =>
        this.api.post<Analysis>('/import/drawio/analyse/choix',{...query,decisions});
      const [base,replayed] = await Promise.all([read({}), read(data.choices), this.typesReady]);
      const {choices,review} = reconcile(base.items,replayed.items,data.choices,
        new Set(this.objectTypes().map(t => t.key)),new Set(this.relationTypes().map(t => t.key)));
      const fresh = review.size ? await read(choices) : replayed;
      clearTimeout(this.timer);
      this.refreshingLinks.set(false);
      ++this.replayed;
      this.fileName = data.fileName;
      this.content = data.content;
      this.rules.set(data.rules);
      this.choices.set(choices);
      this.sameDrawing.set(data.sameDrawing);
      const visible = new Set(fresh.items.map(i => i.key));
      this.reviewReasons.set(new Map([...review].filter(([key]) => visible.has(key))));
      this.checked.set(new Set());
      this.analysis.set(fresh);
      this.lastSig = JSON.stringify(this.shapeDecisions());
      this.open.set(null);
      this.byPage.set(new Set());
      this.recomputedKeys.set(new Set());
      this.flash.set(new Set());
      this.prepared.set('');
      this.announce.set('');
      this.filter.set(this.count('changes') && !this.pendingReview().length ? 'changes' : 'tout');
      this.report.set(null);
      this.sessions.name.set(info.name);
      this.sessions.current.set(info);
      this.sessions.saved.set(this.sessions.fingerprint(data));
      this.sessions.list.set(null);
    });
  }
  private readonly typesReady: Promise<void>;
  private host = inject(ElementRef);
  /** La ligne dont la recherche est ouverte en sous-ligne. */
  open = signal<string | null>(null);
  analysis = signal<Analysis | null>(null);
  readonly refreshingLinks = signal(false);
  readonly checked = signal(new Set<string>());
  readonly withdraw = computed(() => tokens(this.analysis()?.withdrawals, this.checked()));
  report = signal<any | null>(null);
  choices = signal<Record<string, Choice>>({});
  objects = computed(() => this.analysis()?.items.filter(i => i.kind === 'objet') ?? []);
  prepared = signal('');
  unreviewed = computed(() => this.analysis()?.items.filter(i =>
    !(i.key in this.choices()) && needsReview(i) && !this.incomplete(i)) ?? []);

  review(accept:boolean) {
    const next = {...this.choices()};
    for (const i of this.unreviewed()) {
      if (accept && this.reviewReasons().has(i.key)) continue;
      next[i.key] = accept ? this.choice(i) : {action:'dessin', targetId:null, typeKey:null};
    }
    this.choices.set(next);
  }

  prepare(event:{key:string;typeKey:string}) {
    const item = this.objects().find(i => i.key === event.key);
    if (!item || item.proposal === 'lier' || this.choice(item).action === 'lier') {
      this.prepared.set('Lien déjà choisi. Modifiez la décision dans le tableau pour le remplacer.');
      return;
    }
    this.choices.update(all => ({...all,[item.key]: {action:'créer',targetId:null,typeKey:event.typeKey}}));
    this.filter.set('créer');
    this.prepared.set('Création préparée pour « ' + item.label + ' ». Vérifiez le tableau avant import.');
  }

  filter = signal<Filter>('tout');
  busy = signal(false);
  error = signal('');
  objectTypes = signal<{ key: string; label: string }[]>([]);
  relationTypes = signal<{ key: string; label: string }[]>([]);
  private content = '';
  private fileName = '';

  readonly filters: { key: Filter; label: string }[] = [
    { key: 'changes', label: 'Nouveau ou modifié' }, { key: 'decider', label: 'À décider' }, { key: 'lier', label: 'Liées' }, { key: 'dessin', label: 'Dessin' },
    { key: 'créer', label: 'À créer' }, { key: 'tout', label: 'Tout' },
  ];

  shown = computed(() => {
    const a = this.analysis();
    if (!a) return [];
    const f = this.filter();
    // La ligne dont la recherche est ouverte reste affichée jusqu'au choix, même si le filtre l'écarterait.
    // Partition (revue de Camille, Z2) : une forme est à décider, ou liée, ou à créer, ou dessin, jamais deux à la fois.
    if (f === 'autres-noms') return a.items.filter((i) => this.aliasRows().has(i.key));
    if (f === 'changes') return a.items.filter((i) => i.key === this.open() || isNewOrChanged(i));
    return a.items.filter((i) => i.key === this.open() || f === 'tout' || bucket(i, this.choice(i), i.key in this.choices()) === f);
  });
  missing = computed(() => (this.analysis()?.items ?? []).filter((i) => this.incomplete(i)).length);

  constructor() {
    this.typesReady = this.api.get('/metamodel').then((m) => {
      const byLabel = (a: { label: string }, b: { label: string }) => a.label.localeCompare(b.label);
      this.objectTypes.set(m.objectTypes.filter((t:any) => !t.archived).map((t: any) => ({ key: t.key, label: t.label })).sort(byLabel));
      this.relationTypes.set(m.relationshipTypes.map((t: any) => ({ key: t.key, label: t.label })).sort(byLabel));
    });
    // R2 relations : quand une décision de forme change, l'analyse est rejouée avec les choix en cours ; les flèches
    // touchées se mettent à jour sur place (note-ecrans-ev05 §0.5). Cocher une case ne la rejoue pas.
    effect(() => {
      const sig = JSON.stringify(this.shapeDecisions());
      if (!this.analysis() || sig === this.lastSig) return;
      this.lastSig = sig;
      ++this.replayed;
      this.refreshingLinks.set(!!this.analysis()?.withdrawals?.length);
      clearTimeout(this.timer);
      this.timer = setTimeout(() => this.replay(), 250);
    });
  }

  /** R3 : réponses à « Même dessin ? », par page ; vide, le serveur applique la suggestion. */
  sameDrawing = signal<Record<string, boolean>>({});
  /** Groupes dépliés « page par page ». */
  byPage = signal(new Set<string>());
  groups = computed(() => versionGroups(this.analysis()?.versions ?? []));
  /** Le fichier reprend une vue déjà importée : le filtre « Nouveau ou modifié » a un sens. */
  reimport = computed(() => (this.analysis()?.items ?? []).some((i) => !!i.change));

  kept(v: DrawioVersion): string { return keptPhrase(v.kept, v.total); }

  unfold(file: string): void { this.byPage.update((s) => new Set([...s, file])); }

  /**
   * La réponse change ce que le tableau propose (les liens repris, ce qui est nouveau) : l'analyse est refaite en entier
   * avec les choix en cours, qui sont gardés.
   */
  async answer(pages: DrawioVersion[], same: boolean): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.checked.set(new Set());
    clearTimeout(this.timer);
    this.refreshingLinks.set(false);
    const sameDrawing = { ...this.sameDrawing(), ...Object.fromEntries(pages.map(p => [p.pageId, same])) };
    const mine = ++this.replayed;
    try {
      const fresh = await this.api.post<Analysis>('/import/drawio/analyse/choix',
        { name: this.fileName, content: this.content, decisions: this.shapeDecisions(), sameDrawing });
      if (mine !== this.replayed) return;
      this.sameDrawing.set(sameDrawing);
      this.analysis.set(fresh);
      this.filter.set(this.count('changes') ? 'changes' : 'tout');
      this.recomputedKeys.set(new Set());
      this.announce.set(same ? 'Nouvelle version : les choix de l\'import précédent sont repris.' : 'Autre dessin : une nouvelle vue sera créée, sans reprendre les choix de l\'autre fichier.');
    } catch (e) {
      this.error.set((e as Error).message);
    } finally { this.busy.set(false); }
  }

  /** Flèches recalculées depuis l'ouverture du fichier ; « Pourquoi » dit ce qu'elles sont devenues. */
  recomputedKeys = signal(new Set<string>());
  /** Liseré bref sur les flèches qui viennent de changer. */
  flash = signal(new Set<string>());
  announce = signal('');
  private lastSig = '';
  private timer: ReturnType<typeof setTimeout> | undefined;
  private replayed = 0;

  /** Les choix complets faits sur les formes : ce sont eux qui décident des extrémités des flèches. */
  shapeDecisions = computed(() => {
    const out: Record<string, { action: Action; targetId: string | null; typeKey: string | null }> = {};
    for (const i of this.analysis()?.items ?? []) {
      if (i.kind !== 'objet' || !(i.key in this.choices()) || this.incomplete(i)) continue;
      const c = this.choice(i);
      out[i.key] = { action: c.action, targetId: c.targetId, typeKey: c.typeKey };
    }
    return out;
  });

  private async replay(): Promise<void> {
    const mine = ++this.replayed;
    const decisions = this.shapeDecisions();
    try {
      const fresh = await this.api.post<Analysis>('/import/drawio/analyse/choix', { name: this.fileName, content: this.content, decisions, sameDrawing: this.sameDrawing() });
      const a = this.analysis();
      if (mine !== this.replayed || !a || JSON.stringify(decisions) !== JSON.stringify(this.shapeDecisions())) return; // un choix plus récent est en route
      const { items, changed } = mergeRelations(a.items, fresh.items);
      if (JSON.stringify(a.withdrawals) !== JSON.stringify(fresh.withdrawals)) this.checked.set(new Set());
      this.analysis.set({ ...a, items, withdrawals: fresh.withdrawals, removed: fresh.removed });
      if (!changed.length) return;
      this.recomputedKeys.update((s) => new Set([...s, ...changed]));
      this.flash.set(new Set(changed));
      this.announce.set(`${changed.length} flèche${changed.length > 1 ? 's' : ''} recalculée${changed.length > 1 ? 's' : ''} : `
        + items.filter((i) => changed.includes(i.key)).map((i) => `${i.label || 'sans libellé'}, ${recomputed(i)}`).join(' ; '));
      setTimeout(() => this.flash.set(new Set()), 1700);
    } catch {
      // Un retrait exige une proposition encore valable après le recalcul des extrémités.
      if (mine === this.replayed && this.analysis()?.withdrawals?.length) {
        this.checked.set(new Set());
        this.analysis.update(a => a && ({ ...a, withdrawals: [] }));
        this.error.set('Retraits non vérifiés. Les liens seront conservés. Réanalysez le fichier pour proposer des retraits.');
      }
    } finally {
      if (mine === this.replayed) this.refreshingLinks.set(false);
    }
  }

  /** Libellé affiché : un lien sans texte se reconnaît à ses deux extrémités. */
  /** R2 relations (Camille) : une flèche ordinaire aux deux extrémités reliées dit ce que « Créer » créerait. */
  endsLinked(i: Item): boolean {
    return i.kind === 'relation' && this.recomputedKeys().has(i.key) && i.proposal === 'dessin' && i.reason !== ENDS_DRAWN;
  }

  ends(i: Item): string {
    const items = this.analysis()?.items ?? [];
    const end = (k: string | null) => items.find((x) => x.key === k)?.label || 'forme sans nom';
    return `${end(i.sourceKey)} → ${end(i.targetKey)}`;
  }

  display(i: Item): string {
    if (i.label) return i.label;
    if (i.kind !== 'relation') return '(sans libellé)';
    const items = this.analysis()?.items ?? [];
    const end = (k: string | null) => items.find((x) => x.key === k)?.label || 'forme sans nom';
    return `${end(i.sourceKey)} → ${end(i.targetKey)}`;
  }

  choice(i: Item): Choice {
    // R3 : la case « désigne aussi » cochée à l'import précédent est relue (note sous la forme dans la vue).
    return this.choices()[i.key] ?? { action: i.proposal, targetId: i.targetId, typeKey: i.typeKey, alsoOther: !!i.alsoOther };
  }

  /** Ligne qui ne peut pas s'appliquer telle quelle : objet ambigu à départager, ou création sans type. */
  incomplete(i: Item): boolean {
    return rowIncomplete(i, this.choice(i), i.key in this.choices());
  }

  isUndecided(i: Item): boolean {
    return undecided(i, this.choice(i), i.key in this.choices());
  }

  count(f: Filter): number {
    const items = this.analysis()?.items ?? [];
    if (f === 'tout') return items.length;
    if (f === 'changes') return items.filter((i) => isNewOrChanged(i)).length;
    return items.filter((i) => bucket(i, this.choice(i), i.key in this.choices()) === f).length;
  }

  /** « Pourquoi » ne parle que s'il a quelque chose à dire (§0.3) : pas de jargon répété sur chaque forme laissée en dessin. */
  why(i: Item): string {
    // « choisi par vous » est déjà dans la colonne « Avec ».
    if (this.choice(i).picked) return '';
    // R2 relations : une flèche recalculée après un choix dit ce qu'elle est devenue (§0.5).
    if (i.kind === 'relation' && this.recomputedKeys().has(i.key)) return recomputed(i);
    if (i.kind === 'objet' && i.proposal === 'dessin' && !i.candidates.length && !i.suggestions?.length) return '';
    return i.reason;
  }

  bilan = computed(() => {
    const items = this.analysis()?.items ?? [];
    const decided = items.map((i) => ({ i, c: this.incomplete(i) ? { action: 'dessin' as Action, targetId: null, typeKey: null } : this.choice(i) }));
    const links = decided.filter((x) => x.c.action === 'lier');
    const byHand = links.filter((x) => x.i.key in this.choices() && x.c.targetId !== x.i.targetId).length;
    const half = links.filter((x) => x.c.alsoOther).length;
    const open = items.filter((i) => this.isUndecided(i)).length;
    const drawing = decided.filter((x) => x.c.action === 'dessin' && !this.isUndecided(x.i)).length;
    const n = this.aliasCount();
    return { head: summary(links.length, byHand, decided.filter((x) => x.c.action === 'créer').length, drawing, half),
      aliases: n > 0 ? aliasPhrase(n) : '', open: open > 0 ? openPhrase(open) : '' };
  });

  /** « Lier » n'est jamais grisé pour une forme : choisi sans objet, il ouvre la recherche (§0.2). */
  setAction(i: Item, action: Action): void {
    const c = this.choice(i);
    const targetId = action === 'lier' ? (c.targetId ?? (i.candidates.length === 1 ? i.candidates[0].id : null)) : null;
    const keep = action === 'lier' ? { picked: c.picked ?? null, alsoOther: c.alsoOther ?? false } : { picked: null, alsoOther: false };
    this.choices.update((all) => ({ ...all, [i.key]: { ...c, action, targetId, ...keep } }));
    if (action === 'lier' && !targetId && i.kind === 'objet') this.open.set(i.key);
    else if (this.open() === i.key) this.open.set(null);
  }

  openSearch(i: Item): void { this.open.set(i.key); }

  closeSearch(i: Item): void {
    const at = this.shown().findIndex((x) => x.key === i.key);
    this.open.set(null);
    // Échap ou un choix rend la main à la ligne (§1, clavier) ; si le filtre « À décider » l'a retirée, à celle qui prend sa place.
    setTimeout(() => {
      const root = this.host.nativeElement as HTMLElement;
      const own = root.querySelector(`tr[data-key="${CSS.escape(i.key)}"] .di-act`) as HTMLElement | null;
      const rows = Array.from(root.querySelectorAll('tr[data-key] .di-act')) as HTMLElement[];
      (own ?? rows[Math.min(Math.max(at, 0), rows.length - 1)])?.focus();
    });
  }

  pick(i: Item, o: Brief, alsoOther: boolean): void {
    const known = i.candidates.some((c) => c.id === o.id);
    this.choices.update((all) => ({ ...all, [i.key]: { action: 'lier', targetId: o.id, typeKey: this.choice(i).typeKey,
      picked: known ? null : { name: o.name, typeLabel: o.typeLabel }, alsoOther, keepAlias: looksLikeName(i.label) } }));
    this.closeSearch(i);
  }

  /** R1 : « Prendre » la proposition au nom proche ; c'est un choix, la ligne passe à « Lier ». */
  take(i: Item): void {
    const s = i.suggestions![0];
    this.choices.update((all) => ({ ...all, [i.key]: { action: 'lier', targetId: s.id, typeKey: this.choice(i).typeKey,
      picked: { name: s.name, typeLabel: s.typeLabel ?? '' }, alsoOther: false, keepAlias: looksLikeName(i.label) } }));
    setTimeout(() => ((this.host.nativeElement as HTMLElement).querySelector(`tr[data-key="${CSS.escape(i.key)}"] .di-act`) as HTMLElement | null)?.focus());
  }

  /** Nom de l'objet choisi pour la ligne (choisi par vous, ou candidat de l'analyse). */
  targetName(i: Item): string | null {
    const c = this.choice(i);
    if (!c.targetId) return null;
    return c.picked?.name ?? i.candidates.find((x) => x.id === c.targetId)?.name ?? i.suggestions?.find((x) => x.id === c.targetId)?.name ?? null;
  }

  /** R4 : la case se montre pour un lien fait par l'architecte, quand le libellé n'est pas déjà le nom de l'objet. */
  canKeepAlias(i: Item): boolean {
    const c = this.choice(i);
    return i.kind === 'objet' && c.action === 'lier' && !!c.targetId && !(i.proposal === 'lier' && c.targetId === i.targetId) && aliasable(i.label, this.targetName(i));
  }

  setKeepAlias(i: Item, on: boolean): void {
    this.choices.update((all) => ({ ...all, [i.key]: { ...this.choice(i), keepAlias: on } }));
  }

  /** Q2 (Camille, ratifié par le PO) : les lignes dont l'autre nom sera retenu ; « voir » les montre, on y décoche. */
  aliasCount = computed(() => (this.analysis()?.items ?? []).filter((i) => this.keepsAlias(i)).length);
  /** Lignes montrées par « voir », figées à l'ouverture : une ligne décochée reste sous les yeux. */
  aliasRows = signal(new Set<string>());

  keepsAlias(i: Item): boolean { return this.canKeepAlias(i) && !this.incomplete(i) && !!this.choice(i).keepAlias; }

  seeAliases(): void {
    this.aliasRows.set(new Set((this.analysis()?.items ?? []).filter((i) => this.keepsAlias(i)).map((i) => i.key)));
    this.filter.set('autres-noms');
    setTimeout(() => ((this.host.nativeElement as HTMLElement).querySelector('tr[data-key] .di-keepname input') as HTMLElement | null)?.focus());
  }

  /** Z1 : la liste dit « À décider » tant que rien n'est choisi pour une forme laissée en dessin. */
  pending(i: Item): boolean {
    return this.isUndecided(i) && this.choice(i).action === 'dessin';
  }


  typed = computed(() => (this.analysis()?.items ?? []).some((i) => !!i.concept || !!i.shape));

  setTarget(i: Item, id: string): void {
    this.choices.update((all) => ({ ...all, [i.key]: { ...this.choice(i), targetId: id || null } }));
  }

  setType(i: Item, key: string): void {
    this.choices.update((all) => ({ ...all, [i.key]: { ...this.choice(i), typeKey: key || null } }));
  }

  entries(counts: Record<string, any>): [string, any][] {
    return Object.entries(counts);
  }

  /** « Tout importer » : ses cas à décider s'ouvrent ici, sur le fichier de la source (029 §5). */
  tout = input<string>();
  reprise = input<string>();
  private readonly fromImportAll = effect(() => {
    const index = this.tout();
    if (index !== undefined && /^\d+$/.test(index)) void this.fromSource(index);
  });

  private async fromSource(index: string): Promise<void> {
    try {
      await this.analyseFile(await this.api.file('/import/tout/fichier/' + index + '?reprise=' + encodeURIComponent(this.reprise() ?? '')));
    } catch (e) {
      this.error.set((e as Error).message);
    }
  }

  async analyse(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file || this.busy() || !this.replaceAllowed()) { input.value = ''; return; }
    try {
      await this.analyseFile(file);
    } finally {
      input.value = '';
    }
  }

  private async analyseFile(file: File): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    this.report.set(null);
    clearTimeout(this.timer);
    this.refreshingLinks.set(false);
    ++this.replayed;
    this.checked.set(new Set());
    this.analysis.set(null);
    this.sessions.current.set(null);
    this.sessions.list.set(null);
    this.sessions.name.set(file.name.slice(0,120));
    this.rules.set([]);
    this.reviewReasons.set(new Map());
    this.choices.set({});
    this.prepared.set('');
    this.recomputedKeys.set(new Set());
    this.flash.set(new Set());
    this.announce.set('');
    try {
      this.fileName = file.name;
      this.content = await toBase64(file);
      const a = await this.api.upload<Analysis>('/import/drawio/analyse?name=' + encodeURIComponent(file.name), file);
      this.lastSig = JSON.stringify({});
      this.analysis.set(a);
      this.open.set(null);
      this.sameDrawing.set({});
      this.byPage.set(new Set());
      // R3 c : au réimport, l'écran s'ouvre sur ce qui a changé ; le reste a été décidé à l'import précédent.
      this.filter.set(this.count('changes') > 0 ? 'changes' : this.count('decider') > 0 ? 'decider' : 'tout');
    } catch (e) {
      this.error.set((e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }

  async apply(): Promise<void> {
    const a = this.analysis();
    if (!a || this.busy() || this.refreshingLinks() || this.unreviewed().length || this.pendingReview().length) return;
    this.busy.set(true);
    this.error.set('');
    // Une ligne incomplète reste du dessin : l'import ne devine jamais à la place de l'utilisateur.
    const decisions: Record<string, Choice> = {};
    for (const i of a.items) {
      const c = this.choice(i);
      decisions[i.key] = this.incomplete(i) ? { action: 'dessin', targetId: null, typeKey: null }
        : { action: c.action, targetId: c.targetId, typeKey: c.typeKey, alsoOther: c.action === 'lier' && !!c.alsoOther,
          keepAlias: this.canKeepAlias(i) && !!c.keepAlias };
    }
    try {
      const report = await this.api.post('/import/drawio', { withdraw: this.withdraw(), name: this.fileName, content: this.content, decisions, sameDrawing: this.sameDrawing() });
      const stale = report.anomalies?.find((a: {code:string}) => a.code === 'decision-obsolete' || a.code === 'retrait-obsolete');
      this.checked.set(new Set());
      if (stale) { this.error.set(stale.message); return; }
      this.report.set(report);
      this.analysis.set(null);
    } catch (e) {
      this.checked.set(new Set());
      this.error.set((e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}

function toBase64(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1] ?? '');
    reader.onerror = () => reject(new Error('Lecture du fichier impossible.'));
    reader.readAsDataURL(file);
  });
}
