import { Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api, ApiError } from '../api';
import { type PlanResult, candidateLabel, homonymLine, insertTitle, lineFor, planInput, stateMark } from '../step-form';
import { clipboardText, tabIndent } from '../paste-reading';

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
      <label class="block"><span>Nom du processus @if (!existing() && mark('processus', name()); as m) { <i class="chip" [class]="tone(m.tone)">{{ m.word }}</i> }</span>
        <input type="text" [value]="name()" (input)="typeName($any($event.target).value)" required autocomplete="off" /></label>
      <!-- M9 (§14.2) : les processus proches pendant la frappe ; celui de ce nom ne se crée pas deux fois, on l'ouvre. -->
      @if (existing(); as x) {
        <p class="np-exists" role="status">« {{ x.name }} » existe déjà · <a [routerLink]="['/processus', x.id, 'couloirs']">Ouvrir ses couloirs</a></p>
      } @else if (near().length) {
        <div class="np-near"><span>Déjà dans le référentiel :</span>
          @for (c of near(); track c.id) { <button type="button" class="ghost" (click)="typeName(c.name)">{{ c.name }}</button> }</div>
      }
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
        <textarea rows="11" [value]="list()" (input)="list.set($any($event.target).value); simulate()" (paste)="paste($event)" (keydown)="tab($event)"
          placeholder="# Réception&#10;Recevoir la demande&#10;&#9;Vérifier la complétude&#10;Contrôler les pièces&#10;# Instruction&#10;Instruire"></textarea>
        <small class="np-help">Une ligne en retrait (Tab en début de ligne) est une tâche de l'étape au-dessus.</small></label>
      @if (preview().length) {
        <div class="np-preview" aria-live="polite"><b>{{ previewTitle() }}</b>
          @for (p of preview(); track $index) {
            @if (p.name) { <p class="np-phase">{{ p.name }}</p> }
            <ol [attr.start]="p.start">@for (s of p.steps; track $index; let k = $index) {
              <li>{{ s }}@if (homonymLine(p.homonyms?.[k]); as h) { <span class="paste-homonym" [title]="h.title">{{ h.text }}</span> }@if (p.tasks?.[k]?.length) { <ul class="np-tasks">@for (x of p.tasks[k]; track $index) { <li>{{ x }}</li> }</ul> }</li>
            }</ol>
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
    .np-tasks { margin: 0; padding-left: 16px; color: var(--muted); font-size: 13px; list-style: '· '; }
    .np-help { display: block; margin-top: 4px; color: var(--muted); }
    .chip { font-style: normal; font-size: 12px; font-weight: 600; }
    .np-problems { color: var(--bad); padding-left: 1.2em; }
    .np-exists { margin: -4px 0 12px; font-weight: 600; }
    .np-near { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; margin: -4px 0 12px; color: var(--muted); font-size: 14px; }
    .np-near button { font-size: 13px; padding: 2px 10px; }
    .np-foot { display: flex; gap: 14px; align-items: center; }
  `,
})
export class ProcessNewPage {
  private api = inject(Api);
  private router = inject(Router);
  name = signal('');
  capability = signal('');
  list = signal('');
  phases = signal<{ name: string | null; steps: string[]; tasks: string[][]; homonyms?: string[][] }[]>([]);
  tasks = signal(0);
  previewTitle = computed(() => insertTitle(this.count(), this.tasks(), 'à créer'));

  /** M10 : un collage depuis Word ou OneNote garde ses niveaux (HTML) ; Tab en début de ligne met la ligne en retrait. */
  paste(e: ClipboardEvent) {
    if (!e.clipboardData?.getData('text/html')) return;
    const text = clipboardText(e.clipboardData);
    if (!text) return;
    e.preventDefault();
    const box = e.target as HTMLTextAreaElement;
    const v = box.value.slice(0, box.selectionStart) + text + box.value.slice(box.selectionEnd);
    box.value = v;
    this.list.set(v);
    this.simulate();
  }
  tab(e: KeyboardEvent) {
    if (e.key !== 'Tab') return;
    const box = e.target as HTMLTextAreaElement;
    const r = tabIndent(box.value, box.selectionStart, box.selectionEnd, e.shiftKey);
    if (!r) return;
    e.preventDefault();
    box.value = r.value;
    box.setSelectionRange(r.start, r.end);
    this.list.set(r.value);
    this.simulate();
  }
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
  homonymLine = homonymLine;
  choose = computed(() => (this.result()?.lines ?? []).filter((l) => l.state === 'a-choisir'));
  problems = computed(() => [...(this.result()?.problems ?? []), ...this.error()].filter((p) => !this.existing() || !p.includes('existe déjà')));
  /** M9 : le processus de ce nom, s'il existe (le serveur refuse alors de le créer). */
  existing = computed(() => {
    const l = lineFor(this.result(), 'processus', this.name());
    if (l?.state !== 'reconnu') return null;
    const c = l.candidates.find((x) => x.id === l.objectId);
    return c ? { id: c.id, name: c.name } : null;
  });
  procs = signal<{ id: string; name: string }[]>([]);
  /** Les processus proches de ce que l'on tape, cinq au plus, sauf celui que l'on a déjà tapé. */
  near = computed(() => { const k = this.name().trim().toLowerCase(); return k.length < 2 ? [] : this.procs().filter((c) => c.name.toLowerCase() !== k).slice(0, 5); });
  private nameTimer: ReturnType<typeof setTimeout> | undefined;
  typeName(v: string) {
    this.name.set(v);
    this.simulate();
    clearTimeout(this.nameTimer);
    const q = v.trim();
    if (q.length < 2) { this.procs.set([]); return; }
    this.nameTimer = setTimeout(() => this.api.get(`/plan/completion?champ=processus&q=${encodeURIComponent(q)}`)
      .then((l) => { if (this.name().trim() === q) this.procs.set(l); }).catch(() => undefined), 200);
  }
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
          .then((r) => { this.result.set(r.plan); this.phases.set(r.phases); this.count.set(r.stepCount); this.tasks.set(r.taskCount ?? 0); })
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
