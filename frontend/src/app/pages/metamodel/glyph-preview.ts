import { Component, input } from '@angular/core';
/** Aperçu du trait et de la tête d'un type de relation. Les têtes « losange » et « point » s'écrivent côté source. */
@Component({
  selector: 'app-line-preview',
  template: `
    <svg viewBox="0 0 84 16" [attr.width]="width()" [attr.height]="width() * 0.19" role="img" [attr.aria-label]="'Aperçu : trait ' + line() + ', tête ' + head()">
      <line [attr.x1]="start()" y1="8" [attr.x2]="end()" y2="8" stroke="currentColor" stroke-width="1.6" [attr.stroke-dasharray]="dash()" />
      @switch (head()) {
        @case ('fleche') { <path d="M70,3 L80,8 L70,13 z" fill="currentColor" /> }
        @case ('ouverte') { <path d="M70,3 L80,8 L70,13" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" /> }
        @case ('triangle') { <path d="M68,3 L80,8 L68,13 z" fill="#fff" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round" /> }
        @case ('losange') { <path d="M4,8 L10,4 L16,8 L10,12 z" fill="currentColor" /> }
        @case ('losange-creux') { <path d="M4,8 L10,4 L16,8 L10,12 z" fill="#fff" stroke="currentColor" stroke-width="1.4" stroke-linejoin="round" /> }
        @case ('point') { <circle cx="7" cy="8" r="3.2" fill="currentColor" /> }
      }
    </svg>
  `,
  styles: ':host { display: inline-flex; vertical-align: middle; color: var(--ink); } svg { display: block; }',
})
export class LinePreview {
  line = input<string | null | undefined>('plein');
  head = input<string | null | undefined>('aucune');
  width = input(84);
  dash = () => (this.line() === 'tirets' ? '7 4' : this.line() === 'pointillés' ? '2 4' : null);
  start = () => (this.head() === 'losange' || this.head() === 'losange-creux' ? 16 : this.head() === 'point' ? 10 : 4);
  end = () => (['fleche', 'ouverte', 'triangle'].includes(this.head() ?? '') ? 70 : 80);
}
