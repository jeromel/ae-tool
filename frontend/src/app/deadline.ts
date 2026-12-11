import { Component, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from './api';
import { frDay } from './access-model';
import { deadlineText } from './deadline-text';

interface SocleLine { id: string; name: string; type: string; date: string | null; state: string }
interface DeadlineView { application: boolean; state: string | null; date: string | null; path: SocleLine[] | null }

/**
 * EV-22 : l'échéance d'une application sur sa fiche. Au « tout », le chemin par ses socles (B1) ; dans une vue, l'état et la
 * date seuls. ⚠ pour « hors support » seulement ; « inconnue » en gris, jamais présentée comme saine (B5).
 */
@Component({
  selector: 'app-deadline',
  imports: [RouterLink],
  template: `
    @if (view(); as v) {
      @if (v.application && v.state) {
        <section class="deadline" aria-labelledby="echeance-titre">
          <h3 id="echeance-titre">Échéance des socles</h3>
          <p [class]="tone(v.state)">
            @if (v.state === 'hors support') { <svg class="warn-icon" viewBox="0 0 16 16" width="13" height="13" aria-hidden="true"><path d="M8 1.5L15 14H1z" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round"/><path d="M8 6v4M8 11.6v.4" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg> }
            {{ text(v.state, v.date) }}
          </p>
          @if (v.path) {
            @if (v.path.length === 0) { <p class="muted small">aucun socle relié</p> }
            @else {
              <ul class="small">
                @for (l of v.path; track l.id) {
                  <li><a [routerLink]="['/objets', l.id]">{{ l.name }}</a><span class="muted"> · {{ l.type }} · {{ l.date ? day(l.date) : 'sans date' }} · {{ l.state }}</span></li>
                }
              </ul>
            }
          }
        </section>
      }
    }
  `,
  styles: [`
    .deadline { margin: 8px 0 12px; }
    .deadline h3 { font-size: 14px; margin: 0 0 4px; }
    .deadline p { margin: 0 0 4px; display: flex; gap: 6px; align-items: center; }
    .deadline ul { margin: 0; padding-left: 18px; }
    .out { color: #b91c1c; } .soon { color: #b45309; } .unknown { color: var(--muted, #666); }
  `],
})
export class Deadline {
  private api = inject(Api);
  objectId = input.required<string>();
  view = signal<DeadlineView | null>(null);

  constructor() { effect(() => { this.load(this.objectId()); }); }

  async load(id: string): Promise<void> {
    try { this.view.set(await this.api.get<DeadlineView>(`/objects/${id}/echeance`)); } catch { this.view.set(null); }
  }

  text(state: string, date: string | null): string { return deadlineText(state, date); }
  day(iso: string): string { return frDay(iso); }
  tone(state: string): string { return state === 'hors support' ? 'out' : state === 'dans 12 mois' ? 'soon' : state === 'échéance inconnue' ? 'unknown' : ''; }
}
