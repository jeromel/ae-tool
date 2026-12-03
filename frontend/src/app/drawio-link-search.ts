import { Component, ElementRef, afterNextRender, inject, input, output, signal } from '@angular/core';
import { Api, Brief } from './api';
import { designatesTwo, resultsFoot } from './drawio-choices';

/**
 * EV-05 R2 (maquette de Camille, note-ecrans-ev05 §0.2 et §1) : relier une forme du dessin à un objet, dans une sous-ligne
 * du tableau. La liste ne flotte pas (elle serait coupée par le tableau) : 8 résultats au plus, avec le total. Le type
 * reconnu filtre la recherche, et le dit ; « tous les types » l'enlève. Flèches, Entrée, Échap au clavier.
 */
@Component({
  selector: 'app-drawio-link-search',
  host: { class: 'dls', role: 'group', '[attr.aria-label]': '"Relier « " + label() + " » à un objet"' },
  template: `
    <div class="dls-bar">
      <label class="dls-field"><span>Chercher</span>
        <input type="search" [value]="text()" autocomplete="off" [attr.aria-label]="'Chercher l\\'objet à relier à « ' + label() + ' »'"
          (input)="type($any($event.target).value)" (keydown)="key($event)" /></label>
      <span class="dls-in">dans :
        @if (filtered()) { <b>{{ typeLabel() }}</b> · <button type="button" class="link" (click)="allTypes()">tous les types</button> }
        @else { tous les types }
      </span>
      <button type="button" class="ghost" (click)="cancelled.emit()">Annuler</button>
    </div>
    @if (error()) { <p class="dls-msg bad" role="alert">{{ error() }}</p> }
    @else if (text().trim().length < 2) { <p class="dls-msg">Tapez au moins 2 lettres.</p> }
    @else if (!items().length && !loading()) {
      <p class="dls-msg">Aucun{{ filtered() ? ' objet de type « ' + typeLabel() + ' »' : ' objet' }} ne contient « {{ text().trim() }} ».
        @if (filtered()) { <button type="button" class="link" (click)="allTypes()">Chercher dans tous les types ?</button> }
      </p>
    } @else {
      <ul class="dls-list" role="listbox" [attr.aria-label]="'Objets trouvés'">
        @for (o of items(); track o.id; let n = $index) {
          <li role="option" [attr.aria-selected]="n === active()" [class.on]="n === active()" (mousedown)="$event.preventDefault()" (click)="choose(o)">
            <b>{{ o.name || '(sans nom)' }}</b> <span>{{ o.typeLabel }}</span></li>
        }
      </ul>
      @if (foot()) { <p class="dls-msg">{{ foot() }}</p> }
    }
    <label class="dls-check"><input type="checkbox" [checked]="alsoOther()" (change)="alsoOther.set($any($event.target).checked)" />
      Cette forme désigne aussi un autre objet</label>
  `,
  styles: `
    /* La barre « 3. Importer » colle en bas de l'écran : la sous-ligne s'ouvre au-dessus d'elle, jamais dessous. */
    :host { display: block; padding: 8px 0 4px; scroll-margin-bottom: 200px; scroll-margin-top: 60px; }
    .dls-bar { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
    .dls-field { display: flex; align-items: center; gap: 6px; }
    .dls-field span { font-weight: 600; }
    .dls-field input { width: 260px; max-width: 60vw; }
    .dls-in { color: var(--muted); font-size: 13px; }
    .link { background: none; border: 0; padding: 0; color: var(--accent); font: inherit; text-decoration: underline; cursor: pointer; }
    .dls-list { list-style: none; margin: 6px 0 0; padding: 0; max-width: 560px; }
    .dls-list li { display: flex; gap: 10px; align-items: baseline; padding: 5px 8px; border-radius: 6px; cursor: pointer; }
    .dls-list li.on, .dls-list li:hover { background: var(--accent-soft); }
    .dls-list b { font-weight: 600; overflow-wrap: anywhere; }
    .dls-list span { font-size: 12px; color: var(--muted); }
    .dls-msg { margin: 6px 0 0; color: var(--muted); font-size: 13px; }
    .dls-msg.bad { color: var(--bad); }
    .dls-check { display: flex; gap: 6px; align-items: center; margin-top: 8px; font-size: 13px; }
  `,
})
export class DrawioLinkSearch {
  private api = inject(Api);
  private host = inject(ElementRef);
  label = input.required<string>();
  typeKey = input<string | null>(null);
  typeLabel = input<string | null>(null);
  /** État déjà choisi de la case « désigne aussi un autre objet » ; absent, il se déduit du libellé. */
  also = input<boolean | null>(null);
  picked = output<{ object: Brief; alsoOther: boolean }>();
  cancelled = output<void>();

  text = signal('');
  items = signal<Brief[]>([]);
  total = signal(0);
  active = signal(0);
  loading = signal(false);
  error = signal('');
  alsoOther = signal(false);
  /** Le filtre sur le type reconnu ; levé par « tous les types ». */
  private wide = signal(false);
  private request = 0;

  constructor() {
    afterNextRender(() => {
      this.alsoOther.set(this.also() ?? designatesTwo(this.label()));
      (this.host.nativeElement as HTMLElement).scrollIntoView({ block: 'nearest' });
      ((this.host.nativeElement as HTMLElement).querySelector('input[type=search]') as HTMLInputElement | null)?.focus();
    });
  }

  filtered(): boolean { return !!this.typeKey() && !this.wide(); }
  foot(): string { return resultsFoot(this.items().length, this.total()); }

  allTypes(): void {
    this.wide.set(true);
    this.type(this.text());
  }

  type(value: string): void {
    this.text.set(value);
    this.error.set('');
    this.active.set(0);
    if (value.trim().length < 2) { this.items.set([]); this.total.set(0); return; }
    const mine = ++this.request;
    const types = this.filtered() ? `&types=${encodeURIComponent(this.typeKey()!)}` : '';
    this.loading.set(true);
    this.api.get(`/objects/search?q=${encodeURIComponent(value)}${types}&limit=8`).then((d) => {
      if (mine !== this.request) return; // une saisie plus récente est en cours
      this.items.set(d.items);
      this.total.set(d.total);
      requestAnimationFrame(() => (this.host.nativeElement as HTMLElement).scrollIntoView({ block: 'nearest' }));
    }).catch((e) => { if (mine === this.request) this.error.set((e as Error).message); })
      .finally(() => { if (mine === this.request) this.loading.set(false); });
  }

  key(e: KeyboardEvent): void {
    const n = this.items().length;
    if (e.key === 'ArrowDown' && n) { e.preventDefault(); this.active.set((this.active() + 1) % n); }
    else if (e.key === 'ArrowUp' && n) { e.preventDefault(); this.active.set((this.active() - 1 + n) % n); }
    else if (e.key === 'Enter') { e.preventDefault(); const o = this.items()[this.active()]; if (o) this.choose(o); }
    else if (e.key === 'Escape') { e.preventDefault(); this.cancelled.emit(); }
  }

  choose(o: Brief): void {
    this.picked.emit({ object: o, alsoOther: this.alsoOther() });
  }
}
