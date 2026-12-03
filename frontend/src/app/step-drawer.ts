import { Component, ElementRef, afterNextRender, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { Api, ApiError } from './api';
import type { LanePhase, LaneStep } from './lanes-reading';
import {
  LIST_FIELDS, type Known, type ListField, type PlanField, type PlanLine, type PlanResult, type StepForm,
  type InsertResult, afterOptions, autoChoices, candidateLabel, insertTitle, lineFor, pastedList, phaseFor, planInput, ruptureSides, renameQuestion, renamings, ruptureAt, stateMark, summary,
  sharedNote, homonymLine,
} from './step-form';
import { clipboardText } from './paste-reading';

/**
 * Tiroir « Ajouter ou modifier une étape » (lot 3, tranche 1a). Forme de Camille (01/12) : ni fenêtre par-dessus la vue,
 * ni panneau latéral (il ferait défiler le DICT) ; un tiroir sous la grille, à la place du texte des ruptures le temps de
 * la saisie. Chaque valeur tapée porte sa marque (reconnu, nouveau, à choisir), calculée par la simulation du serveur, qui
 * n'écrit rien ; « Enregistrer » applique le plan en une écriture, et le serveur le refuse tant qu'une ligne est à choisir.
 */
@Component({
  selector: 'app-step-drawer',
  host: { class: 'sd no-print', role: 'region', '[attr.aria-label]': 'title()' },
  template: `
    <header class="sd-head">
      <h2 class="sd-title">{{ title() }}</h2>
      <!-- W6 (Camille) : le tiroir d'un processus vide n'a qu'une façon de se fermer, « Annuler ». -->
      @if (steps().length) { <button type="button" class="ghost" (click)="closed.emit()">Fermer</button> }
    </header>
    <!-- Y2 (Camille) : sous le titre, sur toute la largeur, avant « Nom de l'étape », comme dans la case. -->
    @if (shared(); as s) { <p class="sd-shared" role="note">{{ s }}</p> }
    <form class="sd-grid" (submit)="$event.preventDefault(); save()">
      <label class="sd-f sd-name"><span>Nom de l'étape</span>
        <input type="text" [value]="form().name" (input)="patch({ name: $any($event.target).value })" (paste)="paste($event)" [required]="list() === null" autocomplete="off"
          [placeholder]="form().stepId ? '' : 'ou collez une liste : une étape par ligne, en retrait pour une tâche'" /></label>
      @if (!form().stepId) {
        @if (steps().length) {
        <label class="sd-f"><span>Position</span>
          <select [value]="form().after || last()" (change)="setAfter($any($event.target).value)">
            @for (o of positions(); track o.value) { <option [value]="o.value" [selected]="o.value === (form().after || last())">{{ o.label }}</option> }
          </select></label>
        }
        @if (phases().length) {
          <label class="sd-f"><span>Phase @if (mark('phase', form().phase); as m) { @if (m.word) { <i class="chip" [class]="tone(m.tone)">{{ m.word }}</i> } }</span>
            <input type="text" [value]="form().phase" (input)="patch({ phase: $any($event.target).value })" list="sd-phases" autocomplete="off" />
            <datalist id="sd-phases">@for (p of phases(); track p.id) { <option [value]="p.name"></option> }</datalist></label>
        }
      }
      @if (list() === null) {
      @for (f of listFields; track f.key) {
        <div class="sd-f" role="group" [attr.aria-label]="f.label">
          <span>{{ f.label }}</span>
          <ul class="sd-values">
            @for (v of form()[f.key]; track v) {
              @let l = line(f.field, v);
              @let m = markOf(l);
              <li class="sd-value">
                <!-- N1 (Camille, 02/12) : la croix reste collée à sa valeur ; une marque longue passe à la ligne, dessous. -->
                <b>{{ v }}</b>
                <button type="button" class="sd-x" (click)="remove(f.key, v)" [attr.aria-label]="'Retirer ' + v">×</button>
                @if (m.word) { <i class="chip" [class]="tone(m.tone)">{{ m.word }}</i> }
                @if (l && l.state === 'a-choisir') {
                  <!-- R5 : les homonymes en boutons radio, libellés entiers (une liste fermée les tronquait à la largeur de la colonne). -->
                  <fieldset class="sd-choose"><legend>Lequel ?</legend>
                    @for (c of l.candidates; track c.id) {
                      <label><input type="radio" [name]="'sd-' + l.key" [value]="c.id" (change)="choose(l.key, c.id)" /> {{ candidateLabel(c) }}</label>
                    }
                    <label><input type="radio" [name]="'sd-' + l.key" value="nouveau" (change)="choose(l.key, 'nouveau')" /> Un nouveau « {{ v }} »</label>
                  </fieldset>
                }
              </li>
            }
          </ul>
          <input type="text" [attr.list]="'sd-c-' + f.key" [placeholder]="f.hint" autocomplete="off" [attr.aria-label]="'Ajouter : ' + f.label"
            (input)="complete(f.field, $any($event.target).value)" (keydown.enter)="$event.preventDefault(); add(f.key, $any($event.target))"
            (change)="add(f.key, $any($event.target))" />
          <datalist [id]="'sd-c-' + f.key">@for (c of suggestions()[f.field] ?? []; track c.id) { <option [value]="c.name">{{ c.typeLabel }}</option> }</datalist>
        </div>
      }
      <!-- E4 (maquette §4.3) : remplacer pour cette étape, ou renommer partout ; aucune réponse cochée d'avance. -->
      @for (l of renames(); track l.key) {
        @let q = rename(l);
        <fieldset class="sd-f sd-rename"><legend>{{ q.legend }}</legend>
          @for (o of q.options; track o.value) {
            <label class="sd-opt" [title]="o.title"><input type="radio" [name]="'sd-' + l.key" [checked]="choices()[l.key] === o.value" (change)="choose(l.key, o.value)" /> {{ o.label }}</label>
            <p class="sd-hint sd-opt-hint" [title]="o.title">{{ o.hint }}</p>
          }
        </fieldset>
      }
      <label class="sd-f sd-tasks"><span>Tâches <small>(une par ligne)</small></span>
        <textarea rows="3" [value]="form().tasks" (input)="patch({ tasks: $any($event.target).value })"></textarea></label>
      <div class="sd-f">
        <label class="sd-check"><input type="checkbox" [checked]="form().automatic" (change)="patch({ automatic: $any($event.target).checked })" /> Exécution automatique</label>
        @if (form().automatic) {
          <label class="sd-f"><span>Mot affiché</span>
            <input type="text" [value]="form().automaticLabel" placeholder="Système (exécution automatique)" (input)="patch({ automaticLabel: $any($event.target).value })" /></label>
        }
      </div>
      } @else {
        <!-- E5 (M1, §5) : une liste collée dans le nom fait autant d'étapes, à la position choisie. -->
        <div class="sd-f sd-list" aria-live="polite">
          <span>{{ listTitle() }}</span>
          @if (listResult(); as lr) {
            @for (p of lr.phases; track $index; let pi = $index) {
              @if (p.name) { <b class="sd-list-phase">{{ p.name }}</b> }
              <ol [attr.start]="startOf(lr, pi)">@for (s of p.steps; track $index; let k = $index) {
                <li><span class="sd-li"><span>{{ s }}</span><i class="chip info">nouvelle</i></span>
                  @if (homonymLine(p.homonyms?.[k]); as h) { <span class="paste-homonym" [title]="h.title">{{ h.text }}</span> }
                  @if (p.tasks[k]?.length) { <ul class="sd-tasks">@for (x of p.tasks[k]; track $index) { <li>{{ x }}</li> }</ul> }</li>
              }</ol>
            }
          }
          <button type="button" class="ghost" (click)="dropList()">Saisir une seule étape</button>
        </div>
      }
      @if (rupture(); as r) {
        <fieldset class="sd-f sd-rupture">
          <legend>Le passage porte la rupture « {{ r }} » : où va-t-elle ?</legend>
          @let sides = ruptureSides(list() !== null ? (listResult()?.phases?.[0]?.steps ?? []) : []);
          <label><input type="radio" name="sd-rupture" value="avant" [checked]="form().ruptureGoes === 'avant'" (change)="patch({ ruptureGoes: 'avant' })" /> {{ sides.before }}</label>
          <label><input type="radio" name="sd-rupture" value="apres" [checked]="form().ruptureGoes === 'apres'" (change)="patch({ ruptureGoes: 'apres' })" /> {{ sides.after }}</label>
        </fieldset>
      }
      <footer class="sd-foot">
        <p class="sd-sum" aria-live="polite">
          @if (list() !== null) { Les étapes collées entrent « Proposées » ; acteurs, outils et données se remplissent ensuite, case par case. }
          @else if (busy()) { Calcul… } @else if (result()) { Avant d'enregistrer : <b>{{ bilan() }}</b> }
        </p>
        @if (problems().length) { <ul class="sd-problems" role="alert">@for (p of problems(); track p) { <li>{{ p }}</li> }</ul> }
        <button type="submit" [disabled]="!ready() || saving()">{{ saving() ? 'Enregistrement…' : 'Enregistrer' }}</button>
        <button type="button" class="ghost" (click)="closed.emit()">Annuler</button>
        @if (list() === null) { <small class="sd-hint">Les objets nouveaux entrent « Proposé » et passent en validation.</small> }
      </footer>
    </form>
  `,
  styles: `
    :host { display: block; margin-top: calc(14px * var(--e, 1)); padding: 14px 18px; border: 1px solid var(--line); border-top: 4px solid var(--accent);
      border-radius: 12px; background: var(--card); font-size: 14px; }
    .sd-head { display: flex; align-items: center; justify-content: space-between; gap: 12px; margin-bottom: 8px; }
    .sd-title { margin: 0; font-size: 18px; }
    .sd-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap: 12px 18px; align-items: start; }
    .sd-f { display: flex; flex-direction: column; gap: 4px; min-width: 0; border: 0; padding: 0; margin: 0; }
    .sd-f > span, .sd-f > legend { font-weight: 700; color: var(--ink); }
    .sd-name { grid-column: 1 / -1; max-width: 560px; }
    .sd-tasks { grid-column: span 2; }
    .sd-values { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 4px; }
    .sd-value { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; }
    .sd-value b { font-weight: 600; overflow-wrap: anywhere; }
    .sd-x { padding: 0 6px; min-height: 0; line-height: 1.4; background: none; color: var(--muted); border: 1px solid var(--line); }
    /* Une liste d'homonymes longue (R5) ou une marque longue (R1) se plie dans sa colonne, sans élargir la page. */
    .sd-choose { flex-basis: 100%; min-width: 0; margin: 2px 0 4px; padding: 4px 8px; border: 1px solid var(--line); border-radius: 8px; }
    .sd-choose legend { font-weight: 600; font-size: 13px; padding: 0 4px; }
    .sd-choose label { display: flex; gap: 6px; align-items: baseline; font-weight: 400; font-size: 13px; margin: 3px 0; }
    .chip { font-style: normal; font-size: 12px; white-space: normal; max-width: 100%; }
    .sd-check { display: flex; align-items: center; gap: 6px; font-weight: 700; }
    .sd-rupture { grid-column: 1 / -1; }
    .sd-list { grid-column: 1 / -1; }
    .sd-list ol { margin: 4px 0 8px; padding-left: 22px; }
    .sd-list button { align-self: flex-start; }
    .sd-list-phase { display: block; margin-top: 4px; }
    .sd-li { display: flex; justify-content: space-between; align-items: baseline; gap: 6px; max-width: 560px; }
    .sd-li .chip { flex-shrink: 0; }
    .sd-tasks { margin: 0 0 2px; padding-left: 14px; color: var(--muted); font-size: 12px; list-style: '· '; }
    .sd-rename { grid-column: 1 / -1; padding: 6px 10px; border: 1px solid var(--line); border-radius: 8px; }
    .sd-rename legend { padding: 0 4px; }
    .sd-opt { display: flex; gap: 6px; align-items: baseline; font-weight: 600; margin: 4px 0 0; }
    .sd-opt-hint { margin: 0 0 4px 24px; font-size: 13px; }
    .sd-rupture legend { color: var(--bad); }
    .sd-foot { grid-column: 1 / -1; display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
    .sd-sum { flex-basis: 100%; margin: 0; }
    .sd-problems { flex-basis: 100%; margin: 0; padding-left: 1.2em; color: var(--bad); }
    .sd-hint { color: var(--muted); }
  `,
})
export class StepDrawer {
  private api = inject(Api);
  processId = input.required<string>();
  steps = input.required<LaneStep[]>();
  phases = input.required<LanePhase[]>();
  /** Formulaire de départ (prérempli, ou position donnée par le « + »), et les objets déjà reliés à l'étape. */
  start = input.required<{ form: StepForm; known: Known }>();
  homonymLine = homonymLine;
  /** Garde de Haussman : « Tout modifier » une étape partagée le dit avant la saisie. */
  shared = computed(() => { const id = this.form().stepId; return id ? sharedNote(this.steps().find((s) => s.column.id === id)?.column, this.processId()) : null; });
  saved = output<string>();
  closed = output<void>();

  listFields = LIST_FIELDS;
  renames = computed(() => renamings(this.result()));
  rename = renameQuestion;
  form = signal<StepForm>(null!);
  choices = signal<Record<string, string>>({});
  result = signal<PlanResult | null>(null);
  error = signal<string[]>([]);
  busy = signal(false);
  saving = signal(false);
  suggestions = signal<Partial<Record<PlanField, { id: string; name: string; typeLabel: string }[]>>>({});
  private timer: ReturnType<typeof setTimeout> | undefined;
  private seq = 0;

  title = computed(() => (this.form()?.stepId ? `Modifier l'étape « ${this.start().form.name} »` : 'Ajouter une étape'));
  positions = computed(() => afterOptions(this.steps()));
  last = computed(() => this.steps().at(-1)?.column.id ?? 'debut');
  rupture = computed(() => (this.form().stepId ? null : ruptureAt(this.steps(), this.form().after || this.last())));
  bilan = computed(() => summary(this.result()));
  /** « Nommez l'étape » ne s'affiche pas sur un formulaire encore vierge : le bouton désactivé suffit. */
  problems = computed(() => this.list() !== null ? [...(this.listResult()?.plan.problems ?? []), ...this.error()] : [...(this.result()?.problems ?? []).filter((p) => this.form().name.trim() || !p.startsWith('Nommez')), ...this.error()]);
  ready = computed(() => {
    if (this.list() !== null) {
      const lr = this.listResult();
      return !!lr && lr.plan.problems.length === 0 && (!this.rupture() || !!this.form().ruptureGoes);
    }
    const r = this.result();
    return !!r && !this.busy() && r.problems.length === 0 && r.toChoose === 0 && this.form().name.trim().length > 0;
  });

  constructor() {
    effect(() => {
      const s = this.start();
      untracked(() => { this.form.set({ ...s.form }); this.choices.set({}); this.result.set(null); this.error.set([]); this.simulate(); });
    });
    // M11 (§14.3) : le cadre ouvert est prêt à la saisie, on tape ou on colle sans cliquer d'abord.
    afterNextRender(() => (this.host.nativeElement.querySelector('.sd-name input') as HTMLInputElement | null)?.focus());
  }
  private host = inject(ElementRef<HTMLElement>);

  line(field: string, typed: string): PlanLine | null { return lineFor(this.result(), field, typed); }
  markOf = stateMark;
  candidateLabel = candidateLabel;
  mark(field: string, typed: string) { return typed.trim() ? stateMark(this.line(field, typed)) : null; }
  tone(t: string): string { return 'chip ' + ({ ok: 'ok', new: 'info', choose: 'warn', auto: '', none: '' } as Record<string, string>)[t]; }

  patch(p: Partial<StepForm>) { this.form.update((f) => ({ ...f, ...p })); this.error.set([]); if (this.list() !== null) this.simulateList(); else this.simulate(); }

  setAfter(after: string) {
    this.patch({ after, ruptureGoes: '', phase: this.phases().length ? phaseFor(this.steps(), this.phases(), after) : '' });
  }

  add(key: ListField, box: HTMLInputElement) {
    const v = box.value.trim();
    box.value = '';
    if (!v || this.form()[key].some((x) => x.toLowerCase() === v.toLowerCase())) return;
    this.patch({ [key]: [...this.form()[key], v] } as Partial<StepForm>);
  }

  remove(key: ListField, v: string) { this.patch({ [key]: this.form()[key].filter((x) => x !== v) } as Partial<StepForm>); }

  choose(key: string, id: string) {
    this.choices.update((c) => { const n = { ...c }; if (id) n[key] = id; else delete n[key]; return n; });
    this.simulate();
  }

  complete(field: PlanField, q: string) {
    if (q.trim().length < 1) return;
    this.api.get(`/plan/completion?champ=${field}&q=${encodeURIComponent(q)}`)
      .then((list) => this.suggestions.update((s) => ({ ...s, [field]: list })))
      .catch(() => undefined);
  }

  private body() { return planInput({ processId: this.processId() }, this.form(), this.choices()); }

  /** Simulation à chaque changement (le serveur n'écrit rien) ; les homonymes déjà reliés se choisissent d'eux-mêmes. */
  private simulate() {
    clearTimeout(this.timer);
    this.busy.set(true);
    this.timer = setTimeout(async () => {
      const n = ++this.seq;
      try {
        let r: PlanResult = await this.api.post('/plan/simulation', this.body());
        const auto = autoChoices(r, this.start().known, this.choices());
        if (Object.keys(auto).length !== Object.keys(this.choices()).length) {
          this.choices.set(auto);
          r = await this.api.post('/plan/simulation', this.body());
        }
        if (n === this.seq) this.result.set(r);
      } catch (e) {
        if (n === this.seq) this.error.set([(e as Error).message]);
      } finally {
        if (n === this.seq) this.busy.set(false);
      }
    }, 250);
  }

  // ---------------------------------------------------------------------------------------- E5 : coller une liste
  list = signal<string | null>(null);
  listResult = signal<InsertResult | null>(null);
  listTitle = computed(() => insertTitle(this.listResult()?.stepCount ?? 0, this.listResult()?.taskCount ?? 0));
  ruptureSides = ruptureSides;
  /** Numérotation continue d'une phase à l'autre, comme dans la vue. */
  startOf(lr: InsertResult, pi: number) { return 1 + lr.phases.slice(0, pi).reduce((n, p) => n + p.steps.length, 0); }
  paste(e: ClipboardEvent) {
    if (this.form().stepId) return;
    const text = pastedList(clipboardText(e.clipboardData));
    if (!text) return;
    e.preventDefault();
    this.list.set(this.form().name.trim() ? `${this.form().name.trim()}\n${text}` : text);
    this.patch({ name: '' });
    this.simulateList();
  }
  dropList() { this.list.set(null); this.listResult.set(null); }
  private listBody() {
    const f = this.form();
    return { processId: this.processId(), at: { afterStepId: f.after || null, phase: f.phase || null, ruptureGoes: f.ruptureGoes || null }, text: this.list(), choices: {} };
  }
  private simulateList() {
    this.api.post('/plan/insertion/simulation', this.listBody()).then((r) => this.listResult.set(r)).catch((e) => this.error.set([(e as Error).message]));
  }

  async save() {
    if (!this.ready()) return;
    this.saving.set(true);
    if (this.list() !== null) {
      try {
        const r: InsertResult = await this.api.post('/plan/insertion/application', this.listBody());
        this.saved.emit(r.plan.stepId ?? '');
      } catch (e) {
        this.error.set(e instanceof ApiError && e.problems.length ? e.problems : [(e as Error).message]);
      } finally {
        this.saving.set(false);
      }
      return;
    }
    try {
      const r: PlanResult = await this.api.post('/plan/application', this.body());
      this.saved.emit(r.stepId ?? '');
    } catch (e) {
      this.error.set(e instanceof ApiError && e.problems.length ? e.problems : [(e as Error).message]);
    } finally {
      this.saving.set(false);
    }
  }
}
