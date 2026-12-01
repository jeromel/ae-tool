import { Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api, ApiError } from '../api';
import { type PlanResult, candidateLabel, lineFor, planInput, stateMark } from '../step-form';

/**
 * « Nouveau processus » (lot 3, tranche 1a) : un nom, la capacité au choix, puis la vue en couloirs vide, où l'on ajoute
 * les étapes avec le tiroir. Le nom et la capacité passent par le plan de création : reconnus, nouveaux ou à choisir,
 * comme dans le tiroir. Pas de maquette : écran minimal, écart signalé à Camille.
 */
@Component({
  imports: [RouterLink],
  template: `
    <a routerLink="/chaines">← Chaînes et processus</a>
    <h1>Nouveau processus</h1>
    <p class="lead">Nommez le processus ; ses étapes s'ajoutent ensuite dans la vue en couloirs. Ce qui est créé entre « Proposé » et passe en validation.</p>
    <form class="card np" (submit)="$event.preventDefault(); create()">
      <label class="block"><span>Nom du processus @if (mark('processus', name()); as m) { <i class="chip" [class]="tone(m.tone)">{{ m.word }}</i> }</span>
        <input type="text" [value]="name()" (input)="name.set($any($event.target).value); simulate()" required autocomplete="off" /></label>
      <label class="block"><span>Capacité réalisée <small>(facultatif)</small> @if (mark('capacite', capability()); as m) { <i class="chip" [class]="tone(m.tone)">{{ m.word }}</i> }</span>
        <input type="text" [value]="capability()" list="np-caps" autocomplete="off"
          (input)="capability.set($any($event.target).value); complete($any($event.target).value); simulate()" />
        <datalist id="np-caps">@for (c of caps(); track c.id) { <option [value]="c.name"></option> }</datalist></label>
      @for (l of choose(); track l.key) {
        <label class="block"><span>Plusieurs objets s'appellent « {{ l.typed }} » : lequel ?</span>
          <select (change)="pick(l.key, $any($event.target).value)">
            <option value="">Lequel ?</option>
            @for (c of l.candidates; track c.id) { <option [value]="c.id">{{ candidateLabel(c) }}</option> }
            <option value="nouveau">Un nouveau « {{ l.typed }} »</option>
          </select></label>
      }
      @if (problems().length && name().trim()) { <ul class="np-problems" role="alert">@for (p of problems(); track p) { <li>{{ p }}</li> }</ul> }
      <div class="np-foot">
        <button type="submit" [disabled]="!ready() || saving()">Créer et ouvrir la vue en couloirs</button>
        <a routerLink="/chaines">Annuler</a>
      </div>
    </form>
  `,
  styles: `
    .np { max-width: 640px; }
    .np input { width: 100%; box-sizing: border-box; }
    .chip { font-style: normal; font-size: 12px; font-weight: 600; }
    .np-problems { color: var(--bad); padding-left: 1.2em; }
    .np-foot { display: flex; gap: 14px; align-items: center; }
  `,
})
export class ProcessNewPage {
  private api = inject(Api);
  private router = inject(Router);
  name = signal('');
  capability = signal('');
  choices = signal<Record<string, string>>({});
  result = signal<PlanResult | null>(null);
  error = signal<string[]>([]);
  saving = signal(false);
  caps = signal<{ id: string; name: string }[]>([]);
  private timer: ReturnType<typeof setTimeout> | undefined;

  candidateLabel = candidateLabel;
  choose = computed(() => (this.result()?.lines ?? []).filter((l) => l.state === 'a-choisir'));
  problems = computed(() => [...(this.result()?.problems ?? []), ...this.error()]);
  ready = computed(() => !!this.name().trim() && !!this.result() && this.result()!.problems.length === 0 && this.result()!.toChoose === 0);

  mark(field: string, typed: string) { const m = stateMark(lineFor(this.result(), field, typed)); return typed.trim() && m.word ? m : null; }
  tone(t: string): string { return 'chip ' + ({ ok: 'ok', new: 'info', choose: 'warn' } as Record<string, string>)[t]; }

  private body() { return planInput({ newProcessName: this.name(), capability: this.capability().trim() || undefined }, null, this.choices()); }

  complete(q: string) {
    if (!q.trim()) return;
    this.api.get(`/plan/completion?champ=capacite&q=${encodeURIComponent(q)}`).then((l) => this.caps.set(l)).catch(() => undefined);
  }

  pick(key: string, id: string) {
    this.choices.update((c) => { const n = { ...c }; if (id) n[key] = id; else delete n[key]; return n; });
    this.simulate();
  }

  simulate() {
    clearTimeout(this.timer);
    this.error.set([]);
    this.timer = setTimeout(() => {
      if (!this.name().trim()) { this.result.set(null); return; }
      this.api.post('/plan/simulation', this.body()).then((r) => this.result.set(r)).catch((e) => this.error.set([(e as Error).message]));
    }, 250);
  }

  async create() {
    if (!this.ready()) return;
    this.saving.set(true);
    try {
      const r: PlanResult = await this.api.post('/plan/application', this.body());
      this.router.navigate(['/processus', r.processId, 'couloirs'], { queryParams: { premiere: 1 } });
    } catch (e) {
      this.error.set(e instanceof ApiError && e.problems.length ? e.problems : [(e as Error).message]);
    } finally {
      this.saving.set(false);
    }
  }
}
