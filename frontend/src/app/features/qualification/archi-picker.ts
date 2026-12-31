import { Component, computed, input, model, signal } from '@angular/core';

@Component({
  selector: 'app-archi-picker',
  template: `
    <details>
      <summary>{{ title() }} · {{ ids().length }} sur {{ items().length }}</summary>
      <input type="search" [attr.aria-label]="'Rechercher dans ' + title()" placeholder="Nom ou identifiant"
        [value]="query()" (input)="query.set($any($event.target).value); limit.set(50)" />
      <label><input type="checkbox" [checked]="only()" (change)="only.set(!only())"> Sélection uniquement</label>
      <div class="scroll">
        @for (item of matches().slice(0, limit()); track item.key) {
          <label class="item">
            <input type="checkbox" [checked]="selected().has(item.key)" (change)="toggle(item.key)">
            {{ item.label }} <small>{{ item.key }}</small>
            @if (statuses().get(item.key); as status) { <span class="chip">{{ status }}</span> }
          </label>
        } @empty { <p>Aucun résultat.</p> }
        @if (matches().length > limit()) {
          <button type="button" class="ghost" (click)="limit.set(limit() + 50)">Afficher la suite · {{ matches().length }} résultats</button>
        }
      </div>
    </details>
  `,
  styles: [`
    details { margin:12px 0 }
    summary { cursor:pointer; font-weight:700; padding:6px 0 }
    .item { display:block; padding:6px 0; overflow-wrap:anywhere; border-bottom:1px solid var(--line) }
    .scroll { max-height:310px; overflow:auto }
    small { color:var(--muted) }
  `],
})
export class ArchiPicker {
  readonly title = input.required<string>();
  readonly items = input.required<{key: string; label: string; refs?: string}[]>();
  readonly statuses = input.required<Map<string, string>>();
  readonly ids = model.required<string[]>();
  readonly query = signal('');
  readonly only = signal(false);
  readonly limit = signal(50);
  readonly selected = computed(() => new Set(this.ids()));
  readonly matches = computed(() => {
    const q = this.query().trim().toLowerCase();
    return this.items().filter(i => (!this.only() || this.selected().has(i.key)) &&
      (!q || [i.label, i.key, i.refs].some(s => s?.toLowerCase().includes(q))));
  });

  toggle(key: string) {
    this.ids.update(ids => this.selected().has(key) ? ids.filter(k => k !== key) : [...ids, key]);
  }
}
