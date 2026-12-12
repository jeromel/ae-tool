import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from './api';
import { appUrl } from './app-url';
import { Session } from './session';

interface Retained { id: string; name: string; criterion: string; }
interface Perimeter {
  organisation: { id: string; name: string };
  organisations: Retained[]; processes: Retained[]; steps: Retained[]; applications: Retained[]; data: Retained[];
  noProcessHasOwner: boolean; disparue: boolean;
}

/**
 * En tête de chaque page pendant un aperçu (029, sortie A) : un bandeau permanent qu'on ne peut pas oublier (revue de
 * Colbert, 10/12), puis ce que comprend le périmètre, liste par liste. Chaque nombre ouvre sa liste, avec le critère
 * qui a retenu chaque objet (029 §6, point 4). Une absence se dit : « 0 processus » porte sa raison.
 */
@Component({
  selector: 'app-view-banner',
  imports: [RouterLink],
  template: `
    @if (session.apercu(); as a) {
      <div class="preview" role="status">
        @if (session.statique(); as st) {
          <span>Vue <b>{{ a.pointDeVue.label }}</b>@if (perimeter(); as p) { · ce dont <b>{{ p.organisation.name }}</b> est responsable} @else if (a.projetNom) { · le projet <b>{{ a.projetNom }}</b>} @else { · tout le référentiel}.
            Exportée le {{ st.date }}, en lecture seule : ce dossier ne se met pas à jour.</span>
          @if (a.pointDeVue.restricted) { <span class="chip warn">diffusion restreinte</span> }
        } @else {
          <span>Aperçu : <b>{{ a.pointDeVue.label }}</b>@if (perimeter(); as p) { · ce dont <b>{{ p.organisation.name }}</b> est responsable} @else if (a.projetNom) { · le projet <b>{{ a.projetNom }}</b>} @else { · tout le référentiel}.
            Vous voyez ce que verrait un lecteur, en lecture seule.</span>
          @if (a.pointDeVue.restricted) { <span class="chip warn">diffusion restreinte</span> }
          <button type="button" class="ghost" (click)="exportZip()" [disabled]="busy()">Exporter en dossier zippé</button>
          <button type="button" (click)="quit()" [disabled]="busy()">Quitter l'aperçu</button>
        }
      </div>
      @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
      @if (perimeter(); as p) {
        <div class="perimeter">
          @if (p.disparue) {
            <p>L'organisation de ce périmètre n'existe plus dans le référentiel : la vue est vide.</p>
          } @else {
            <p>Comprend ce dont <b>{{ p.organisation.name }}</b> est responsable :
              @for (l of lists(p); track l.key; let last = $last) {
                <button type="button" class="link" [attr.aria-expanded]="open() === l.key" (click)="toggle(l.key)">{{ l.items.length }} {{ l.items.length > 1 ? l.plural : l.label }}</button>@if (l.key === 'processes' && p.noProcessHasOwner) {<span class="muted"> (aucun processus n'a de responsable dans le référentiel)</span>}@if (!last) {, }
              }.
            </p>
            @for (l of lists(p); track l.key) {
              @if (open() === l.key) {
                @if (l.items.length) {
                  <table class="small">
                    @for (i of l.items; track i.id) { <tr><td><a [routerLink]="['/objets', i.id]">{{ i.name }}</a></td><td class="muted">{{ i.criterion }}</td></tr> }
                  </table>
                } @else { <p class="muted small">Aucun objet retenu par ce critère.</p> }
              }
            }
          }
        </div>
      }
    }
  `,
  styles: `
    .preview { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; padding: 8px 14px; margin: 0 0 12px;
      border: 2px solid var(--accent); border-radius: 8px; background: var(--accent-soft); }
    .preview span:first-child { flex: 1; }
    .perimeter { padding: 6px 14px; margin: 0 0 14px; border: 1px solid var(--line); border-radius: 8px; background: var(--card); }
    .perimeter p { margin: 4px 0; }
    .perimeter table { margin: 6px 0; }
    .perimeter button.link { background: none; border: 0; padding: 0; color: var(--accent); font: inherit; text-decoration: underline; cursor: pointer; }
  `,
})
export class ViewBanner {
  session = inject(Session);
  private api = inject(Api);
  perimeter = signal<Perimeter | null>(null);
  open = signal('');
  busy = signal(false);
  error = signal('');

  constructor() {
    if (this.session.apercu()?.organisation)
      this.api.get<{ perimetre: Perimeter | null; horsVue?: string[] } | null>('/vue').then((v) => {
        this.perimeter.set(v?.perimetre ?? null);
        this.session.horsVue.set(v?.horsVue ?? []);
      });
  }

  lists(p: Perimeter): { key: string; label: string; plural: string; items: Retained[] }[] {
    return [
      { key: 'processes', label: 'processus', plural: 'processus', items: p.processes },
      { key: 'steps', label: 'étape', plural: 'étapes', items: p.steps },
      { key: 'applications', label: 'application', plural: 'applications', items: p.applications },
      { key: 'data', label: 'donnée', plural: 'données', items: p.data },
      { key: 'organisations', label: 'organisation', plural: 'organisations', items: p.organisations },
    ];
  }

  toggle(key: string): void {
    this.open.update((o) => (o === key ? '' : key));
  }

  /** Sortie B : la même vue, en dossier zippé, téléchargé par le navigateur (rien ne s'écrit sur le serveur). */
  async exportZip(): Promise<void> {
    const a = this.session.apercu();
    if (!a) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const file = await this.api.postForFile('/apercu/export', { pointDeVue: a.pointDeVue.key, organisation: a.organisation, projet: a.projet ?? null });
      const link = document.createElement('a');
      link.href = URL.createObjectURL(file);
      link.download = file.name;
      link.click();
      URL.revokeObjectURL(link.href);
    } catch (e) {
      this.error.set((e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }

  async quit(): Promise<void> {
    this.busy.set(true);
    await this.api.delete('/apercu');
    location.assign(appUrl('/points-de-vue'));
  }
}
