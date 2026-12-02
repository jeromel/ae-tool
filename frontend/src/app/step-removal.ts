import { Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { Api, ApiError } from './api';
import { type RemovalResult, removalReady, removalTitle } from './step-form';

/**
 * EV-18 E3 (M4) : retirer une étape. Le tiroir, sous la grille comme celui de l'étape, dit **avant** ce qui en dépend :
 * l'enchaînement recousu, la rupture du passage (question sans réponse cochée d'avance), les données que plus aucune étape
 * n'emploie, les acteurs et outils qui restent au référentiel. L'étape est archivée, pas effacée ; « Défaire » la remet.
 */
@Component({
  selector: 'app-step-removal',
  host: { class: 'sd ln-removal no-print', role: 'region', '[attr.aria-label]': 'title()' },
  template: `
    @if (result(); as r) {
      <header class="sd-head">
        <h2 class="sd-title">{{ title() }}</h2>
      </header>
      @if (r.problems.length) {
        <ul class="sd-problems" role="alert">@for (p of r.problems; track p) { <li>{{ p }}</li> }</ul>
      } @else {
        @if (r.effects.length) { <ul class="sr-effects">@for (e of r.effects; track e) { <li>{{ e }}</li> }</ul> }
        @if (r.question) {
          <fieldset class="sd-f sd-rupture"><legend><svg class="sr-bolt" viewBox="0 0 16 24" aria-hidden="true"><polygon points="8.8,0 1.6,13.2 7.2,13.2 4.8,24 14.4,9.6 8.8,9.6 12,0" /></svg> {{ r.question }}</legend>
            @for (o of r.options; track o.value) {
              <label><input type="radio" name="sr-rupture" [value]="o.value" [checked]="answer() === o.value" (change)="answer.set(o.value)" /> {{ o.label }}</label>
              <!-- Camille (rendu d'E3) : le titre de la rupture gardée ne change pas, dit en gris. -->
              @if (o.hint) { <p class="sr-hint">{{ o.hint }}</p> }
            }
          </fieldset>
        }
        <p class="sr-note">{{ r.shared ? 'L’étape reste au référentiel, dans l’autre processus.' : 'L’étape est archivée, pas effacée : elle reste au journal, et « Défaire » la remet.' }}</p>
      }
      @if (error()) { <p class="sd-problems" role="alert">{{ error() }}</p> }
      <div class="sd-foot">
        @if (!r.problems.length) {
          <button type="button" class="danger sr-go" [disabled]="!ready() || busy()" (click)="remove()">Retirer l'étape</button>
        }
        <button type="button" class="ghost" (click)="closed.emit()">Garder l'étape</button>
        <span class="sd-hint">Échap : garder</span>
      </div>
    } @else {
      <p class="sd-hint" aria-busy="true">Ce qui dépend de l'étape…</p>
    }
  `,
  styles: `
    :host { display: block; margin-top: calc(14px * var(--e, 1)); padding: 14px 18px; border: 1px solid var(--line); border-top: 4px solid var(--bad);
      border-radius: 12px; background: var(--card); font-size: 14px; }
    .sd-head { margin-bottom: 8px; }
    .sd-title { margin: 0; font-size: 18px; overflow-wrap: anywhere; }
    .sr-effects { margin: 0 0 10px; padding-left: 1.2em; }
    .sr-effects li { margin: 3px 0; }
    .sd-rupture { margin: 0 0 10px; padding: 6px 10px; border: 1px solid var(--line); border-radius: 8px; }
    /* T2 (Camille) : la question en couleur neutre, la rupture marquée par ↯ (R7 : le rouge n'accuse pas). */
    .sd-rupture legend { color: var(--ink); font-weight: 700; padding: 0 4px; }
    /* Camille (T2) : l'éclair dessiné, le glyphe ↯ manque à la police. */
    .sr-bolt { width: 11px; height: 16px; vertical-align: -2px; fill: var(--bad); }
    .sr-hint { margin: -2px 0 6px 24px; color: var(--muted); font-size: 13px; }
    .sd-rupture label { display: flex; gap: 6px; align-items: baseline; margin: 4px 0; }
    .sr-note { margin: 0 0 10px; color: var(--muted); }
    .sd-foot { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
    .sd-problems { margin: 0 0 10px; padding-left: 1.2em; color: var(--bad); }
    .sd-hint { color: var(--muted); }
    .danger { background: var(--bad); color: #fff; border-color: var(--bad); }
  `,
})
export class StepRemoval {
  private api = inject(Api);
  processId = input.required<string>();
  stepId = input.required<string>();
  /** Retirée : le libellé de ce que « Défaire » défera. */
  removed = output<string>();
  closed = output<void>();

  result = signal<RemovalResult | null>(null);
  answer = signal<string | null>(null);
  busy = signal(false);
  error = signal('');

  constructor() {
    effect(() => {
      const body = { processId: this.processId(), stepId: this.stepId() };
      untracked(() => {
        this.result.set(null);
        this.answer.set(null);
        this.error.set('');
        this.api.post('/plan/retrait/simulation', body).then((r) => this.result.set(r)).catch((e) => this.error.set((e as Error).message));
      });
    });
  }

  title() { const r = this.result(); return r?.stepName ? removalTitle(r) : 'Retirer l’étape'; }
  ready() { const r = this.result(); return !!r && removalReady(r, this.answer()); }

  async remove() {
    const r = this.result();
    if (!r || !this.ready()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await this.api.post('/plan/retrait/application', { processId: this.processId(), stepId: this.stepId(), rupture: this.answer() });
      this.removed.emit(`étape « ${r.stepName} » retirée`);
    } catch (e) {
      this.error.set((e as ApiError).problems?.[0] ?? (e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
