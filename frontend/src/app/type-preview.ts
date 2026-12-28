import { Component, input } from '@angular/core';
import { glyphPath } from './glyphs';

/** Aperçu d'un type d'objet : sa forme, ses couleurs et son pictogramme, tels que le rendu des vues les combine. */
@Component({
  selector: 'app-type-preview',
  template: `
    <svg viewBox="0 0 40 28" [attr.width]="width()" [attr.height]="width() * 0.7" role="img" [attr.aria-label]="'Aperçu : ' + (visual()?.shape || 'rectangle')">
      @switch (visual()?.shape) {
        @case ('ellipse') { <ellipse cx="20" cy="14" rx="18" ry="12" [attr.fill]="fill()" [attr.stroke]="stroke()" stroke-width="1.5" /> }
        @case ('hexagone') { <polygon points="9,2 31,2 38,14 31,26 9,26 2,14" [attr.fill]="fill()" [attr.stroke]="stroke()" stroke-width="1.5" stroke-linejoin="round" /> }
        @case ('arrondi') { <rect x="2" y="2" width="36" height="24" rx="9" [attr.fill]="fill()" [attr.stroke]="stroke()" stroke-width="1.5" /> }
        @default { <rect x="2" y="2" width="36" height="24" rx="2" [attr.fill]="fill()" [attr.stroke]="stroke()" stroke-width="1.5" /> }
      }
      <path [attr.d]="path()" transform="translate(12 6)" fill="none" [attr.stroke]="visual()?.textColor || '#14262d'" stroke-width="1.2" stroke-linecap="round" stroke-linejoin="round" />
    </svg>
  `,
  styles: ':host { display: inline-flex; vertical-align: middle; } svg { display: block; }',
})
export class TypePreview {
  visual = input<any>();
  width = input(40);
  fill = () => this.visual()?.fill || '#f0f0f0';
  stroke = () => this.visual()?.stroke || '#5c5c5c';
  path = () => glyphPath(this.visual()?.icon);
}
