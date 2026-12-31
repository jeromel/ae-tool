import { Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { Api, Brief } from '../../api';
import type { DiagramNode } from '../../diagram-view';
import { AllowedRelation, frames, labels, relationsTo } from './model';

/** Type MIME interne d'un objet glissé depuis la liste vers le dessin. */
export const DRAG_TYPE = 'application/x-ae-objet';

/** Exécute une écriture sur la vue, l'une après l'autre ; rend le message d'erreur, ou null. */
export type Runner = (op: () => Promise<any>) => Promise<string | null>;

/**
 * Composer une vue dessinée dans l'outil : déposer un objet connu ou nouveau, relier deux formes avec une relation que le
 * métamodèle permet, ranger une forme dans une autre. Tout se fait aussi au clavier, sans toucher au dessin.
 */
@Component({
  selector: 'app-compose-panel',
  template: `
    <h2>Composer la vue</h2>
    <div class="scroll">
      @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
      @if (notice()) { <div class="note" role="status">{{ notice() }}</div> }

      <section aria-labelledby="c-add">
        <h3 id="c-add">Ajouter un objet</h3>
        <input type="search" aria-label="Chercher un objet à ajouter" placeholder="Nom de l'objet" autocomplete="off" [value]="text()" (input)="search($any($event.target).value)" />
        <label class="check"><input type="checkbox" [checked]="withRelations()" (change)="withRelations.set($any($event.target).checked)" /> Montrer ses relations connues</label>
        @if (text().trim().length >= 2) {
          <ul class="found">
            @for (o of found(); track o.id) {
              <li draggable="true" (dragstart)="drag($event, o)">
                <span><b>{{ o.name || '(sans nom)' }}</b><small>{{ o.typeLabel }}{{ present().has(o.id) ? ' · déjà dans la vue' : '' }}</small></span>
                <button type="button" class="ghost" [attr.aria-label]="'Ajouter ' + o.name" [disabled]="busy()" (click)="add(o.id, o.name)">Ajouter</button>
              </li>
            } @empty { <li class="muted small">Aucun objet ne porte ce nom. Vous pouvez le créer.</li> }
          </ul>
          @if (total() > found().length) { <p class="muted small">{{ total() - found().length }} autre(s) : précisez le nom.</p> }
          <p class="muted small">Glissez un objet sur le dessin, ou dans une forme pour l'y ranger.</p>
        }
        <details [open]="creating()" (toggle)="creating.set($any($event.target).open)">
          <summary>Créer un objet absent du référentiel</summary>
          <form (submit)="create($event)">
            <label>Nom <input type="text" name="nom" autocomplete="off" [value]="newName()" (input)="setNewName($any($event.target).value)" /></label>
            <label>Type
              <select (change)="newType.set($any($event.target).value)">
                <option value="" [selected]="!newType()">Choisir un type</option>
                @for (g of groups(); track g.label) {
                  <optgroup [label]="g.label">@for (t of g.types; track t.key) { <option [value]="t.key" [selected]="t.key === newType()">{{ t.label }}</option> }</optgroup>
                }
              </select></label>
            @if (twins().length) {
              <div class="note" role="alert">
                Ce nom existe déjà. Utilisez la fiche existante si c'est le même objet.
                @for (o of twins(); track o.id) { <button type="button" class="ghost" [disabled]="busy()" (click)="add(o.id, o.name)">Ajouter « {{ o.name }} » ({{ o.typeLabel }})</button> }
              </div>
            }
            <button type="submit" [disabled]="busy() || !newName().trim() || !newType()">{{ twins().length ? 'Créer quand même' : 'Créer et ajouter' }}</button>
            <p class="muted small">L'objet entre au référentiel en brouillon. Il se complète et se propose depuis sa fiche.</p>
          </form>
        </details>
      </section>

      @if (shapes().length > 1) {
        <section aria-labelledby="c-link">
          <h3 id="c-link">Relier deux formes</h3>
          <label>De <select (change)="from.set($any($event.target).value)">
            <option value="" [selected]="!from()">Choisir</option>
            @for (s of shapes(); track s.id) { <option [value]="s.id" [selected]="s.id === from()">{{ names().get(s.id) }}</option> }
          </select></label>
          <label>Vers <select (change)="to.set($any($event.target).value)">
            <option value="" [selected]="!to()">Choisir</option>
            @for (s of shapes(); track s.id) { <option [value]="s.id" [selected]="s.id === to()">{{ names().get(s.id) }}</option> }
          </select></label>
          <p class="muted small">Ou cliquez une forme, puis l'autre. <button type="button" class="link" [disabled]="!from() && !to()" (click)="swap()">Inverser</button></p>
          @if (from() && to() && from() !== to()) {
            @for (r of known(); track r.id) {
              <div class="line"><span>{{ r.typeLabel }}{{ r.name ? ' « ' + r.name + ' »' : '' }}</span>
                @if (shown().has(r.id)) { <span class="muted small">déjà montrée</span> }
                @else { <button type="button" class="ghost" [disabled]="busy()" (click)="show(r.id)">Montrer</button> }</div>
            }
            @if (allowed().length) {
              <form (submit)="relate($event)">
                <label>Nouvelle relation <select (change)="relType.set($any($event.target).value)">
                  <option value="" [selected]="!relType()">Choisir un type</option>
                  @for (a of allowed(); track a.typeKey) { <option [value]="a.typeKey" [selected]="a.typeKey === relType()">{{ a.label }}</option> }
                </select></label>
                <label>Nom, facultatif <input type="text" autocomplete="off" [value]="relName()" (input)="relName.set($any($event.target).value)" /></label>
                <button type="submit" [disabled]="busy() || !relType()">Créer la relation et la tracer</button>
              </form>
            } @else if (rulesReady()) {
              <p class="note">Le métamodèle ne permet aucune relation dans ce sens. Essayez d'inverser.</p>
            }
          }
        </section>

        }
      @if (shapes().length) {
        <section aria-labelledby="c-shape">
          <h3 id="c-shape">Forme choisie</h3>
          <select aria-label="Forme" (change)="shape.set($any($event.target).value)">
            <option value="" [selected]="!current()">Aucune</option>
            @for (s of shapes(); track s.id) { <option [value]="s.id" [selected]="s.id === shape()">{{ names().get(s.id) }}</option> }
          </select>
          @if (current(); as s) {
            <label>Rangée dans <select [disabled]="busy()" (change)="nest($any($event.target).value)">
              <option value="" [selected]="!s.parentId">Aucune forme</option>
              @for (f of parents(); track f.id) { <option [value]="f.id" [selected]="f.id === s.parentId">{{ names().get(f.id) }}</option> }
            </select></label>
            @for (c of links(); track c.id) {
              <div class="line"><span>{{ c.typeLabel || 'Lien' }} : {{ names().get(c.sourceNodeId) }} → {{ names().get(c.targetNodeId) }}</span>
                <button type="button" class="ghost" [disabled]="busy()" [attr.aria-label]="'Retirer le lien ' + names().get(c.sourceNodeId) + ' vers ' + names().get(c.targetNodeId)" (click)="hide(c.id)">Retirer</button></div>
            }
            <button type="button" class="ghost" [disabled]="busy()" (click)="remove(s)">Retirer la forme de la vue{{ s.hasChildren ? ', avec son contenu' : '' }}</button>
            <p class="muted small">Retirer une forme ou un lien ne change pas le référentiel.</p>
          }
        </section>
      }

      <section aria-labelledby="c-view">
        <h3 id="c-view">La vue</h3>
        <form (submit)="rename($event)">
          <label>Nom <input type="text" autocomplete="off" [value]="viewName()" (input)="viewName.set($any($event.target).value)" /></label>
          <button type="submit" class="ghost" [disabled]="busy() || !viewName().trim() || viewName().trim() === diagram().name">Renommer</button>
        </form>
        @if (archiving()) {
          <div class="note">Archiver cette vue ? Ses objets et leurs relations restent dans le référentiel.
            <button type="button" [disabled]="busy()" (click)="archived.emit()">Archiver</button>
            <button type="button" class="ghost" (click)="archiving.set(false)">Garder</button></div>
        } @else { <button type="button" class="link" (click)="archiving.set(true)">Archiver cette vue…</button> }
      </section>
    </div>
  `,
  styles: `
    :host { flex: none; width: 330px; display: flex; flex-direction: column; min-height: 0; background: var(--card); border-right: 1px solid var(--line); }
    h2 { margin: 0; padding: 14px 14px 8px; font-size: 16px; }
    .scroll { flex: 1; overflow: auto; padding: 0 14px 14px; }
    section { padding: 12px 0; border-top: 1px solid var(--line); display: grid; gap: 8px; }
    h3 { margin: 0; font-size: 14px; }
    form, label { display: grid; gap: 6px; }
    label { font-size: 13px; }
    label.check { display: flex; align-items: center; gap: 7px; }
    input:not([type=checkbox]), select { width: 100%; }
    p { margin: 0; }
    details form { padding-top: 8px; }
    .found { list-style: none; margin: 0; padding: 0; display: grid; gap: 4px; }
    .found li, .line { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
    .found li[draggable] { cursor: grab; padding: 5px 6px; border: 1px solid var(--line); border-radius: 6px; }
    .found b, .found small { display: block; overflow-wrap: anywhere; }
    .found small { color: var(--muted); }
    .line { font-size: 13px; overflow-wrap: anywhere; }
    button.link { background: none; border: 0; padding: 0; color: var(--accent); text-decoration: underline; font-weight: 500; justify-self: start; }
    button.link:disabled { color: var(--muted); text-decoration: none; }
    .note button { margin-top: 6px; }
  `,
})
export class ComposePanel {
  private api = inject(Api);
  diagram = input.required<any>();
  run = input.required<Runner>();
  /** Forme cliquée dans le dessin ; `n` distingue deux clics sur la même forme. */
  picked = input<{ id: string; n: number } | null>(null);
  archived = output<void>();

  busy = signal(false);
  error = signal('');
  notice = signal('');

  text = signal('');
  found = signal<Brief[]>([]);
  total = signal(0);
  withRelations = signal(true);
  creating = signal(false);
  newName = signal('');
  newType = signal('');
  twins = signal<Brief[]>([]);
  private meta = signal<any>({ layers: [], objectTypes: [] });
  private request = 0;
  private twinRequest = 0;

  from = signal('');
  to = signal('');
  shape = signal('');
  relType = signal('');
  relName = signal('');
  rulesReady = signal(false);
  private rules = signal<AllowedRelation[]>([]);
  private outgoing = signal<any[]>([]);

  viewName = signal('');
  archiving = signal(false);

  shapes = computed<DiagramNode[]>(() => (this.diagram().nodes as DiagramNode[]).filter((n) => n.elementId));
  names = computed(() => labels(this.shapes()));
  present = computed(() => new Set(this.shapes().map((n) => n.elementId!)));
  current = computed(() => this.shapes().find((n) => n.id === this.shape()));
  parents = computed(() => (this.current() ? frames(this.shapes(), this.shape()) : []));
  links = computed(() => (this.diagram().connections as any[]).filter((c) => c.sourceNodeId === this.shape() || c.targetNodeId === this.shape()));
  private source = computed(() => this.shapes().find((n) => n.id === this.from()));
  private target = computed(() => this.shapes().find((n) => n.id === this.to()));
  allowed = computed(() => relationsTo(this.rules(), (this.target() as any)?.typeKey ?? ''));
  known = computed(() => this.outgoing().filter((r) => r.other?.id === this.target()?.elementId));
  /** Relations déjà tracées entre ces deux formes. */
  shown = computed(() => new Set((this.diagram().connections as any[])
    .filter((c) => c.sourceNodeId === this.from() && c.targetNodeId === this.to()).map((c) => c.relationshipId)));

  groups = computed(() => [...(this.meta().layers as any[])].sort((a, b) => a.order - b.order)
    .map((l) => ({ label: l.label as string, types: (this.meta().objectTypes as any[]).filter((t) => !t.archived && t.layerKey === l.key).sort((a, b) => a.label.localeCompare(b.label, 'fr')) }))
    .filter((g) => g.types.length));

  constructor() {
    this.api.get('/metamodel').then((m) => this.meta.set(m), (e) => this.error.set(e.message));
    effect(() => { const d = this.diagram(); untracked(() => this.viewName.set(d.name)); });
    // Un clic choisit la forme, et remplit « De » puis « Vers » ; un troisième recommence.
    effect(() => {
      const p = this.picked();
      untracked(() => {
        if (!p || !this.shapes().some((s) => s.id === p.id)) return;
        this.shape.set(p.id);
        if (!this.source() || this.target()) { this.from.set(p.id); this.to.set(''); }
        else if (p.id !== this.from()) this.to.set(p.id);
      });
    });
    effect(() => {
      const id = this.source()?.elementId;
      untracked(() => this.loadRules(id ?? null));
    });
    effect(() => { this.from(); this.to(); untracked(() => { this.relType.set(''); this.relName.set(''); }); });
  }

  private async loadRules(id: string | null): Promise<void> {
    this.rulesReady.set(false);
    this.rules.set([]);
    this.outgoing.set([]);
    if (!id) return;
    try {
      const [rules, sheet] = await Promise.all([this.api.get(`/objects/${id}/allowed-relations`), this.api.get(`/objects/${id}`)]);
      if (this.source()?.elementId !== id) return;
      this.rules.set(rules.outgoing);
      this.outgoing.set(sheet.outgoing);
      this.rulesReady.set(true);
    } catch (e: any) { this.error.set(e.message); }
  }

  search(value: string): void {
    this.text.set(value);
    const mine = ++this.request;
    if (value.trim().length < 2) { this.found.set([]); this.total.set(0); return; }
    this.api.get(`/objects?q=${encodeURIComponent(value.trim())}&limit=8`).then((d) => {
      if (mine !== this.request) return;
      this.found.set(d.items);
      this.total.set(d.total);
    }, (e) => this.error.set(e.message));
  }

  setNewName(value: string): void {
    this.newName.set(value);
    const mine = ++this.twinRequest;
    const key = value.trim().toLocaleLowerCase('fr');
    if (key.length < 2) return this.twins.set([]);
    this.api.get(`/objects?q=${encodeURIComponent(value.trim())}&limit=50`).then((d) => {
      if (mine === this.twinRequest) this.twins.set(d.items.filter((o: Brief) => o.name.trim().toLocaleLowerCase('fr') === key).slice(0, 3));
    }, () => undefined);
  }

  drag(event: DragEvent, o: Brief): void {
    event.dataTransfer?.setData(DRAG_TYPE, o.id);
    if (event.dataTransfer) event.dataTransfer.effectAllowed = 'copy';
  }

  /** Dépose un objet ; appelée aussi par le dessin, avec un point et un cadre. */
  async add(objectId: string, name: string, at?: { x: number; y: number; parentId: string | null }): Promise<boolean> {
    return this.act(() => this.api.post(`/diagrams/${this.diagram().id}/formes`, { objectId, ...at, relations: this.withRelations() }), name ? `« ${name} » ajouté.` : 'Objet ajouté.');
  }

  async create(event: Event): Promise<void> {
    event.preventDefault();
    const name = this.newName().trim();
    if (this.busy() || !name || !this.newType()) return;
    let id = '';
    const ok = await this.act(async () => {
      if (!id) id = (await this.api.post('/objects', { typeKey: this.newType(), name })).id;
      return this.api.post(`/diagrams/${this.diagram().id}/formes`, { objectId: id, relations: false });
    }, `« ${name} » créé en brouillon et ajouté.`);
    if (ok) { this.newName.set(''); this.twins.set([]); }
    // L'objet existe mais n'est pas dans la vue : le dire évite d'en créer un second.
    else if (id) { this.error.set(`« ${name} » est créé, mais pas ajouté à la vue. ${this.error()} Cherchez-le ci-dessus pour l'ajouter.`); this.search(name); this.newName.set(''); }
  }

  show(relationshipId: string): Promise<boolean> {
    return this.act(() => this.api.post(`/diagrams/${this.diagram().id}/liens`, { relationshipId, sourceNodeId: this.from(), targetNodeId: this.to() }), 'Relation montrée.');
  }

  async relate(event: Event): Promise<void> {
    event.preventDefault();
    const [s, t, from, to] = [this.source(), this.target(), this.from(), this.to()];
    if (this.busy() || !s || !t || !this.relType()) return;
    let id = '';
    const body = { typeKey: this.relType(), sourceId: s.elementId, targetId: t.elementId, name: this.relName().trim() || null };
    const ok = await this.act(async () => {
      id = (await this.api.post('/relationships', body)).id;
      return this.api.post(`/diagrams/${this.diagram().id}/liens`, { relationshipId: id, sourceNodeId: from, targetNodeId: to });
    }, 'Relation créée dans le référentiel et tracée.');
    if (ok) { this.relType.set(''); this.relName.set(''); }
    else if (id) this.error.set(`La relation est créée, mais pas tracée. ${this.error()} Utilisez « Montrer ».`);
    if (id) await this.loadRules(s.elementId);
  }

  swap(): void { const f = this.from(); this.from.set(this.to()); this.to.set(f); }
  hide(id: string): Promise<boolean> { return this.act(() => this.api.delete(`/diagrams/${this.diagram().id}/liens/${encodeURIComponent(id)}`), 'Lien retiré de la vue.'); }
  nest(parentId: string): Promise<boolean> {
    return this.act(() => this.api.put(`/diagrams/${this.diagram().id}/formes/${encodeURIComponent(this.shape())}/cadre`, { parentId: parentId || null }), parentId ? 'Forme rangée.' : 'Forme sortie de son cadre.');
  }
  remove(s: DiagramNode): Promise<boolean> {
    return this.act(() => this.api.delete(`/diagrams/${this.diagram().id}/formes/${encodeURIComponent(s.id)}`), `« ${s.name} » retiré de la vue.`);
  }
  rename(event: Event): void {
    event.preventDefault();
    this.act(() => this.api.put(`/diagrams/${this.diagram().id}/nom`, { name: this.viewName().trim() }), 'Vue renommée.');
  }

  private async act(op: () => Promise<any>, done: string): Promise<boolean> {
    this.busy.set(true);
    this.error.set('');
    this.notice.set('');
    const problem = await this.run()(op);
    this.busy.set(false);
    if (problem) this.error.set(problem); else this.notice.set(done);
    return !problem;
  }
}
