import { Component, input, output } from '@angular/core';
import { GLYPH_KEYS, glyphPath } from './glyphs';

@Component({
  selector: 'app-glyph-picker',
  styles: [`
    :host {display:flex;flex-wrap:wrap;gap:4px;grid-column:1/-1}
    button {padding:5px;display:inline-flex;align-items:center;gap:5px}
    button[aria-pressed=true] {outline:2px solid currentColor}
  `],
  template: `
    <button class="ghost" type="button" [attr.aria-pressed]="!icon()" (click)="pick.emit(null)">Par défaut</button>
    @for (key of keys; track key) {
      <button class="ghost" type="button" [attr.aria-pressed]="icon() === key" [title]="labels[key] ?? key"
        [attr.aria-label]="labels[key] ?? key" (click)="pick.emit(key)">
        <svg width="21" height="21" viewBox="0 0 16 16" aria-hidden="true">
          <path [attr.d]="path(key)" stroke="currentColor" fill="none" stroke-width="1.2" stroke-linejoin="round"/>
        </svg>
        @if (labels[key] || icon() === key) { {{ labels[key] ?? key }} }
      </button>
    }
  `,
})
export class GlyphPicker {
  readonly icon = input<string | null>();
  readonly pick = output<string | null>();
  readonly keys = GLYPH_KEYS;
  readonly path = glyphPath;
  readonly labels: Record<string, string> = {
    application: 'Application', bdd: 'Base de données', objet: 'Objet métier', donnee: 'Donnée', noeud: 'Serveur',
  };
}
