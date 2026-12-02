import { Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api, ApiError } from '../api';
import { type PlanResult, candidateLabel, lineFor, planInput, stateMark } from '../step-form';

/**
 * « Nouveau processus » (lot 3, tranche 1a) : un nom, la capacité au choix, puis la vue en couloirs vide, où l'on ajoute
 * les étapes avec le tiroir. Le nom et la capacité passent par le plan de création : reconnus, nouveaux ou à choisir,
 * comme dans le tiroir. Tranche 1b : une liste collée crée aussi les phases et les étapes. Pas de maquette : écran minimal, écart signalé à Camille.
 */
@Component({
  imports: [RouterLink],
  template: `
    <a routerLink="/chaines">← Chaînes et processus</a>
    <h1>Nouveau processus</h1>
    <p class="lead">Nommez le processus ; collez ses étapes ici, ou ajoutez-les ensuite une à une dans la vue en couloirs. Ce qui est créé entre « Proposé » et passe en validation.</p>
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
      <!-- Tranche 1b : coller une liste ; « # Phase » ouvre une phase, chaque ligne suivante est une étape. -->
      <label class="block"><span>Étapes <small>(facultatif : collez une liste ; une ligne « # Phase » ouvre une phase, chaque ligne suivante est une étape)</small></span>
        <textarea rows="11" [value]="list()" (input)="list.set($any($event.target).value); simulate()"
          placeholder="# Réception&#10;Recevoir la demande&#10;Contrôler les pièces&#10;# Instruction&#10;Instruire"></textarea></label>
      @if (preview().length) {
        <div class="np-preview" aria-live="polite"><b>{{ count() }} étape{{ count() > 1 ? 's' : '' }} à créer</b>
          @for (p of preview(); track $index) {
            @if (p.name) { <p class="np-phase">{{ p.name }}</p> }
            <ol [attr.start]="p.start">@for (s of p.steps; track $index) { <li>{{ s }}</li> }</ol>
          }
        </div>
      }
      @if (problems().length && name().trim()) { <ul class="np-problems" role="alert">@for (p of problems(); track p) { <li>{{ p }}</li> }</ul> }
      <div class="np-foot">
        <button type="submit" [disabled]="!ready() || saving()">{{ list().trim() ? 'Créer le processus et ses étapes' : 'Créer et ouvrir la vue en couloirs' }}</button>
        <a routerLink="/chaines">Annuler</a>
      </div>
    </form>
  `,
  styles: `
    .np { max-width: 640px; }
    .np input, .np textarea { width: 100%; box-sizing: border-box; }
    .np textarea { font: inherit; }
    .np-preview { border-left: 3px solid var(--accent); padding: 4px 12px; margin: 8px 0 14px; }
    .np-preview ol { margin: 2px 0 6px; }
    .np-phase { margin: 6px 0 0; font-weight: 700; }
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
  list = signal('');
  phases = signal<{ name: string | null; steps: string[] }[]>([]);
  count = signal(0);
  /** Aperçu numéroté d'un bout à l'autre, comme la vue en couloirs. */
  preview = computed(() => { let n = 1; return this.phases().map((p) => { const start = n; n += p.steps.length; return { ...p, start }; }); });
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
  private pasted() { return { newProcessName: this.name(), capability: this.capability().trim() || undefined, text: this.list(), choices: this.choices() }; }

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
      if (!this.name().trim()) { this.result.set(null); this.phases.set([]); this.count.set(0); return; }
      if (this.list().trim()) {
        this.api.post('/plan/collage/simulation', this.pasted())
          .then((r) => { this.result.set(r.plan); this.phases.set(r.phases); this.count.set(r.stepCount); })
          .catch((e) => this.error.set([(e as Error).message]));
        return;
      }
      this.phases.set([]); this.count.set(0);
      this.api.post('/plan/simulation', this.body()).then((r) => this.result.set(r)).catch((e) => this.error.set([(e as Error).message]));
    }, 250);
  }

  async create() {
    if (!this.ready()) return;
    this.saving.set(true);
    try {
      if (this.list().trim()) {
        const r: { plan: PlanResult } = await this.api.post('/plan/collage/application', this.pasted());
        this.router.navigate(['/processus', r.plan.processId, 'couloirs'], { queryParams: { modifier: 1 } });
        return;
      }
      const r: PlanResult = await this.api.post('/plan/application', this.body());
      this.router.navigate(['/processus', r.processId, 'couloirs'], { queryParams: { premiere: 1 } });
    } catch (e) {
      this.error.set(e instanceof ApiError && e.problems.length ? e.problems : [(e as Error).message]);
    } finally {
      this.saving.set(false);
    }
  }
}
