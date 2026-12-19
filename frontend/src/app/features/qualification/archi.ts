import { DatePipe } from '@angular/common';
import { Session } from '../../session';
import { valid, type Rule } from './rules';
import { ArchiPicker } from './archi-picker';
import { batchReady, checkedIds, integrationEntries, selection, type Workshop, type Summary, type Integration } from './archi-session';
import { Component, computed, inject, signal } from '@angular/core';
import { Qualification } from './qualification';
import { enrich, readArchi } from './archi-xml';
import { Api } from '../../api';

interface Meta {
  objectTypes: {archived?: boolean; key: string; label: string}[];
  transcoding: {
    typeMarkerProperty: string;
    elements: {archimateType: string; typeKey: string; whenProperty?: string; whenValue?: string}[];
  };
}

@Component({
  selector: 'app-archi',
  imports: [Qualification, DatePipe, ArchiPicker],
  template: `
    <details class="card">
      <summary>Préqualifier un modèle Archi avant import (facultatif)</summary>
      <p>Choisissez un XML Open Exchange 3. Le travail reste local jusqu’à l’enregistrement explicite de la session sur le serveur.</p>
      <fieldset [disabled]="loading()">
        <input type="file" accept=".xml" aria-label="Modèle à préqualifier" (change)="load($event)" />
        @if (admin()) {
          <button type="button" class="ghost" (click)="list()">Sessions enregistrées</button>
          @if (sessions(); as list) {
            <div class="scroll">
              @for (s of list; track s.id) {
                <p><button type="button" class="ghost" (click)="resume(s.id)">Reprendre {{ s.name }}</button>
                  · version {{ s.version }} · {{ s.updatedAt | date:'dd/MM/yyyy HH:mm' }}</p>
              } @empty { <p>Aucune session enregistrée.</p> }
            </div>
          }
          @if (model()) {
            <p>Enregistrer transmet le XML complet (10 Mo maximum), les règles ajoutées, la propriété et les choix au serveur.</p>
            <label>Nom de la session <input [value]="name()" (input)="name.set($any($event.target).value)" /></label>
            <button type="button" (click)="save()" [disabled]="!name().trim() || !dirty()">Enregistrer la session</button>
            <span role="status">{{ dirty() ? 'Modifications non enregistrées' : 'Version enregistrée · ' + current()?.version }}</span>
          }
        }
        @if (loading()) { <p role="status">Opération en cours…</p> }
      @if (model()) {
        <p>{{rows().length}} éléments · {{marked()}} portent déjà un marqueur de type reconnu.</p>
        <label><input type="checkbox" [checked]="skip()" (change)="skip.set($any($event.target).checked)"> Masquer les types déjà marqués</label>
        <app-qualification [(rules)]="rules" [accepted]="accepted()" [rows]="scope()" [types]="types()" (accept)="accept($event)" />
        <details>
          <summary>Rechercher et qualifier manuellement</summary>
          <input type="search" placeholder="Nom, concept ou identifiant" [value]="query()" (input)="query.set($any($event.target).value)" />
          <p>Les 30 premiers résultats sont affichés. Affinez la recherche au besoin.</p>
          <table>
            @for (r of manual(); track r.key) {
              <tr><td>{{r.label}}<br><small>{{r.key}}</small></td><td>{{r.concept}}</td>
                <td><select #type (change)="0" [attr.aria-label]="'Type de ' + r.label">
                  <option value="">Choisir un type…</option>
                  @for (t of types(); track t.key) { <option [value]="t.key">{{t.label}}</option> }
                </select></td>
                <td><button type="button" [disabled]="!type.value" (click)="accept({key:r.key,typeKey:type.value})">Retenir</button></td>
              </tr>
            }
          </table>
        </details>
        @if (choices().length) {
          <h3>Copie enrichie · {{ choices().length }} élément(s) validé(s)</h3>
          <label>Propriété texte <input [value]="property()" (input)="property.set($any($event.target).value)" /></label>
          <p>Le marqueur configuré « {{ marker() }} » attend la clé du type. Pour une autre propriété, vérifiez les conditions dans Métamodèle › Transcodification ArchiMate. Un marqueur existant peut primer sur ces conditions.</p>
          @if (admin()) {
            <button type="button" class="ghost" (click)="selectAll(true)">Cocher tous les objets</button>
            <button type="button" class="ghost" (click)="selectAll(false)">Décocher tous les objets</button>
            {{ batchChoices().length }} objet(s) dans le lot. La copie XML inclut tous les choix.
          }
          <div class="scroll"><table>
            <tr>@if (admin()) { <th>Lot</th> }<th>Élément</th><th>Type validé</th><th>Avant</th><th>Valeur à écrire</th><th>Correspondance</th><th></th></tr>
            @for (c of choices(); track c.key) {
              <tr>
                @if (admin()) {
                  <td><input type="checkbox" [attr.aria-label]="'Inclure ' + c.label" [checked]="!excluded().has(c.key)" (change)="toggle(c.key)"></td>
                }
                <td>{{ c.label }} · {{ c.key }}
                  @if (resultLabels().get(c.key); as status) { <div class="chip">{{ status }}</div> }
                </td><td>{{ c.typeKey }}</td><td>{{ c.before ?? '—' }}</td>
                <td><input [attr.aria-label]="'Valeur pour ' + c.label" [value]="c.value" (input)="edit(c, $any($event.target).value)" /></td>
                <td>{{ c.hint }}</td>
                <td><button class="btn ghost" (click)="remove(c.key)">Retirer</button></td></tr>
            }
          </table></div>
          <p>La copie conserve tout le modèle et remplace les valeurs indiquées uniquement pour les éléments validés. L’import reste séparé et peut conserver le type d’une fiche existante.</p>
          <button type="button" (click)="download()" [disabled]="invalid()">Télécharger la copie XML</button>
        }
        @if (admin()) {
            <h3>Intégration au référentiel</h3>
            <p>Ajoutez des relations ou des vues, même sans nouvel objet. Les éléments existants resteront inchangés. La simulation signale les dépendances en attente.</p>
            @if (model(); as data) {
              <app-archi-picker title="Relations" [items]="data.relations" [statuses]="resultLabels()"
                [ids]="relationIds()" (idsChange)="relationIds.set($event); report.set(null)" />
              <app-archi-picker title="Vues" [items]="data.views" [statuses]="resultLabels()"
                [ids]="viewIds()" (idsChange)="viewIds.set($event); report.set(null)" />
            }
            <p>Lot · {{ batchChoices().length }} objet(s), {{ relationIds().length }} relation(s), {{ viewIds().length }} vue(s) · {{ total() }} / 1 000</p>
            @if (!total() || total() > 1000) {
              <p>Choisissez entre 1 et 1 000 éléments au total.</p>
            } @else if (entries().length !== batchChoices().length) {
              <p>Chaque choix doit utiliser la propriété « {{ marker() }} » et la clé exacte d’un type actif.</p>
            } @else if (dirty()) { <p>Enregistrez la session avant d’intégrer le lot.</p> }
            <button type="button" class="ghost" (click)="integrate(true)" [disabled]="blocked()">Simuler le lot</button>
            <button type="button" (click)="integrate(false)" [disabled]="blocked()">Intégrer le lot validé</button>
            @if (report(); as r) {
              <div role="status">
                <p>{{ preview() ? "Simulation" : "Dernière intégration" }} · {{ r.added }} ajout(s), {{ r.unchanged }} élément(s) inchangé(s), {{ r.conflicts.length }} conflit(s), {{ r.pending.length }} en attente.</p>
                @if (r.pending.length) { <p>Dépendances en attente</p><ul>@for (reason of r.pending; track $index) { <li>{{ reason }}</li> }</ul> }
                @if (r.conflicts.length) { <p>Conflits à examiner</p><ul>@for (conflict of r.conflicts; track $index) { <li>{{ conflict }}</li> }</ul> }
              </div>
            }
        }
      }
      </fieldset>
      @if (error()) { <p role="alert" class="error">{{ error() }}</p> }
    </details>
  `,
  styles: ['fieldset { border:0; margin:0; padding:0; min-width:0 } summary { cursor:pointer; font-weight:700 } td { overflow-wrap:anywhere }'],
})
export class Archi {
  private api = inject(Api);
  private meta = signal<Meta | null>(null);
  private selected = signal(new Map<string, {typeKey: string; value: string}>());
  readonly model = signal<ReturnType<typeof readArchi> | null>(null);
  readonly rows = computed(() => this.model()?.rows ?? []);
  readonly types = computed(() => this.meta()?.objectTypes.filter(t => !t.archived) ?? []);
  readonly marker = computed(() => this.meta()?.transcoding.typeMarkerProperty ?? '');
  readonly accepted = computed(() => new Set(this.selected().keys()));
  readonly query = signal('');
  readonly skip = signal(false);
  readonly unmarked = computed(() => {
    const keys = new Set(this.types().map(t => t.key));
    return this.rows().filter(r => !keys.has(r.properties[this.marker()]));
  });
  readonly marked = computed(() => this.rows().length - this.unmarked().length);
  readonly scope = computed(() => this.skip() ? this.unmarked() : this.rows());
  readonly manual = computed(() => {
    const q = this.query().trim().toLowerCase();
    return this.scope().filter(r => [r.label, r.key, r.concept].some(s => s?.toLowerCase().includes(q))).slice(0,30);
  });
  readonly property = signal('');
  readonly error = signal('');
  readonly loading = signal(false);
  readonly choices = computed(() => {
    const name = this.property().trim();
    const selected = this.selected();
    return this.rows().filter(r => selected.has(r.key)).map(r => {
      const {typeKey, value} = selected.get(r.key)!;
      const rule = this.meta()?.transcoding.elements.find(e => e.archimateType === r.concept &&
        e.typeKey === typeKey && e.whenProperty === name && !!name && e.whenValue?.trim().toLowerCase() === value.trim().toLowerCase());
      const hint = this.property() === this.marker() ? (value === typeKey ? 'Marqueur conforme' : 'Clé différente du type validé')
        : rule ? 'Condition trouvée' : 'Condition non trouvée';
      return { key: r.key, label: r.label, before: r.properties[name], typeKey, value, hint };
    });
  });
  readonly invalid = computed(() => !this.property().trim() || !this.choices().length || this.choices().some(c => !c.value.trim()));

  private readonly session = inject(Session);
  private readonly endpoint = '/import/qualification';
  private xml = '';
  private readonly saved = signal('');
  readonly admin = computed(() => this.session.can('administrateur') && !this.session.business() &&
    !this.session.apercu() && !this.session.statique() && !this.api.etat);
  readonly name = signal('');
  readonly rules = signal<Rule[]>([]);
  readonly sessions = signal<Summary[] | null>(null);
  readonly current = signal<Summary | null>(null);
  readonly report = signal<Integration | null>(null);
  private readonly changes = computed(() => ({
    property: this.property(), rules: this.rules(),
    relationIds: this.relationIds(), viewIds: this.viewIds(),
    excluded: [...this.excluded()].filter(k => this.selected().has(k)),
    choices: Array.from(this.selected(), ([key, c]) => ({key, ...c})),
  }));
  // Le XML est immuable durant la session. Ne pas le sérialiser à chaque frappe.
  private readonly snapshot = computed(() => JSON.stringify([this.name(), this.changes()]));
  readonly dirty = computed(() => !this.current() || this.saved() !== this.snapshot());
  readonly excluded = signal(new Set<string>());
  readonly preview = signal(false);
  readonly batchChoices = computed(() => this.changes().choices.filter(c => !this.excluded().has(c.key)));
  readonly relationIds = signal<string[]>([]);
  readonly viewIds = signal<string[]>([]);
  readonly total = computed(() => this.batchChoices().length + this.relationIds().length + this.viewIds().length);
  readonly blocked = computed(() => this.dirty() || !batchReady(
    this.batchChoices().length, this.entries().length, this.relationIds().length, this.viewIds().length));
  readonly resultLabels = computed(() => {
    const labels = new Map<string,string>();
    for (const key of this.report()?.addedKeys ?? []) labels.set(key, this.preview() ? 'À créer' : 'Créé');
    for (const key of this.report()?.unchangedKeys ?? []) labels.set(key, 'Déjà présent');
    return labels;
  });

  selectAll(include: boolean) {
    this.excluded.set(new Set(include ? [] : this.selected().keys()));
    this.report.set(null);
  }

  toggle(key: string) {
    const excluded = new Set(this.excluded());
    if (excluded.has(key)) excluded.delete(key);
    else excluded.add(key);
    this.excluded.set(excluded);
    this.report.set(null);
  }

  readonly entries = computed(() => integrationEntries(this.batchChoices(), this.property(), this.marker(), this.types()));

  private async run(action: () => Promise<void>) {
    if (this.loading()) return;
    this.loading.set(true);
    this.error.set('');
    try { await action(); }
    catch (e) { this.error.set((e as Error).message); }
    finally { this.loading.set(false); }
  }

  list() {
    if (!this.admin()) return;
    return this.run(async () => this.sessions.set(await this.api.get<Summary[]>(this.endpoint)));
  }

  private replaceAllowed() {
    return !this.model() || !this.dirty() || window.confirm('Abandonner les modifications non enregistrées de la session en cours ?');
  }

  private open(state: Workshop, meta: Meta, name: string, summary: Summary | null) {
    if (typeof state?.xml !== 'string' || typeof state.property !== 'string' ||
        !Array.isArray(state.rules) || state.rules.length > 100 || !state.rules.every(valid))
      throw Error('Session illisible ou règles invalides.');
    const model = readArchi(state.xml);
    const selected = selection(state.choices, new Set(model.rows.map(r => r.key)));
    const excluded = state.excluded ?? [];
    if (!Array.isArray(excluded) || excluded.some(key => !selected.has(key))) throw Error('Sélection du lot invalide.');
    const relations = checkedIds(state.relationIds, model.relations);
    const views = checkedIds(state.viewIds, model.views);
    this.relationIds.set(relations);
    this.viewIds.set(views);
    this.xml = state.xml;
    this.meta.set(meta);
    this.model.set(model);
    this.selected.set(selected);
    this.excluded.set(new Set(excluded));
    this.property.set(state.property);
    this.rules.set(state.rules);
    this.query.set('');
    this.skip.set(false);
    this.name.set(name);
    this.current.set(summary);
    this.saved.set(this.snapshot());
    this.sessions.set(null);
    this.report.set(null);
  }

  load(event: Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file || !this.replaceAllowed()) return;
    return this.run(async () => {
      const [xml, meta] = await Promise.all([file.text(), this.api.get<Meta>('/metamodel')]);
      this.open({xml, property: meta.transcoding.typeMarkerProperty, choices: [], rules: []}, meta, file.name, null);
    });
  }

  resume(id: string) {
    if (!this.admin() || !this.replaceAllowed()) return;
    return this.run(async () => {
      const [record, meta] = await Promise.all([
        this.api.get<Summary & {state: string}>(this.endpoint + '/' + encodeURIComponent(id)),
        this.api.get<Meta>('/metamodel'),
      ]);
      const {state, ...summary} = record;
      this.open(JSON.parse(state), meta, summary.name, summary);
    });
  }

  save() {
    if (!this.admin() || !this.name().trim() || !this.dirty() || !this.model()) return;
    return this.run(async () => {
      const current = this.current();
      const snapshot = this.snapshot();
      const summary = await this.api.post<Summary>(this.endpoint, {
        id: current?.id ?? null, version: current?.version ?? 0, name: this.name().trim(),
        state: JSON.stringify({xml: this.xml, ...this.changes()}),
      });
      this.current.set(summary);
      this.saved.set(snapshot);
      this.sessions.set(null);
      this.report.set(null);
    });
  }

  integrate(preview: boolean) {
    const current = this.current();
    if (!this.admin() || !current || this.blocked()) return;
    return this.run(async () => {
      this.report.set(null);
      this.preview.set(preview);
      this.report.set(await this.api.post<Integration>(this.endpoint + '/' + encodeURIComponent(current.id) + (preview ? '/simuler' : '/integrer'),
        { version: current.version, entries: this.entries(), relationIds: this.relationIds(), viewIds: this.viewIds() }));
    });
  }

  accept(c: {key: string; typeKey: string}) { this.edit(c, c.typeKey); }

  edit(c: {key: string; typeKey: string}, value: string) {
    this.report.set(null);
    this.selected.update(m => new Map(m).set(c.key, {typeKey: c.typeKey, value}));
  }

  remove(key: string) {
    this.report.set(null);
    const next = new Map(this.selected());
    next.delete(key);
    if (this.excluded().has(key)) this.toggle(key);
    this.selected.set(next);
  }

  download() {
    if (this.invalid()) return;
    this.error.set('');
    try {
      const xml = enrich(this.model()!, this.property().trim(), new Map(this.choices().map(c => [c.key, c.value.trim()])));
      const a = document.createElement('a');
      a.href = URL.createObjectURL(new Blob([xml], {type: 'application/xml'}));
      a.download = 'modele-qualifie.xml';
      a.click();
      setTimeout(() => URL.revokeObjectURL(a.href), 30000);
    } catch (e) { this.error.set((e as Error).message); }
  }
}
