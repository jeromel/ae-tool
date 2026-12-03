import { Component, DestroyRef, ElementRef, afterNextRender, computed, effect, inject, input, output, signal } from '@angular/core';
import { Api, ApiError } from './api';
import type { LaneColumn } from './lanes-reading';
import {
  CELL_INFO, type CellField, type PlanLine, type PlanResult, autoChoices, candidateLabel, cellForm, cellValues, lineFor, planInput, type InsertResult, insertTitle, pastedList, renameMark, ruptureSides, renameQuestion, renamings, stateMark,
  sharedNote, homonymLine,
} from './step-form';
import { clipboardText } from './paste-reading';

/** Ce que la vue ouvre : une case d'une étape existante, ou le nom d'une étape à insérer (column null). */
export interface CellTarget {
  column: LaneColumn | null;
  field: CellField;
  number: number;
  insert: { after: string; phase: string; rupture: string | null; between: string; phases?: [string, string] | null } | null;
  /** Caractère tapé pour ouvrir la saisie (frappe directe) : il remplace le nom, ou commence une valeur. */
  typed: string;
}

/** Résultat d'un enregistrement : l'étape (créée ou modifiée) et le déplacement demandé (Entrée 0, Tab 1, Maj+Tab -1). */
export interface CellSaved { stepId: string; move: 0 | 1 | -1; changed: boolean; summary: string; }

/**
 * Saisie dans la case (EV-18 « le mieux », E1 ; maquette de Camille §4 et §13). Un cadre d'au moins 240 px, posé par-dessus
 * les voisines (la grille ne bouge pas) ; sous lui, les marques, les propositions, « Lequel ? » et, pour une étape insérée
 * sur un passage qui porte une rupture, la question de la rupture. Entrée enregistre et garde la case ; Tab enregistre et
 * passe à la suivante ; Échap annule. La case s'enregistre seule, par le plan de création (simulé, puis appliqué).
 */
@Component({
  selector: 'app-cell-editor',
  host: { class: 'ce no-print', role: 'dialog', '[attr.aria-label]': 'heading()' },
  template: `
    <p class="ce-head">{{ heading() }}</p>
    @if (shared(); as s) { <p class="ce-shared" role="note">{{ s }}</p> }
    @if (info().multi) {
      <ul class="ce-values">
        @for (v of values(); track v) {
          @let m = markOf(v);
          <li><b>{{ v }}</b><button type="button" class="ce-x" (click)="remove(v)" [attr.aria-label]="'Retirer ' + v">×</button>
            @if (m.word) { <i class="chip" [class]="tone(m.tone)">{{ m.word }}</i> }</li>
        }
      </ul>
      <input #box type="text" class="ce-input" [value]="text()" [attr.list]="'ce-c'" autocomplete="off" [attr.aria-label]="'Ajouter : ' + info().label"
        [placeholder]="values().length ? 'Entrée ajoute, Tab passe' : info().label" (input)="typing($any($event.target).value)" (keydown)="key($event)" />
      <!-- A2 (Camille, Haussman ; M5) : pendant la frappe, ce que deviendrait la valeur tapée, avant Entrée ou Tab. -->
      @if (pending(); as p) { <p class="ce-pending" aria-live="polite">« {{ p.typed }} » : @if (p.word) { <i class="chip" [class]="tone(p.tone)">{{ p.word }}</i>{{ p.tone === 'new' ? ', sera créé' : '' }} } @else { … }</p> }
      <datalist id="ce-c">@for (c of suggestions(); track c.id) { <option [value]="c.name">{{ c.typeLabel }}</option> }</datalist>
    } @else if (target().field === 'tasks') {
      <textarea #box class="ce-input" rows="4" [value]="text()" aria-label="Tâches, une par ligne" (input)="typing($any($event.target).value)" (keydown)="key($event)"></textarea>
    } @else {
      <input #box type="text" class="ce-input" [value]="text()" autocomplete="off" [attr.aria-label]="heading()" (input)="typing($any($event.target).value)" (keydown)="key($event)"
        (paste)="paste($event)" [placeholder]="target().insert ? 'Nom, ou collez une liste (une étape par ligne)' : ''" [class.ce-hidden]="list() !== null" />
      <!-- E5 (M1, §5) : plusieurs lignes collées dans le nom d'une étape à insérer font autant de colonnes, à cet endroit. -->
      @if (list() !== null) {
        <div class="ce-list" aria-live="polite">
          <p class="ce-list-title">{{ title() }}</p>
          @if (listResult(); as lr) {
            <ol>@for (s of lr.phases[0]?.steps ?? []; track $index; let k = $index) {
              <li><span class="ce-li"><span>{{ s }}</span><i class="chip info">nouvelle</i></span>
                @if (homonymLine(lr.phases[0].homonyms?.[k]); as h) { <span class="paste-homonym" [title]="h.title">{{ h.text }}</span> }
                @if (lr.phases[0].tasks[k]?.length) { <ul class="ce-tasks">@for (x of lr.phases[0].tasks[k]; track $index) { <li>{{ x }}</li> }</ul> }</li>
            }</ol>
          }
          <button type="button" class="ghost ce-one" (click)="dropList()">Saisir une seule étape</button>
        </div>
      }
    }
    @for (l of choose(); track l.key) {
      <fieldset class="ce-choose"><legend>Plusieurs « {{ l.typed }} » : lequel ?</legend>
        @for (c of l.candidates; track c.id) {
          <label><input type="radio" [name]="'ce-' + l.key" [checked]="choices()[l.key] === c.id" (change)="pick(l.key, c.id)" /> {{ candidateLabel(c) }}</label>
        }
        <label><input type="radio" [name]="'ce-' + l.key" [checked]="choices()[l.key] === 'nouveau'" (change)="pick(l.key, 'nouveau')" /> Un nouveau « {{ l.typed }} »</label>
      </fieldset>
    }
    <!-- E4 (maquette §4.3) : une valeur proche de celle que la case perd ; aucune réponse cochée d'avance. -->
    @for (l of renames(); track l.key) {
      @let q = rename(l);
      <fieldset class="ce-choose ce-rename"><legend>{{ q.legend }}</legend>
        @for (o of q.options; track o.value) {
          <label [title]="o.title"><input type="radio" [name]="'ce-' + l.key" [checked]="choices()[l.key] === o.value" (change)="pick(l.key, o.value)" (keydown)="key($event)" /> {{ o.label }}</label>
          <p class="ce-hint" [title]="o.title">{{ o.hint }}</p>
        }
      </fieldset>
    }
    @if (target().insert?.phases; as ph) {
      <!-- W2 (Camille, Haussman) : à la frontière de deux phases, laquelle ; sans réponse d'avance. -->
      <fieldset class="ce-choose ce-phase"><legend>Ce passage est entre deux phases : dans laquelle ?</legend>
        <label><input type="radio" name="ce-phase" [checked]="phase() === ph[0]" (change)="setPhase(ph[0])" (keydown)="key($event)" /> à la fin de la phase « {{ ph[0] }} »</label>
        <label><input type="radio" name="ce-phase" [checked]="phase() === ph[1]" (change)="setPhase(ph[1])" (keydown)="key($event)" /> au début de la phase « {{ ph[1] }} »</label>
      </fieldset>
    }
    @if (target().insert?.rupture; as r) {
      @let sides = ruptureSides(list() !== null ? (listResult()?.phases?.[0]?.steps ?? []) : []);
      <fieldset class="ce-choose"><legend>Le passage porte la rupture « {{ r }} » : où va-t-elle ?</legend>
        <label><input type="radio" name="ce-rupture" [checked]="rupture() === 'avant'" (change)="setRupture('avant')" /> {{ sides.before }}</label>
        <label><input type="radio" name="ce-rupture" [checked]="rupture() === 'apres'" (change)="setRupture('apres')" /> {{ sides.after }}</label>
      </fieldset>
    }
    <p class="ce-foot" aria-live="polite">
      @if (saving()) { enregistrement… }
      @else if (errors().length) { <span class="ce-bad">Pas enregistré : {{ errors().join(' ; ') }}</span> <button type="button" class="ce-retry" (click)="save(0)">Réessayer</button> }
      @else if (blocked()) { <span class="ce-warn">{{ blocked() }}</span> }
      @else { Entrée enregistre · Tab case suivante · Échap annule }
    </p>
  `,
})
export class CellEditor {
  private api = inject(Api);
  private host = inject(ElementRef<HTMLElement>);
  private destroy = inject(DestroyRef);
  processId = input.required<string>();
  target = input.required<CellTarget>();
  homonymLine = homonymLine;
  /** Garde de Haussman : une étape partagée le dit avant la saisie ; pas à l'insertion, la nouvelle étape ne sert qu'ici. */
  shared = computed(() => (this.target().insert ? null : sharedNote(this.target().column, this.processId())));
  saved = output<CellSaved>();
  cancelled = output<void>();

  info = computed(() => CELL_INFO[this.target().field]);
  heading = computed(() => {
    const t = this.target();
    if (t.column) return `Étape ${t.number} · ${t.column.name} · ${this.info().label}`;
    // W2 : le cadre dit la phase où va l'étape ; à une frontière, tant qu'elle n'est pas choisie, il le dit aussi.
    const phase = t.insert?.phases ? (this.phase() ? ` · phase « ${this.phase()} »` : ' · phase à choisir') : t.insert?.phase ? ` · phase « ${t.insert.phase} »` : '';
    return `Nouvelle étape ${t.insert?.between ?? ''}${phase} · Nom`;
  });
  values = signal<string[]>([]);
  text = signal('');
  choices = signal<Record<string, string>>({});
  rupture = signal<'' | 'avant' | 'apres'>('');
  /** E5 : la liste collée (null : saisie d'un seul nom) et son aperçu par le serveur. */
  list = signal<string | null>(null);
  listResult = signal<InsertResult | null>(null);
  title = computed(() => insertTitle(this.listResult()?.stepCount ?? 0, this.listResult()?.taskCount ?? 0)); // l'endroit est dans l'en-tête du cadre
  ruptureSides = ruptureSides;
  /** W2 : la phase choisie à une frontière (vide : pas encore). */
  phase = signal('');
  private phaseOf() { const i = this.target().insert; return i?.phases ? this.phase() : (i?.phase ?? ''); }
  setPhase(p: string) { this.phase.set(p); if (this.list() !== null) this.simulateList(); else this.simulate(); }
  result = signal<PlanResult | null>(null);
  errors = signal<string[]>([]);
  saving = signal(false);
  suggestions = signal<{ id: string; name: string; typeLabel: string }[]>([]);
  private initial: string[] = [];
  private timer: ReturnType<typeof setTimeout> | undefined;
  private seq = 0;

  candidateLabel = candidateLabel;
  busy = signal(false);
  /** La valeur en cours de frappe et sa marque (vide tant que la simulation n'a pas répondu pour ce texte). */
  pending = computed(() => {
    const typed = this.text().trim();
    const f = this.info().plan;
    if (!typed || !f) return null;
    const m = this.busy() ? { word: '', tone: 'none' as const } : renameMark(this.result(), f, typed, this.choices(), stateMark(lineFor(this.result(), f, typed)));
    return { typed, word: m.word, tone: m.tone };
  });
  choose = computed(() => (this.result()?.lines ?? []).filter((l) => l.state === 'a-choisir' && l.field !== 'rupture' && l.field !== 'renommage'));
  renames = computed(() => renamings(this.result()));
  rename = renameQuestion;
  blocked = computed(() => {
    if (this.list() !== null) {
      const lr = this.listResult();
      if (!lr) return 'lecture de la liste…';
      // À une frontière, la phase est demandée ici : le « choisissez la phase » du serveur ne s'affiche pas en plus.
      if (this.target().insert?.phases && !this.phase()) return 'Dans quelle phase ?';
      if (lr.plan.problems.length) return lr.plan.problems.join(' ; ');
      if (this.target().insert?.rupture && !this.rupture()) return 'Dites où va la rupture.';
      return '';
    }
    const r = this.result();
    if (!r) return '';
    if (this.choose().some((l) => !this.choices()[l.key])) return 'Choisissez d\'abord lequel.';
    if (this.renames().some((l) => !this.choices()[l.key])) return 'Remplacer pour cette étape, ou renommer partout ?';
    if (this.target().insert?.phases && !this.phase()) return 'Dans quelle phase ?';
    if (this.target().insert?.rupture && !this.rupture()) return 'Dites où va la rupture.';
    return r.problems.filter((p) => !p.startsWith('Nommez')).join(' ; ');
  });

  constructor() {
    // Le cadre est posé dans la grille, que son conteneur fait défiler : une question longue (« Lequel ? », E4) serait rognée
    // en bas. La grille grandit d'autant tant que le cadre est ouvert, et le cadre est amené à l'écran.
    afterNextRender(() => {
      const host = this.host.nativeElement as HTMLElement;
      const grid = host.closest('.ln-grid') as HTMLElement | null;
      if (!grid || typeof ResizeObserver === 'undefined') return;
      const fit = () => {
        grid.style.paddingBottom = '';
        const need = host.offsetTop + host.offsetHeight + 12 - grid.clientHeight;
        if (need > 0) { grid.style.paddingBottom = `${need}px`; host.scrollIntoView({ block: 'nearest' }); }
      };
      const ro = new ResizeObserver(fit);
      ro.observe(host);
      this.destroy.onDestroy(() => { ro.disconnect(); grid.style.paddingBottom = ''; });
    });
    afterNextRender(() => {
      const t = this.target();
      const multi = CELL_INFO[t.field].multi;
      this.initial = t.column ? cellValues(t.column, t.field) : [];
      if (multi) { this.values.set([...this.initial]); this.text.set(t.typed); }
      else if (t.field === 'tasks') this.text.set(t.typed ? [...this.initial, t.typed].join('\n') : this.initial.join('\n'));
      else this.text.set(t.typed || this.initial[0] || '');
      const box = this.host.nativeElement.querySelector('.ce-input') as HTMLInputElement | HTMLTextAreaElement | null;
      if (box) { box.value = this.text(); box.focus(); const n = box.value.length; box.setSelectionRange(t.typed ? n : 0, n); }
      if (t.typed && multi) this.complete(t.typed);
      this.simulate();
    });
  }

  markOf(v: string) { const f = this.info().plan; return f ? renameMark(this.result(), f, v, this.choices(), stateMark(lineFor(this.result(), f, v))) : { word: '', tone: 'none' as const }; }
  tone(t: string): string { return 'chip ' + ({ ok: 'ok', new: 'info', choose: 'warn', auto: '', none: '' } as Record<string, string>)[t]; }

  /** Valeurs de la case telles qu'elles seraient enregistrées (la frappe en cours comprise). */
  private current(): string[] {
    if (this.info().multi) return this.text().trim() ? [...this.values(), this.text().trim()] : this.values();
    if (this.target().field === 'tasks') return this.text().split('\n');
    return [this.text()];
  }
  private changed(): boolean {
    const norm = (xs: string[]) => xs.map((x) => x.trim()).filter((x) => x).join('\n');
    return !this.target().column || norm(this.current()) !== norm(this.initial);
  }
  private body() {
    const t = this.target();
    const { form } = cellForm(t.column, t.field, this.current(), t.insert ? { after: t.insert.after, phase: this.phaseOf(), ruptureGoes: this.rupture() } : null);
    return planInput({ processId: this.processId() }, form, this.choices());
  }

  typing(v: string) { this.text.set(v); this.errors.set([]); if (this.info().multi) this.complete(v); this.simulate(); }
  remove(v: string) { this.values.update((xs) => xs.filter((x) => x !== v)); this.simulate(); this.focus(); }
  pick(key: string, id: string) { this.choices.update((c) => ({ ...c, [key]: id })); this.simulate(); }
  setRupture(r: 'avant' | 'apres') { this.rupture.set(r); if (this.list() !== null) this.simulateList(); else this.simulate(); }

  /** E5 : un collage de plusieurs lignes dans le nom d'une étape à insérer devient une liste ; une seule ligne reste un nom. */
  paste(e: ClipboardEvent) {
    if (!this.target().insert) return;
    const text = pastedList(clipboardText(e.clipboardData));
    if (!text) return;
    e.preventDefault();
    this.list.set(this.text().trim() ? `${this.text().trim()}\n${text}` : text);
    this.errors.set([]);
    this.simulateList();
  }
  dropList() { this.list.set(null); this.listResult.set(null); this.focus(); }
  private listBody() {
    const i = this.target().insert!;
    return { processId: this.processId(), at: { afterStepId: i.after, phase: this.phaseOf() || null, ruptureGoes: this.rupture() || null }, text: this.list(), choices: this.choices() };
  }
  private simulateList() {
    this.api.post('/plan/insertion/simulation', this.listBody()).then((r) => this.listResult.set(r)).catch((e) => this.errors.set([(e as Error).message]));
  }
  private focus() { (this.host.nativeElement.querySelector('.ce-input') as HTMLElement | null)?.focus(); }

  private add(): boolean {
    const v = this.text().trim();
    if (!v) return false;
    if (!this.values().some((x) => x.toLowerCase() === v.toLowerCase())) this.values.update((xs) => [...xs, v]);
    this.text.set('');
    const box = this.host.nativeElement.querySelector('.ce-input') as HTMLInputElement | null;
    if (box) box.value = '';
    this.simulate();
    return true;
  }

  /** V4 (Camille) : quand la question s'ouvre, le focus va sur le premier choix ; les flèches passent de l'un à l'autre. */
  private asked = false;
  private focusQuestion = effect(() => {
    const open = this.renames().some((l) => !this.choices()[l.key]);
    if (open && !this.asked) setTimeout(() => (this.host.nativeElement.querySelector('.ce-rename input[type=radio]') as HTMLInputElement | null)?.focus());
    this.asked = this.renames().length > 0;
  });

  key(e: KeyboardEvent) {
    if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); this.cancelled.emit(); return; }
    if (e.key === 'Tab') { e.preventDefault(); e.stopPropagation(); this.save(e.shiftKey ? -1 : 1); return; }
    if (e.key !== 'Enter') return;
    const tasks = this.target().field === 'tasks';
    if (tasks && !(e.ctrlKey || e.metaKey)) return; // Entrée passe à la ligne ; Ctrl+Entrée enregistre.
    e.preventDefault();
    e.stopPropagation();
    if (this.info().multi && this.add()) return; // Entrée ajoute la valeur tapée ; sur un champ vide, elle enregistre.
    this.save(0);
  }

  complete(q: string) {
    const f = this.info().plan;
    if (!f || !q.trim()) return;
    this.api.get(`/plan/completion?champ=${f}&q=${encodeURIComponent(q)}`).then((l) => this.suggestions.set(l)).catch(() => undefined);
  }

  private async run(): Promise<PlanResult | null> {
    const n = ++this.seq;
    let r: PlanResult = await this.api.post('/plan/simulation', this.body());
    const t = this.target();
    const known = t.column ? cellForm(t.column, t.field, []).known : {};
    const auto = autoChoices(r, known, this.choices());
    if (Object.keys(auto).length !== Object.keys(this.choices()).length) { this.choices.set(auto); r = await this.api.post('/plan/simulation', this.body()); }
    if (n === this.seq) this.result.set(r);
    return n === this.seq ? r : null;
  }

  private simulate() {
    clearTimeout(this.timer);
    this.busy.set(true);
    this.timer = setTimeout(() => {
      this.run().catch((e) => this.errors.set([(e as Error).message])).finally(() => this.busy.set(false));
    }, 200);
  }

  /** Enregistre la case, puis rend la main à la vue. Une case inchangée ne s'écrit pas (Tab qui parcourt la vue). */
  async save(move: 0 | 1 | -1) {
    if (this.saving()) return;
    const t = this.target();
    if (this.list() !== null) { await this.saveList(move); return; }
    if (!t.column && !this.text().trim()) { this.cancelled.emit(); return; }
    if (!this.changed()) { this.saved.emit({ stepId: t.column!.id, move, changed: false, summary: '' }); return; }
    clearTimeout(this.timer);
    this.saving.set(true);
    this.errors.set([]);
    try {
      const r = await this.run();
      if (!r || this.blocked()) return;
      const applied: PlanResult = await this.api.post('/plan/application', this.body());
      const what = t.column ? `${this.info().label.toLowerCase()} de l'étape ${t.number} modifié` : `étape « ${this.text().trim()} » ajoutée`;
      this.saved.emit({ stepId: applied.stepId ?? t.column?.id ?? '', move, changed: true, summary: what });
    } catch (e) {
      this.errors.set(e instanceof ApiError && e.problems.length ? e.problems : [(e as Error).message]);
    } finally {
      this.saving.set(false);
    }
  }

  private async saveList(move: 0 | 1 | -1) {
    if (this.saving() || this.blocked()) return;
    this.saving.set(true);
    this.errors.set([]);
    try {
      const r: InsertResult = await this.api.post('/plan/insertion/application', this.listBody());
      this.saved.emit({ stepId: r.plan.stepId ?? '', move, changed: true, summary: `${r.stepCount} étapes collées` });
    } catch (e) {
      this.errors.set(e instanceof ApiError && e.problems.length ? e.problems : [(e as Error).message]);
    } finally {
      this.saving.set(false);
    }
  }
}

export type { PlanLine };
