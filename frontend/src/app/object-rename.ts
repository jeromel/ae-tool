import { Component, afterNextRender, effect, inject, input, output, signal, untracked } from '@angular/core';
import { Api, ApiError } from './api';
import { type RenameResult, renameReach } from './step-form';

/**
 * EV-18 E4 (M3, maquette §4.3) : renommer un objet partout, depuis le menu ⋯ de l'étape. Ce qui est touché est dit **avant**
 * (étapes, processus) ; l'ancien nom devient un autre nom, que la reconnaissance retrouve ; « Défaire » remet le nom.
 */
@Component({
  selector: 'app-object-rename',
  host: { class: 'sd ln-rename no-print', role: 'region', '[attr.aria-label]': '"Renommer « " + name() + " » partout"' },
  template: `
    <header class="sd-head"><h2 class="sd-title">Renommer « {{ name() }} » partout</h2></header>
    <form (submit)="$event.preventDefault(); apply()">
      <label class="rn-f"><span>Nouveau nom</span>
        <input type="text" [value]="text()" (input)="typing($any($event.target).value)" autocomplete="off" /></label>
      @if (result(); as r) {
        @if (r.problems.length) { <p class="sd-problems" role="alert">{{ r.problems[0] }}</p> }
        @else { <p class="rn-reach">{{ reach(r) }}</p> }
      }
      <p class="rn-note">L'ancien nom devient un autre nom : la reconnaissance le retrouvera, et « Défaire » remet le nom.</p>
      @if (error()) { <p class="sd-problems" role="alert">{{ error() }}</p> }
      <div class="sd-foot">
        <button type="submit" [disabled]="!ready() || busy()">Renommer partout</button>
        <button type="button" class="ghost" (click)="closed.emit()">Annuler</button>
        <span class="sd-hint">Échap : annuler</span>
      </div>
    </form>
  `,
  styles: `
    :host { display: block; margin-top: calc(14px * var(--e, 1)); padding: 14px 18px; border: 1px solid var(--line); border-top: 4px solid var(--accent);
      border-radius: 12px; background: var(--card); font-size: 14px; }
    .sd-head { margin-bottom: 8px; }
    .sd-title { margin: 0; font-size: 18px; overflow-wrap: anywhere; }
    .rn-f { display: flex; flex-direction: column; gap: 4px; max-width: 560px; margin-bottom: 8px; }
    .rn-f span { font-weight: 700; }
    .rn-f input { width: 100%; box-sizing: border-box; }
    .rn-reach { margin: 0 0 6px; }
    .rn-note { margin: 0 0 10px; color: var(--muted); }
    .sd-foot { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
    .sd-problems { margin: 0 0 8px; color: var(--bad); }
    .sd-hint { color: var(--muted); }
  `,
})
export class ObjectRename {
  private api = inject(Api);
  objectId = input.required<string>();
  name = input.required<string>();
  renamed = output<string>();
  closed = output<void>();

  text = signal('');
  result = signal<RenameResult | null>(null);
  busy = signal(false);
  error = signal('');
  reach = renameReach;
  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    effect(() => { const n = this.name(); untracked(() => { this.text.set(n); this.simulate(); }); });
    afterNextRender(() => {
      const box = document.querySelector('app-object-rename input') as HTMLInputElement | null;
      box?.focus();
      box?.select();
    });
  }

  typing(v: string) { this.text.set(v); this.error.set(''); clearTimeout(this.timer); this.timer = setTimeout(() => this.simulate(), 200); }
  ready() { const r = this.result(); return !!r && r.problems.length === 0 && r.name === this.text().trim(); }

  private simulate() {
    const body = { objectId: this.objectId(), name: this.text() };
    this.api.post('/plan/renommage/simulation', body).then((r) => { if (r.name === this.text().trim()) this.result.set(r); }).catch((e) => this.error.set((e as Error).message));
  }

  async apply() {
    const r = this.result();
    if (!r || !this.ready()) return;
    this.busy.set(true);
    try {
      await this.api.post('/plan/renommage/application', { objectId: this.objectId(), name: this.text() });
      this.renamed.emit(`« ${r.oldName} » renommé en « ${r.name} »`);
    } catch (e) {
      this.error.set((e as ApiError).problems?.[0] ?? (e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
