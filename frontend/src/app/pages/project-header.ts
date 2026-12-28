import { CmdbExport } from '../features/cmdb-export/assistant';
import { Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../api';
import { Session } from '../session';

const labels = new Map([
  ['project.id', 'Identifiant du projet'],
  ['project.status', 'Statut'],
  ['wp.type', 'Type de lot'],
]);

@Component({
  selector: 'app-project-header',
  imports: [CmdbExport, RouterLink],
  template: `
    @if (!session.statique() && session.shows('projets')) { <a class="no-print" routerLink="/projets">← Projets</a> }
    <div class="title">
      <h1>{{ name() }}</h1>
      <div class="actions no-print"><ng-content /></div>
    </div>
    @if (!session.statique() && session.shows('projets')) {
      <nav class="no-print" aria-label="Projet">
        <a [routerLink]="['/projets', id(), 'pilotage']" [attr.aria-current]="active() === 'pilotage' ? 'page' : null">Objectif et impacts</a>
        @if (!session.business() && !api.etat) {
          <a [routerLink]="['/projets', id(), 'pilotage']" [queryParams]="{vue:'etude'}" [attr.aria-current]="active() === 'etude' ? 'page' : null">Choix et calendrier</a>
        }
        <a [routerLink]="['/projets', id()]" [attr.aria-current]="active() === 'dossier' ? 'page' : null">Dossier et impacts</a>
        @if (!session.business() && !api.etat) {
          <a [routerLink]="['/projets', id(), 'page']" [attr.aria-current]="active() === 'page' ? 'page' : null">Architecture par jalon</a>
          @if (session.can("contributeur") && !session.apercu()) { <a [routerLink]="['/projets', id(), 'avis']" [attr.aria-current]="active() === 'avis' ? 'page' : null">Avis</a> }
        }
        <a [routerLink]="['/objets', id()]" [attr.aria-current]="active() === 'fiche' ? 'page' : null">Fiche</a>
      </nav>
    }
    @if (active() !== "avis") { <app-cmdb-export [project]="id()" /> }
    @if (properties().length || owner() !== undefined) {
      <div class="properties">
        @if (owner() !== undefined) { <span>Pilote du projet · {{ owner() || 'À désigner' }}</span> }
        @for (p of properties(); track $index) { <span>{{ labels.get(p.label) ?? p.label }} · {{ p.value }}</span> }
      </div>
    }
  `,
  styles: [`
    .title,.actions,nav,.properties { display:flex; flex-wrap:wrap; align-items:center; gap:8px }
    .title { justify-content:space-between; margin:6px 0 }
    h1 { margin:0; overflow-wrap:anywhere; font-size:1.55rem }
    nav { border-bottom:1px solid var(--line); margin-bottom:10px; gap:0 }
    nav a { padding:8px 12px; text-decoration:none; border-bottom:3px solid transparent }
    nav a:hover { background:var(--accent-soft) }
    nav [aria-current] { border-color:var(--accent); color:var(--ink); font-weight:700 }
    .properties { font-size:.9rem; gap:4px 18px; margin-bottom:10px; color:var(--muted) }
    @media print { .no-print { display:none } h1 { font-size:1.2rem } }
  `],
})
export class ProjectHeader {
  readonly session = inject(Session);
  readonly api = inject(Api);
  readonly id = input.required<string>();
  readonly name = input.required<string>();
  readonly active = input.required<'etude' | 'pilotage' | 'dossier' | 'page' | 'fiche' | 'avis'>();
  readonly owner = input<string | null>();
  readonly properties = input<{ label: string; value: string }[]>([]);
  readonly labels = labels;
}
