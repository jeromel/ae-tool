import { Component, computed, input } from '@angular/core';

const paths: Record<string, string> = {
  ApplicationComponent: 'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
  Node: 'M3 3h18v7H3z M3 14h18v7H3z M6 6h2 M6 17h2',
  Flow: 'M3 7h17l-4-4 M20 17H3l4 4',
  Relationship: 'M8 12h8 M10 7H7a5 5 0 0 0 0 10h3 M14 7h3a5 5 0 0 1 0 10h-3',
  Path: 'M2 5h5v5H2z M17 14h5v5h-5z M7 7h5v10h5',
  DataObject: 'M4 3h11l5 5v13H4z M14 3v6h6 M8 13h8 M8 17h8',
};

@Component({
  selector: 'app-element-type',
  template: `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor"
    stroke-width="1.8" stroke-linejoin="round" aria-hidden="true"><path [attr.d]="path()" /></svg>{{ label() || 'Type inconnu' }}`,
  styles: [`:host {display:inline-flex; align-items:center; gap:5px; font-size:.86em; color:var(--accent-fort); font-weight:650} svg {flex:none}`],
})
export class ElementType {
  label = input<string | null>();
  concept = input<string | null>();
  path = computed(() => paths[this.concept() ?? ''] ?? 'M3 4h18v16H3z M7 9h10 M7 14h7');
}
