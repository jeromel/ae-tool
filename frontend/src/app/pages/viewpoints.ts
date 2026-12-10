import { Component, inject, signal } from '@angular/core';
import { Api } from '../api';
import { appUrl } from '../app-url';

interface Viewpoint { key: string; label: string; for: string; questions: string; restricted: boolean; pages: string[]; }
interface Choice { pointsDeVue: Viewpoint[]; organisations: { id: string; name: string }[]; }

/**
 * Points de vue (029, lot 3, sans écran de composition) : les cinq de base, fournis tout faits. Une vue se choisit ici,
 * pour l'aperçu : un point de vue et un périmètre, « tout » ou « ce dont O est responsable ». Rien n'est enregistré.
 */
@Component({
  template: `
    <div class="card">
      <h2>Voir comme un lecteur</h2>
      <p class="small" style="margin-top: 0">Choisissez un point de vue et un périmètre. Votre session bascule sur cette vue : le menu, les pages et les données sont ceux qu'un lecteur recevrait, en lecture seule, jusqu'à ce que vous quittiez l'aperçu. Aucun compte n'est créé.</p>
      @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
      @if (choice(); as c) {
        <div class="form">
          <label>Point de vue
            <select [value]="viewpoint()" (change)="viewpoint.set($any($event.target).value)">
              @for (v of c.pointsDeVue; track v.key) { <option [value]="v.key" [selected]="v.key === viewpoint()">{{ v.label }} ({{ v.for }})</option> }
            </select>
          </label>
          <label>Périmètre
            <select (change)="organisation.set($any($event.target).value)">
              <option value="" [selected]="!organisation()">Tout le référentiel</option>
              @for (o of c.organisations; track o.id) { <option [value]="o.id" [selected]="o.id === organisation()">Ce dont {{ o.name }} est responsable</option> }
            </select>
          </label>
        </div>
        @if (!c.organisations.length) {
          <p class="muted small">Aucune organisation dans le référentiel : seul « Tout le référentiel » est proposé. Une organisation est un objet de type Acteur.</p>
        }
        @if (selected(); as v) {
          <p class="small"><b>{{ v.label }}</b> : {{ v.questions }}@if (v.restricted) { <span class="chip warn" style="margin-left: 6px">diffusion restreinte</span> }</p>
        }
        <div class="tools"><button type="button" [disabled]="busy()" (click)="start()">Voir comme un lecteur</button></div>
      }
    </div>
  `,
  styles: `
    .form { display: flex; gap: 16px; flex-wrap: wrap; }
    .form label { display: flex; flex-direction: column; gap: 4px; min-width: 280px; }
  `,
})
export class ViewpointsPage {
  private api = inject(Api);
  choice = signal<Choice | null>(null);
  viewpoint = signal('metier');
  organisation = signal('');
  busy = signal(false);
  error = signal('');

  constructor() {
    this.api.get<Choice>('/apercu/choix').then((c) => this.choice.set(c), (e) => this.error.set((e as Error).message));
  }

  selected(): Viewpoint | undefined {
    return this.choice()?.pointsDeVue.find((v) => v.key === this.viewpoint());
  }

  async start(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await this.api.post('/apercu', { pointDeVue: this.viewpoint(), organisation: this.organisation() || null });
      // Rechargement complet : chaque écran relit ses données à la vue, et le menu se restreint.
      location.assign(appUrl('/' + (this.selected()?.pages[0] ?? '')));
    } catch (e) {
      this.error.set((e as Error).message);
      this.busy.set(false);
    }
  }
}
