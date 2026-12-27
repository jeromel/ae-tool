import { injectReturnFocus } from '../return-focus';
import { RetryNotice } from '../design-system/molecules/retry-notice';
import { PageHeading } from '../design-system/molecules/page-heading';
import { Component, computed, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../api';
import { ScopeNote } from '../scope-note';
import { Session } from '../session';

interface Project { id: string; name: string; status: string | null; diagrams: number; impacts: number; toQualify: number }
interface Pair {
  projectA: string; projectB: string;
  shared: {id: string; name: string; typeLabel: string}[];
  linked: [string, string][];
}

@Component({
  imports: [RetryNotice, PageHeading, RouterLink, ScopeNote],
  template: `
    <app-page-heading heading="Projets et adhérences" [summary]="ready() ? projects().length + (projects().length === 1 ? ' projet' : ' projets') : ''">
      Ouvrez un projet pour voir ses objectifs et ses impacts. Sélectionnez une case de la matrice pour comparer deux projets.
    </app-page-heading>
    <!-- Lecteur « métier » : le nombre ne change pas, c'est ce qu'il compte qui est nommé (Camille, 27/11, §2 ; décision 012). -->
    @if (session.business()) { <app-scope-note text="Impacts sur l'infrastructure non affichés pour votre accès." /> }
    @if (failed()) {
      <app-retry-notice message="Impossible de charger les projets et leurs adhérences." (retry)="load()" />
    } @else if (!ready()) {
      <p role="status">Chargement des projets…</p>
    } @else if (!projects().length) {
      <p class="note">Aucun projet visible dans ce périmètre.</p>
    } @else {
    <div class="project-grid">
    <div class="card flush">
      <div class="scroll project-list">
      <table aria-label="Liste des projets">
        <tr><th>Projet</th><th>Statut</th><th class="num">Vues</th><th class="num">{{ session.business() ? 'Impacts métier et applicatifs' : 'Objets impactés' }}</th><th class="num">À qualifier</th></tr>
        @for (p of projects(); track p.id) {
          <tr>
            <td><a [attr.data-project]="p.id" [routerLink]="['/projets', p.id, 'pilotage']">{{ p.name }}</a></td><td>{{ p.status }}</td>
            <td class="num">{{ p.diagrams }}</td><td class="num">{{ p.impacts }}</td>
            <td class="num">@if (p.toQualify) { <span class="chip warn">{{ p.toQualify }}</span> } @else { 0 }</td>
          </tr>
        }
      </table>
      </div>
    </div>
    <div class="card">
      <h2>Matrice des adhérences</h2>
      <p class="muted small">Objets partagés + paires d’objets reliés. Les impacts « Hors périmètre » sont exclus.</p>
      @if (pairs().length) {
      <div class="scroll matrix">
        <table>
          <tr><th></th>@for (p of withImpacts(); track p.id) { <th class="col"><div>{{ p.name }}</div></th> }</tr>
          @for (a of withImpacts(); track a.id) {
            <tr>
              <th class="rowh">{{ a.name }}</th>
              @for (b of withImpacts(); track b.id) {
                @if (pair(a.id, b.id); as x) {
                  <td class="cell" [class.r]="x.shared.length > 3" [class.v]="x.shared.length <= 3">
                    <button class="pair" type="button" (click)="compare(a.id, b.id)"
                      [attr.aria-pressed]="first() === a.id && second() === b.id"
                      [attr.aria-label]="'Comparer ' + a.name + ' et ' + b.name + ' · objets partagés : ' + x.shared.length + ', paires reliées : ' + x.linked.length">
                      {{ x.shared.length }}@if (x.linked.length) {+{{ x.linked.length }}}
                    </button>
                  </td>
                } @else { <td class="cell">{{ a.id === b.id ? '·' : '' }}</td> }
              }
            </tr>
          }
        </table>
      </div>
      } @else { <p class="muted">Aucune adhérence connue entre les projets visibles.</p> }
      @if (selected(); as s) {
        <div class="comparison" aria-live="polite">
          <b>{{ s.a.name }} ↔ {{ s.b.name }}</b>
          <div class="row" style="margin-top: 6px">
            <div style="flex: 1">
              <span class="muted">Objets partagés</span>
              @for (o of s.x.shared; track o.id) { <div><a [attr.data-shared]="o.id" [routerLink]="['/objets', o.id]">{{ o.name }}</a> <span class="muted small">{{ o.typeLabel }}</span></div> }
              @empty { <div class="muted">Aucun.</div> }
            </div>
            <div style="flex: 1">
              <span class="muted">Objets directement reliés</span>
              @for (l of s.x.linked; track $index) { <div>{{ l[0] }} ↔ {{ l[1] }}</div> } @empty { <div class="muted">Aucun.</div> }
            </div>
          </div>
        </div>
      }
    </div>
    </div>
    }
  `,
  styles: `
    .project-grid { display:grid; gap:var(--space); align-items:start; grid-template-columns:minmax(0, 1fr) }
    .project-grid > * { min-width:0 }
    .project-list { max-height:46dvh }
    .matrix { max-height:40dvh }
    .pair { color:inherit; width:100%; min-width:32px; min-height:32px; padding:3px; border:0; border-radius:4px; background:transparent }
    .pair:hover, .pair[aria-pressed=true] { box-shadow:inset 0 0 0 2px currentColor }
    .pair:focus-visible { outline-offset:-3px }
    .comparison { margin-top:12px; padding-top:10px; border-top:1px solid var(--line); max-height:27dvh; overflow:auto }
    .comparison .row > div { min-width:180px; overflow-wrap:anywhere }
    @media screen and (min-width:1450px) {
      .project-grid { grid-template-columns:minmax(0, 1.1fr) minmax(0, 1fr) }
      .project-list { max-height:calc(100dvh - 220px) }
    }
    @media print { .project-list, .matrix, .comparison { max-height:none; overflow:visible } }
  `,
})
export class ProjectsPage {
  private api = inject(Api);
  private restoreFocus = injectReturnFocus();
  private router = inject(Router);
  projects = signal<Project[]>([]);
  pairs = signal<Pair[]>([]);
  first = input<string>();
  second = input<string>();
  ready = signal(false);
  failed = signal(false);
  selected = computed(() => {
    const a = this.withImpacts().find(p => p.id === this.first());
    const b = this.withImpacts().find(p => p.id === this.second());
    const x = a && b && this.pair(a.id, b.id);
    return a && b && x ? {a, b, x} : null;
  });
  readonly session = inject(Session);
  withImpacts = computed(() => this.projects().filter((p) => p.impacts > 0));

  constructor() { void this.load(); }

  async load(): Promise<void> {
    this.failed.set(false);
    try {
      const [projects, matrix] = await Promise.all([this.api.get<Project[]>('/projects'), this.api.get<{pairs: Pair[]}>('/projects/adherences')]);
      this.projects.set(projects);
      this.pairs.set(matrix.pairs);
      this.ready.set(true);
      this.restoreFocus({objets: 'data-shared', projets: 'data-project'});
    } catch { this.failed.set(true); }
  }

  pair(a: string, b: string): Pair | undefined {
    return this.pairs().find((p) => (p.projectA === a && p.projectB === b) || (p.projectA === b && p.projectB === a));
  }

  compare(first: string, second: string): void {
    this.router.navigate([], {queryParams: {first, second}, queryParamsHandling: 'merge', replaceUrl: true});
  }
}
