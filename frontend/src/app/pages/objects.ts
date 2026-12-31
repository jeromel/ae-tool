import { glyphPath } from '../glyphs';
import { untracked, afterNextRender, Injector, Component, computed, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api, Brief, SOURCE_LABELS } from '../api';
import { maxFilterBytes, readFilter } from '../object-filter';
import { Session } from '../session';

@Component({
  imports: [RouterLink],
  template: `
    <h1>Tous les objets</h1>
    <p class="lead">Les objets d'architecture existent indépendamment des vues : un objet n'est créé qu'une fois, quel que soit le nombre de diagrammes où il apparaît.</p>
    <div class="card flush list-surface">
      <div class="tools">
        <select aria-label="Couche" (change)="setLayer($any($event.target).value)">
          <option value="" [selected]="!layer()">Toutes les couches</option>
          @for (l of meta()?.layers ?? []; track l.key) { <option [value]="l.key" [selected]="layer() === l.key">{{ l.label }}</option> }
        </select>
        <select aria-label="Type" (change)="type.set($any($event.target).value); sync()">
          <option value="" [selected]="!type()">Tous les types</option>
          @for (t of types(); track t.key) { <option [value]="t.key" [selected]="type() === t.key">{{ t.label }}</option> }
        </select>
        <select aria-label="État de validation" (change)="status.set($any($event.target).value); sync()">
          <option value="" [selected]="!status()">Tous les états</option>
          @for (s of statuses; track s) { <option [value]="s" [selected]="status() === s">{{ s }}</option> }
        </select>
        <input type="search" aria-label="Nom ou valeur de propriété" placeholder="Nom ou valeur de propriété" [value]="q()" (input)="q.set($any($event.target).value); sync()" />
        <span class="muted">{{ total() }} objet(s)@if (total() > items().length) {, {{ items().length }} affichés}</span>
        <span class="right tools-right">
          <!-- Droit serveur : AccessRules.cs, écriture sous /api/objects → contributeur. -->
          @if (session.can('contributeur')) { <a class="btn" routerLink="/objets/nouveau" [queryParams]="type() ? { type: type() } : {}">Nouvel objet</a> }

        </span>
      </div>
      @if (!session.statique()) {
        <div class="tools">
          <button class="btn ghost" [disabled]="!filtered()" (click)="saveFilter()">Enregistrer le filtre</button>
          <button class="btn ghost" [disabled]="!meta()" (click)="picker.click()">Ouvrir un filtre</button>
          <input #picker type="file" hidden accept=".json" (change)="restore(picker.files?.[0]); picker.value = ''" />
          @if (filtered()) { <button class="link" (click)="clear()">Effacer les critères</button> }
          @if (!session.business() && !session.apercu() && !api.etat) {
            <span class="right tools-right">
              <span>{{ loading() ? 'Chargement…' : total() + ' objets à exporter' }}</span>
              <button class="btn ghost" [disabled]="loading() || !total() || busy()" (click)="download('csv')">Exporter en CSV</button>
              <button class="btn ghost" [disabled]="loading() || !total() || busy()" (click)="download('xlsx')">Exporter en Excel</button>
            </span>
          }
        </div>
        <p class="small muted notice">Le filtre contient vos critères. Les exports incluent toutes les propriétés des résultats, même au-delà des lignes affichées. Les valeurs multiples occupent des colonnes numérotées. Conservez ces fichiers en lieu sûr.</p>
      }
      @if (error()) { <p class="error notice" role="alert">{{ error() }}</p> }
      <div class="scroll tall" style="--above: 290px">
        <table>
          <tr><th>Nom</th><th>Type</th><th>Couche</th><th>Source</th><th>Statut</th></tr>
          @for (o of items(); track o.id) {
            <tr class="click" (click)="open(o.id)">
              <td><span class="swatch" [style.background]="fills()[o.typeKey]"></span><a [attr.data-object]="o.id" (click)="$event.stopPropagation()" [routerLink]="['/objets', o.id]">{{ o.name || '(sans nom)' }}</a></td>
              <td><svg width="22" height="22" viewBox="0 0 16 16" style="vertical-align:middle" aria-hidden="true"><path [attr.d]="glyphPath(o.icon)" stroke="currentColor" fill="none" stroke-width="1.25"/></svg> {{ o.typeLabel }}</td><td>{{ o.layerLabel }}</td><td>{{ sources[o.source] ?? o.source }}</td><td><span class="chip" [class.ok]="o.status === 'Validé'" [class.warn]="o.status === 'Proposé'">{{ o.status }}</span></td>
            </tr>
          }
        </table>
      </div>
    </div>
  `,
  styles: `.tools-right { display: flex; align-items: center; gap: 8px; } .notice { margin: 4px 16px 10px; }`,
})
export class ObjectsPage {
  readonly glyphPath = glyphPath;
  api = inject(Api);
  session = inject(Session);
  private router = inject(Router);
  private injector = inject(Injector);
  private generation = 0;
  private returning = this.router.lastSuccessfulNavigation()?.finalUrl?.root.children['primary']?.segments;
  typeInitial = input<string>(undefined, {alias:'type'});
  couche = input<string>();
  /** Texte cherché, transmis par la recherche du menu. */
  rechercheInitiale = input<string>(undefined, { alias: 'q' });
  /** État de validation demandé par l'adresse (« ?etat=Proposé »), pour un lien direct vers ce qui attend. */
  etat = input<string>();
  meta = signal<any>(null);
  layer = signal('');
  type = signal('');
  q = signal('');
  status = signal('');
  statuses = ['Brouillon', 'Proposé', 'Validé'];
  items = signal<Brief[]>([]);
  total = signal(0);
  sources = SOURCE_LABELS;
  /** Couleur de fond de chaque type, pour repérer la nature d'un objet d'un coup d'œil. */
  fills = computed<Record<string, string>>(() =>
    Object.fromEntries(((this.meta()?.objectTypes ?? []) as any[]).map((t) => [t.key, t.visual?.fill ?? '#ffffff'])),
  );

  constructor() {
    this.api.get('/metamodel').then((m) => this.meta.set(m));
    effect(() => {
      this.type.set(this.typeInitial() ?? '');
      this.layer.set(this.couche() ?? '');
      this.q.set(this.rechercheInitiale() ?? '');
      this.status.set(this.etat() ?? '');
      untracked(() => this.load());
    });
  }

  types(): any[] {
    const all = (this.meta()?.objectTypes ?? []) as any[];
    return all.filter((t) => !this.layer() || t.layerKey === this.layer()).sort((a, b) => a.label.localeCompare(b.label));
  }

  setLayer(layer: string): void {
    this.layer.set(layer);
    this.type.set('');
    this.sync();
  }

  sync(): void {
    this.router.navigate([], { queryParams: { couche: this.layer() || null, type: this.type() || null,
      etat: this.status() || null, q: this.q() || null }, replaceUrl: true });
  }

  busy = signal(false);
  loading = signal(true);
  error = signal('');
  criteria = computed(() => ({ layer: this.layer(), type: this.type(), q: this.q(), status: this.status() }));
  filtered = computed(() => Object.values(this.criteria()).some(v => v.trim()));

  clear(): void {
    void this.router.navigate([], { queryParams: {}, replaceUrl: true });
  }

  private save(file: File): void {
    const link = document.createElement('a');
    link.href = URL.createObjectURL(file);
    link.download = file.name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 1000);
  }

  saveFilter(): void {
    this.error.set('');
    const text = JSON.stringify({ version: 1, ...this.criteria() });
    try {
      readFilter(text);
      this.save(new File([text], 'filtre-ae.json', { type: 'application/json' }));
    } catch { this.error.set('Critères trop longs ou invalides.'); }
  }

  async restore(file?: File): Promise<void> {
    if (!file) return;
    try {
      if (file.size > maxFilterBytes) throw new Error();
      const f = readFilter(await file.text());
      const m = this.meta();
      if ((f.layer && !m.layers.some((l: {key: string}) => l.key === f.layer)) ||
          (f.type && !m.objectTypes.some((t: {key: string; layerKey: string}) =>
            t.key === f.type && (!f.layer || t.layerKey === f.layer))) ||
          (f.status && !this.statuses.includes(f.status))) throw new Error();
      this.error.set('');
      await this.router.navigate([], { queryParams: { couche: f.layer || null, type: f.type || null,
        etat: f.status || null, q: f.q || null }, replaceUrl: true });
    } catch { this.error.set('Filtre invalide ou incompatible avec ce référentiel. Critères inchangés.'); }
  }

  async download(format: 'csv' | 'xlsx'): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      const params = new URLSearchParams(this.criteria());
      this.save(await this.api.file(`/export/objects.${format}?${params}`));
    } catch (e) { this.error.set((e as Error).message); }
    finally { this.busy.set(false); }
  }

  load(): void {
    const current = ++this.generation;
    this.error.set('');
    this.loading.set(true);
    const p = new URLSearchParams(this.criteria());
    this.api.get(`/objects?${p}`).then((d) => {
      if (current !== this.generation) return;
      this.items.set(d.items);
      const from = this.returning;
      this.returning = undefined;
      if (from?.[0]?.path === 'objets' && from[1]) {
        const id = from[1].path;
        afterNextRender(() => {
          const link = document.querySelector<HTMLElement>('[data-object="' + CSS.escape(id) + '"]');
          link?.focus({ preventScroll: true });
          link?.scrollIntoView({ block: 'center' });
        }, { injector: this.injector });
      }
      this.total.set(d.total);
      this.loading.set(false);
    }).catch(() => {
      if (current !== this.generation) return;
      this.total.set(0);
      this.items.set([]);
      this.loading.set(false);
      this.error.set('Liste indisponible. Rechargez la page pour réessayer.');
    });
  }

  open(id: string): void {
    this.router.navigate(['/objets', id]);
  }
}
