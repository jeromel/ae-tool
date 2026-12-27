import { Component, input } from '@angular/core';

/** Titre, question de lecture et indicateur du périmètre visible. */
@Component({
  selector: 'app-page-heading',
  template: `
    <header>
      <h1>{{ heading() }}</h1>
      @if (summary()) { <span class="chip info" role="status">{{ summary() }}</span> }
    </header>
    <p class="lead"><ng-content /></p>
  `,
  styles: `
    header { display:flex; align-items:center; gap:4px 14px; flex-wrap:wrap }
    .lead { max-width:100ch }
  `
})
export class PageHeading {
  heading = input.required<string>();
  summary = input('');
}
