import { Component, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../api';

/**
 * 031a : la page d'un projet, en brut. Les données de P1 à P6, en texte, pour la recette du modèle ; 031b la dessine
 * (maquette de Camille), avec la cartographie par couche et l'impression A3.
 */
@Component({
  imports: [RouterLink],
  template: `
    <a [routerLink]="['/projets', id()]">← Fiche du projet</a>
    @if (error()) { <p class="error">{{ error() }}</p> }
    @if (page(); as p) {
      <h1>{{ p.project.name }}</h1>
      <p class="muted">Page brute (031a) : les données de la vue projet, avant leur mise en page.</p>
      <section class="card">
        <h2>P1</h2>
        <p>{{ p.project.code ?? '—' }} · {{ p.project.status ?? '—' }}</p>
        @if (p.project.documentation) { <p>{{ p.project.documentation }}</p> }
        <p><b>{{ p.project.retained }}</b></p>
      </section>
      <section class="card">
        <h2>P2 · Scénarios</h2>
        <ul>
          @for (s of p.scenarios; track s.id) {
            <li>
              <b>{{ s.name }}</b> · {{ s.status }}@if (s.role) { {{ ' ' + s.role }} }
              @if (s.until) { , jusqu'à « {{ s.until.stepName }} »@if (s.until.date) { ({{ day(s.until.date) }}) } }
              @if (s.motif) { <div class="muted">Motif : {{ s.motif }}</div> }
              @if (s.touchedNames.length) { <div class="muted">Touchait : {{ s.touchedNames.join(', ') }}</div> }
            </li>
          }
        </ul>
      </section>
      <section class="card">
        <h2>P3 · Jalons</h2>
        <ul>
          @for (m of p.milestones; track m.stepId) {
            <li>{{ m.stepName }} · {{ m.scenarioName }} · {{ m.date ? day(m.date) : 'sans date' }}@if (m.afterLabel) { {{ ' · ' + m.afterLabel }} }</li>
          }
        </ul>
        @for (i of p.dateIssues; track $index) { <p class="warn">{{ i.message }}</p> }
      </section>
      <section class="card">
        <h2>P4 · Éléments par jalon</h2>
        @for (st of p.states; track st.stepId) {
          <h3>{{ st.stepName }} ({{ st.items.length }} éléments)</h3>
          <p class="muted small">Changements par couche : @for (e of entries(st.changesByLayer); track e[0]) { {{ e[0] }} ({{ e[1] }}) }</p>
          <ul class="small">
            @for (it of st.items; track it.id) {
              @if (it.mark || it.touched) { <li>{{ sign(it.mark) }} {{ it.name || it.typeKey }} · {{ it.layer }}@if (it.zone) { {{ ' · ' + it.zone }} }</li> }
            }
          </ul>
        }
      </section>
      <section class="card">
        <h2>P5 · Changements ({{ p.changes.length }})</h2>
        <ul>@for (c of p.changes; track c.changeId) { <li>{{ c.sign }} {{ c.element }} · {{ c.stepName }} · {{ c.scenarioName }}</li> }</ul>
      </section>
      <section class="card">
        <h2>P6 · Points d'attention ({{ p.attention.length }})</h2>
        <ul>@for (a of p.attention; track $index) { <li><b>{{ a.code }}</b> · {{ stepName(a.stepId) }} · {{ a.message }}</li> }</ul>
      </section>
    }
  `,
})
export class ProjectPageRaw {
  private api = inject(Api);
  id = input.required<string>();
  page = signal<any>(null);
  error = signal('');

  constructor() {
    effect(() => {
      const id = this.id();
      this.api.get<any>(`/projects/${encodeURIComponent(id)}/page`).then((p) => this.page.set(p))
        .catch((e) => this.error.set(e?.error?.error ?? 'Page du projet indisponible.'));
    });
  }

  day(iso: string): string { const [y, m, d] = iso.split('-'); return `${d}/${m}/${y}`; }
  sign(mark: string | null): string { return mark === 'ajouté' ? '+' : mark === 'retiré' ? '−' : mark === 'modifié' ? '~' : '·'; }
  entries(o: Record<string, number>): [string, number][] { return Object.entries(o ?? {}); }
  stepName(id: string): string { return this.page()?.milestones.find((m: any) => m.stepId === id)?.stepName ?? id; }
}
