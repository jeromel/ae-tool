import { Component, computed, DestroyRef, effect, ElementRef, inject, input, output, signal, viewChild } from '@angular/core';
import { Api } from '../../api';
import { Unsaved } from '../../unsaved';
import type { Scenario } from './scenario';

/** Consigner la décision du comité sur un scénario proposé (042). */
@Component({
  selector: 'app-verdict-panel',
  styles: `
    :host { display: block; margin-top: 10px }
    section { display: grid; gap: 8px; padding: 12px 16px; background: var(--card); border: 1px solid var(--line); border-radius: 8px }
    .bar { display: flex; gap: 12px; align-items: center; flex-wrap: wrap } label.text { display: grid; gap: 2px } h4 { margin: 0 }
  `,
  template: `
    @if (!token()) { <button type="button" class="ghost" [disabled]="busy()" #opener (click)="open()">Consigner la décision du comité</button> }
    @else {
      <section aria-label="Décision du comité">
        <h4 #title tabindex="-1" style="outline: none">Que le comité a-t-il décidé pour « {{ scenario().name }} » ?</h4>
        <div class="bar" role="radiogroup" aria-label="Décision">
          @for (v of ['Retenu', 'Écarté']; track v) { <label><input type="radio" [name]="'verdict-' + scenario().id" [checked]="verdict() === v" (change)="verdict.set(v)" /> {{ v }}</label> }
        </div>
        <label class="text">Motif<input maxlength="1000" [value]="reason()" (input)="reason.set($any($event.target).value)" /></label>
        @if (reason().trim().length < 3) { <p class="muted small" style="margin:0">Motif : 3 caractères au minimum.</p> }
        <p class="muted small" style="margin:0">Ce motif est lu par tous ceux qui voient le projet, et il figure dans l'export de la vue Projet. Un scénario décidé ne se modifie plus.</p>
        <label><input type="checkbox" [checked]="attested()" (change)="attested.set($any($event.target).checked)" /> J'atteste que cette décision a été prise en comité.</label>
        @if (alone()) { <p class="muted small" style="margin:0">Vous avez aussi participé à la préparation de ce scénario. Le journal le dira.</p> }
        <div class="bar">
          <button type="button" [disabled]="busy() || !verdict() || reason().trim().length < 3 || !attested()" (click)="save()">Enregistrer la décision</button>
          <button type="button" class="ghost" (click)="close()">Fermer</button>
        </div>
      </section>
    }
    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
  `,
})
export class VerdictPanel {
  private api = inject(Api);
  scenario = input.required<Scenario>();
  saved = output<void>();
  private title = viewChild<ElementRef<HTMLElement>>('title');
  private opener = viewChild<ElementRef<HTMLElement>>('opener');
  token = signal('');
  alone = signal(false);
  verdict = signal('');
  reason = signal('');
  attested = signal(false);
  busy = signal(false);
  error = signal('');
  private unsaved = inject(Unsaved);
  private dirty = computed(() => !!this.token() && (!!this.verdict() || !!this.reason().trim()));

  constructor() {
    effect(() => this.unsaved.set(this, this.dirty()));
    inject(DestroyRef).onDestroy(() => this.unsaved.set(this, false));
  }

  private get path(): string { return `/scenarios/${encodeURIComponent(this.scenario().id)}/verdict`; }

  private async run(action: () => Promise<void>): Promise<void> {
    this.error.set(''); this.busy.set(true);
    try { await action(); } catch (e) {
      this.error.set((e as Error).message);
      if ((e as { status?: number }).status === 409) { this.token.set(''); this.saved.emit(); }
    } finally { this.busy.set(false); }
  }

  open(): Promise<void> {
    return this.run(async () => {
      const r = await this.api.get(this.path);
      this.verdict.set(''); this.reason.set(''); this.attested.set(false); this.alone.set(r.samePerson); this.token.set(r.token);
      setTimeout(() => this.title()?.nativeElement.focus());
    });
  }

  close(): void {
    if (this.dirty() && !confirm('Abandonner cette décision ? Votre saisie sera perdue.')) return;
    this.token.set(''); setTimeout(() => this.opener()?.nativeElement.focus());
  }

  save(): Promise<void> {
    return this.run(async () => {
      await this.api.post(this.path, { verdict: this.verdict(), reason: this.reason(), attested: this.attested(), token: this.token() });
      this.token.set('');
      this.saved.emit();
    });
  }
}
