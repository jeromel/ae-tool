import { glyphPath } from '../glyphs';
import { untracked, afterNextRender, Injector, Component, computed, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api, Brief, SOURCE_LABELS } from '../api';
import { Session } from '../session';

@Component({
  imports: [RouterLink],
  template: `
    <h1>Tous les objets</h1>
    <p class="lead">Les objets d'architecture existent indépendamment des vues : un objet n'est créé qu'une fois, quel que soit le nombre de diagrammes où il apparaît.</p>
    <div class="card flush list-surface">
      <div class="tools">
        <select aria-label="Couche" (change)="setLayer($any($event.target).value)">
          <option value="">Toutes les couches</option>
          @for (l of meta()?.layers ?? []; track l.key) { <option [value]="l.key" [selected]="layer() === l.key">{{ l.label }}</option> }
        </select>
        <select aria-label="Type" (change)="type.set($any($event.target).value); sync()">
          <option value="">Tous les types</option>
          @for (t of types(); track t.key) { <option [value]="t.key" [selected]="type() === t.key">{{ t.label }}</option> }
        </select>
        <select aria-label="État de validation" (change)="status.set($any($event.target).value); sync()">
          <option value="">Tous les états</option>
          @for (s of statuses; track s) { <option [value]="s" [selected]="status() === s">{{ s }}</option> }
        </select>
        <input type="search" aria-label="Nom ou valeur de propriété" placeholder="Nom ou valeur de propriété" [value]="q()" (input)="q.set($any($event.target).value); sync()" />
        <span class="muted">{{ total() }} objet(s)@if (total() > items().length) {, {{ items().length }} affichés}</span>
        <span class="right tools-right">
          <!-- Droit serveur : AccessRules.cs, écriture sous /api/objects → contributeur. -->
          @if (session.can('contributeur')) { <a class="btn" routerLink="/objets/nouveau" [queryParams]="type() ? { type: type() } : {}">Nouvel objet</a> }
          <a class="btn ghost" [href]="api.url('/export/objects.csv')">Exporter en CSV</a>
        </span>
      </div>
      <div class="scroll tall" style="--above: 190px">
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
  styles: `.tools-right { display: flex; gap: 8px; }`,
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

  load(): void {
    const current = ++this.generation;
    const p = new URLSearchParams({ layer: this.layer(), type: this.type(), q: this.q(), status: this.status() });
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
    });
  }

  open(id: string): void {
    this.router.navigate(['/objets', id]);
  }
}
