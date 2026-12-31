import { Component, computed, DestroyRef, effect, ElementRef, inject, input, output, signal, viewChild } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Unsaved } from '../../unsaved';
import { Api, Brief } from '../../api';
import { ObjectSearch } from '../../object-search';
import type { Scenario, Step } from './scenario';
import { asText, balance, body, emptyLine, Flow, Line, MasterRequest, Plan, proposed, Published, remaining, Row, Sheet, toCarry, Verdict, verdictText } from './publication';

/** Constater une étape, voir l'effet exact, puis publier dans l'existant (042). Rien n'est répondu d'avance. */
@Component({
  selector: 'app-publication-panel',
  imports: [DatePipe, ObjectSearch, RouterLink],
  styles: `
    :host { display: block; margin-top: 8px; container-type: inline-size }
    section { padding: 12px 16px; background: var(--card); border: 1px solid var(--line); border-radius: 8px }
    h4:focus, h5:focus, .error:focus { outline: none } h5 { margin: 14px 0 4px; font-size: 14px }
    .bar { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; margin: 8px 0 }
    .wide { overflow-x: auto } table { width: 100% } td, th { vertical-align: top; text-align: left }
    td.what { min-width: 220px; overflow-wrap: anywhere } td.found { width: 50% } td.found:empty { padding: 0 }
    td.verdict { white-space: nowrap } td.verdict label { margin-right: 10px }
    .fields { display: grid; grid-template-columns: repeat(auto-fill, minmax(190px, 1fr)); gap: 8px }
    .fields label, .reason { display: grid; gap: 2px; font-size: 12.5px } .fields input, .fields select, .reason input { width: 100% }
    .reason { margin-top: 8px }
    .bad { color: var(--bad); font-weight: 600 } ul { margin: 4px 0; padding-left: 18px }
    .effect { margin: 4px 0 } details > summary { cursor: pointer } .created { list-style: none; padding-left: 0 } .created .effect { margin: 0 }
    /* Écran étroit : chaque changement devient un bloc, rien ne sort du champ. */
    @container (max-width: 860px) {
      .plan, .plan tbody, .plan tr, .plan td { display: block; width: auto } .plan thead { display: none }
      .plan tr { border: 1px solid var(--line); border-radius: 8px; margin: 8px 0; padding: 6px } .plan td { border: 0; padding: 4px }
      td.verdict { white-space: normal } td.verdict label { display: inline-block; padding: 4px 0 } td.found, td.what { width: auto; min-width: 0 }
    }
    .before { text-decoration: line-through; color: var(--muted) }
  `,
  template: `
    @if (!sheet() && !published()) {
      <button #opener type="button" class="ghost" [disabled]="busy()" (click)="open()">{{ step().status === 'Prévue' ? 'Constater et publier' : 'Voir le constat' }}</button>
    }
    @if (error() && !sheet()) { <p class="error" role="alert">{{ error() }}</p> }
    @if (published(); as p) {
      <section aria-label="Constat de l'étape">
        <h4 #title tabindex="-1" style="margin:0">@if (step().status === 'Annulée') { Non réalisée · étape annulée, constat du {{ p.on | date: 'dd/MM/yyyy' }} par {{ p.by }} }
          @else { {{ step().status }} · réalisée le {{ p.on | date: 'dd/MM/yyyy' }}, publiée par {{ p.by }} }</h4>
        @if (gaps().length) {
          <h5>Écarts constatés</h5>
          <ul>@for (l of gaps(); track l.changeId) { <li>@if (l.objectId) { <a [routerLink]="['/objets', l.objectId]">{{ label(l.changeId) }}</a> } @else { {{ label(l.changeId) }} } : <b>{{ verdictText(l.verdict) }}</b>. {{ l.reason }}</li> }</ul>
        } @else { <p class="muted small">Tout a été réalisé comme prévu.</p> }
        @if (p.unplanned.length) {
          <h5>Flux ajoutés sans avoir été prévus</h5>
          <ul>@for (u of p.unplanned; track u.id) { <li>{{ u.label }}. {{ u.note }}</li> }</ul>
        }
        @if (p.requests.length) {
          <h5>À corriger dans l'outil d'origine · {{ left().length }} à faire sur {{ p.requests.length }}</h5>
          <table>
            <thead><tr><th>Élément</th><th>Outil d'origine</th><th>Correction</th><th>État</th></tr></thead>
            <tbody>@for (r of p.requests; track $index) {
              <tr><td>@if (r.object) { <a [routerLink]="['/objets', r.elementId]">{{ r.label }}</a> } @else { {{ r.label }} }</td><td>{{ r.master }}</td><td>{{ correction(r) }}</td><td><span class="chip" [class.warn]="!r.done">{{ r.superseded ? 'Remplacé depuis' : !r.done ? 'À faire' : r.here ? 'Écrit ici' : 'Fait' }}</span></td></tr>
            }</tbody>
          </table>
          @if (left().length) { <div class="bar"><button type="button" class="ghost" (click)="copyList()">{{ copied() ? 'Liste copiée' : 'Copier les corrections à faire' }}</button></div> }
        }
        <div class="bar">
          @if (undoable()) { <button type="button" class="ghost" [disabled]="busy()" (click)="undo()">{{ step().status === 'Annulée' ? 'Revenir sur ce constat' : 'Annuler la publication' }}</button>
            <span class="muted small">Possible tant que personne n'a rien modifié depuis. Ensuite, un administrateur restaure la sauvegarde.</span> }
          <button type="button" class="ghost" (click)="close()">Fermer</button>
        </div>
      </section>
    }
    @if (sheet(); as s) {
      <section aria-label="Constat du réalisé">
        <h4 #title tabindex="-1" style="margin:0">Qu'est-ce qui a vraiment été fait ?</h4>
        <p class="muted small">Le plan reste tel quel. L'existant reçoit ce que vous constatez. Rien ne s'écrit avant l'aperçu.</p>
        @for (w of s.warnings; track w) { <p class="issue">{{ w }}</p> }
        <div class="bar">
          <label>Réalisé le (heure de Paris) <input type="date" [value]="on()" (input)="on.set($any($event.target).value); touch()" /></label>
          @if (waiting()) { <button type="button" class="ghost" (click)="rest()">Marquer le reste comme prévu ({{ waiting() }})</button> }
        </div>
        <div class="wide" role="region" aria-label="Changements prévus"><table class="plan">
          <thead><tr><th>Prévu</th><th>Réalisé ?</th><th>Constat</th></tr></thead>
          <tbody>
            @for (row of s.rows; track row.changeId) {
              <tr>
                <td class="what">{{ label(row.changeId) }}
                  @for (p of problems(row.changeId); track p) { <div class="bad small">{{ p }}</div> }
                </td>
                <td class="verdict"><div role="radiogroup" [attr.aria-label]="'Réalisé : ' + label(row.changeId)">
                  @for (v of verdicts(row); track v.key) {
                    <label><input type="radio" [name]="step().id + row.changeId" [checked]="line(row).verdict === v.key" (change)="answer(row, v.key)" /> {{ v.text }}</label>
                  }
                </div></td>
                <td class="found">
                  @if (line(row).verdict === 'différent') {
                    <div class="fields">
                      @for (f of row.fields; track f.key) {
                        <label>{{ f.label }}
                          @if (f.options) {
                            <select (change)="value(row, f.key, $any($event.target).value)">
                              <option value="" [selected]="!shown(row, f)"></option>
                              @if (shown(row, f) && !f.options.includes(shown(row, f))) { <option [value]="shown(row, f)" selected>{{ shown(row, f) }}</option> }
                              @for (o of f.options; track o) { <option [value]="o" [selected]="o === shown(row, f)">{{ o }}</option> }
                            </select>
                          } @else { <input [value]="shown(row, f)" (input)="value(row, f.key, $any($event.target).value)" /> }
                          <span class="muted">{{ f.planned ? 'Prévu : ' + (f.plannedValue || 'vide') : 'Non prévu au plan' }}@if (f.current) { · aujourd'hui : {{ f.current }} }</span>
                        </label>
                      }
                    </div>
                  }
                  @if (line(row).verdict && line(row).verdict !== 'conforme') {
                    <label class="reason">Motif de l'écart<input maxlength="1000" [value]="line(row).reason" (input)="reason(row, $any($event.target).value)" /></label>
                  }
                  @for (i of identities(row.changeId); track i.plannedId) {
                    <label class="reason">Une fiche « {{ i.name }} » existe déjà. Est-ce le même objet ?
                      <select (change)="identity(i.plannedId, $any($event.target).value)">
                        <option value="?" [selected]="choice(i.plannedId) === undefined">Choisir…</option>
                        @for (c of i.cards; track c.id) { <option [value]="'=' + c.id" [selected]="choice(i.plannedId) === c.id">Oui, c'est « {{ c.name }} » ({{ c.source }}, {{ c.status }} · {{ c.hint }})</option> }
                        <option value="=" [selected]="choice(i.plannedId) === ''">Non, ce sont deux objets distincts</option>
                      </select>
                      <span>Ouvrir pour comparer : @for (c of i.cards; track c.id) { <a [routerLink]="['/objets', c.id]" target="_blank">{{ c.name }} · {{ c.hint }}</a>&nbsp; }</span>
                    </label>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table></div>

        @for (f of flows(); track $index; let i = $index) {
          <h5>Flux constaté sans être prévu</h5>
          <div class="fields">
            <div [attr.data-end]="i + '-source'">De @if (f.source; as x) { <b>{{ x.name }}</b> <button type="button" class="ghost" (click)="choose(i, 'source', null)">Changer</button> } @else { <app-object-search placeholder="Objet de départ" [showAll]="false" (picked)="choose(i, 'source', $event)" /> }</div>
            <div [attr.data-end]="i + '-target'">Vers @if (f.target; as x) { <b>{{ x.name }}</b> <button type="button" class="ghost" (click)="choose(i, 'target', null)">Changer</button> } @else { <app-object-search placeholder="Objet d'arrivée" [showAll]="false" (picked)="choose(i, 'target', $event)" /> }</div>
            <label>Nom du flux<input maxlength="160" [value]="f.name" (input)="flow(i, { name: $any($event.target).value })" /></label>
            <label>Protocole<select (change)="flow(i, { protocol: $any($event.target).value })"><option value=""></option>@for (o of protocols(); track o) { <option [value]="o" [selected]="o === f.protocol">{{ o }}</option> }</select></label>
            <label>Pourquoi n'était-il pas prévu ?<input maxlength="1000" [value]="f.note" (input)="flow(i, { note: $any($event.target).value })" /></label>
          </div>
          <button type="button" class="ghost" (click)="drop(i)">Retirer ce flux</button>
        }
        @if (s.flowTypes.length && flows().length < 20) { <div class="bar"><button type="button" class="ghost" (click)="addFlow()">Ajouter un flux non prévu</button></div> }

        @if (plan(); as p) {
          <div role="status"><h5 #outcome tabindex="-1" [class.bad]="p.problems.length">{{ balance(p) }}</h5></div>
          @for (x of problems(null); track x) { <p class="bad">{{ x }}</p> }
          @if (asks().length) {
            <h5>À corriger dans l'outil d'origine, non écrit ici</h5>
            <ul>@for (r of asks(); track $index) { <li>{{ r.label }} · {{ r.master }} · {{ correction(r) }}</li> }</ul>
          }
          @if (created().length && !p.cancelled) {
            <h5>Créations ({{ created().length }})</h5>
            <ul class="created">
              @for (e of created(); track e.id) {
                <li class="effect"><details><summary>{{ e.label }}</summary>
                  <div class="small">@for (c of e.changes; track $index) { @if ($index) { · } <span class="muted">{{ c.field }}</span> {{ c.after || 'vide' }} }</div></details>
                </li>
              }
            </ul>
          }
          @if (changed().length && !p.cancelled) {
            <h5>Modifications et retraits ({{ changed().length }})</h5>
            <ul>
              @for (e of changed(); track e.id) {
                <li class="effect"><b>{{ e.label }}</b> · {{ e.action }}
                  <div class="small">@for (c of e.changes; track $index) { @if ($index) { · } <span class="muted">{{ c.field }}</span> @if (c.before) { <span class="before">{{ c.before }}</span> → } {{ c.after || 'vide' }} }</div>
                </li>
              }
            </ul>
          }
          @for (n of p.notes; track $index) { <p class="muted small">{{ n }}</p> }
        }
        @if (alone()) { <p class="muted small">Vous avez aussi participé à la préparation ou à la décision sur ce scénario. Le journal le dira.</p> }
        @if (error()) { <p #alert tabindex="-1" class="error" role="alert">{{ error() }}</p> }
        <div class="bar">
          @if (plan() && !plan()!.problems.length) {
            <button type="button" [disabled]="busy()" (click)="publish()">{{ plan()!.cancelled ? 'Déclarer l’étape non réalisée' : 'Publier dans l’existant' }}</button>
          } @else {
            <button #check type="button" [disabled]="busy() || waiting() > 0 || !on()" (click)="preview()">Voir l'effet exact</button>
            @if (waiting()) { <span class="muted small">{{ waiting() }} ligne{{ waiting() > 1 ? 's' : '' }} sans réponse.</span> } @else if (!on()) { <span class="muted small">Indiquez la date de réalisation.</span> }
          }
          <button type="button" class="ghost" (click)="close()">Fermer sans publier</button>
        </div>
      </section>
    }
  `,
})
export class PublicationPanel {
  private api = inject(Api);
  scenario = input.required<Scenario>();
  step = input.required<Step>();
  saved = output<void>();
  title = viewChild<ElementRef<HTMLElement>>('title');
  private outcome = viewChild<ElementRef<HTMLElement>>('outcome');
  private alert = viewChild<ElementRef<HTMLElement>>('alert');
  private check = viewChild<ElementRef<HTMLElement>>('check');
  private opener = viewChild<ElementRef<HTMLElement>>('opener');
  private host = inject<ElementRef<HTMLElement>>(ElementRef);
  private unsaved = inject(Unsaved);
  private dirty = computed(() => !!this.sheet() && (!!this.on() || Object.keys(this.lines()).length > 0 || this.flows().length > 0));
  sheet = signal<Sheet | null>(null);
  published = signal<Published | null>(null);
  plan = signal<Plan | null>(null);
  lines = signal<Record<string, Line>>({});
  flows = signal<Flow[]>([]);
  choices = signal<Record<string, string>>({});
  protocols = signal<string[]>([]);
  on = signal('');
  alone = signal(false);
  undoable = signal(false);
  copied = signal(false);
  busy = signal(false);
  error = signal('');
  private protocolKey = '';
  waiting = computed(() => remaining(this.sheet()?.rows ?? [], this.lines()));
  gaps = computed(() => (this.published()?.lines ?? []).filter((l) => l.verdict !== 'conforme'));
  left = computed(() => toCarry(this.published()?.requests ?? []));
  /** Ce que l'aperçu n'écrira pas ici. */
  asks = computed(() => (this.plan()?.requests ?? []).filter((r) => !r.here));
  created = computed(() => (this.plan()?.effects ?? []).filter((e) => e.action === 'créé'));
  changed = computed(() => (this.plan()?.effects ?? []).filter((e) => e.action !== 'créé'));
  balance = balance;
  verdictText = verdictText;

  constructor() {
    effect(() => this.unsaved.set(this, this.dirty()));
    inject(DestroyRef).onDestroy(() => this.unsaved.set(this, false));
  }

  /** Le clavier suit ce qui vient d'apparaître, au lieu de retomber en haut de la page. */
  private focus(target: () => HTMLElement | null | undefined): void { setTimeout(() => target()?.focus()); }

  private get path(): string { return `/scenarios/${encodeURIComponent(this.scenario().id)}/etapes/${encodeURIComponent(this.step().id)}/publication`; }

  private async run(action: () => Promise<void>): Promise<void> {
    this.error.set(''); this.busy.set(true);
    try { await action(); } catch (e) { this.error.set((e as Error).message); this.focus(() => this.alert()?.nativeElement); } finally { this.busy.set(false); }
  }

  open(): Promise<void> { return this.run(() => this.load()); }

  private async load(): Promise<void> {
    const r = await this.api.get(this.path);
    if (r.published) {
      this.published.set(r.published);
      const undo = await this.api.get('/plan/annulation').catch(() => null);
      this.undoable.set(undo?.stepId === this.step().id);
    } else {
      const m = await this.api.get('/metamodel');
      this.protocolKey = m.settings?.flowProtocolKey ?? 'connect.protocol';
      this.protocols.set((m.propertyDefinitions ?? []).find((p: any) => p.key === this.protocolKey)?.allowedValues ?? []);
      this.alone.set(r.samePerson);
      this.sheet.set(r.sheet);
    }
    this.focus(() => this.title()?.nativeElement);
  }

  label(changeId: string): string { return this.step().changes.find((c) => c.id === changeId)?.label ?? changeId; }
  correction(r: MasterRequest): string { return r.field ? `${r.field} : ${r.wanted || '(vide)'}` : 'à retirer'; }
  verdicts(row: Row): { key: Verdict; text: string }[] {
    return [{ key: 'conforme', text: 'Comme prévu' }, ...(row.canDiffer ? [{ key: 'différent' as Verdict, text: 'Autrement' }] : []), { key: 'non réalisé', text: 'Non réalisé' }];
  }
  line(row: Row): Line { return this.lines()[row.changeId] ?? emptyLine(); }
  shown(row: Row, f: Row['fields'][number]): string { return this.line(row).values[f.key] ?? proposed(f); }
  problems(changeId: string | null): string[] { return (this.plan()?.problems ?? []).filter((p) => p.changeId === changeId).map((p) => p.message); }
  identities(changeId: string) { return (this.plan()?.identities ?? this.asked()).filter((i) => i.changeId === changeId); }
  choice(id: string): string | undefined { return this.choices()[id]; }
  private asked = signal<Plan['identities']>([]);

  /** Toute réponse nouvelle périme l'aperçu : on ne publie que ce qui vient d'être montré. */
  touch(): void { if (this.plan()) this.asked.set(this.plan()!.identities); this.plan.set(null); }
  private edit(row: Row, change: Partial<Line>): void { this.lines.update((all) => ({ ...all, [row.changeId]: { ...(all[row.changeId] ?? emptyLine()), ...change } })); this.touch(); }
  answer(row: Row, verdict: Verdict): void { this.edit(row, { verdict }); }
  value(row: Row, key: string, value: string): void { this.edit(row, { values: { ...this.line(row).values, [key]: value } }); }
  reason(row: Row, reason: string): void { this.edit(row, { reason }); }
  rest(): void { for (const r of this.sheet()!.rows) if (!this.line(r).verdict) this.edit(r, { verdict: 'conforme' }); this.focus(() => this.check()?.nativeElement); }
  identity(id: string, value: string): void {
    this.choices.update((all) => { const next = { ...all }; if (value === '?') delete next[id]; else next[id] = value.slice(1); return next; });
    this.touch();
  }
  choose(i: number, end: 'source' | 'target', o: Brief | null): void {
    this.flow(i, { [end]: o ? this.pick(o) : null });
    this.focus(() => this.host.nativeElement.querySelector<HTMLElement>(`[data-end="${i}-${end}"] ${o ? 'button' : 'input'}`));
  }
  pick(o: Brief): { id: string; name: string } { return { id: o.id, name: o.name }; }
  addFlow(): void { this.flows.update((all) => [...all, { source: null, target: null, name: '', protocol: '', note: '' }]); this.touch(); }
  flow(index: number, change: Partial<Flow>): void { this.flows.update((all) => all.map((f, i) => (i === index ? { ...f, ...change } : f))); this.touch(); }
  drop(index: number): void { this.flows.update((all) => all.filter((_, i) => i !== index)); this.touch(); }

  private body(token: string | null) {
    const asked = new Set((this.plan()?.identities ?? this.asked()).map((i) => i.plannedId));
    const identities = Object.fromEntries(Object.entries(this.choices()).filter(([id]) => asked.has(id)));
    return body(this.on(), this.sheet()!.rows, this.lines(), this.flows(), this.sheet()!.flowTypes[0] ?? '', this.protocolKey, identities, token);
  }

  preview(): Promise<void> { return this.run(async () => {
    this.plan.set(await this.api.post<Plan>(this.path + '/apercu', this.body(null)));
    this.focus(() => this.outcome()?.nativeElement);
  }); }

  publish(): Promise<void> {
    return this.run(async () => {
      try { await this.api.post(this.path, this.body(this.plan()!.token)); }
      catch (e) {
        // L'existant a bougé : l'aperçu affiché ne vaut plus, il se relit avant toute écriture.
        if ((e as { status?: number }).status === 409) this.touch();
        throw e;
      }
      this.reset();
      this.saved.emit();
      await this.load();
    });
  }

  undo(): Promise<void> {
    return this.run(async () => {
      await this.api.post('/plan/annulation?etape=' + encodeURIComponent(this.step().id) + '&scenario=' + encodeURIComponent(this.scenario().id), {});
      this.reset();
      this.saved.emit();
      this.focus(() => this.opener()?.nativeElement);
    });
  }

  async copyList(): Promise<void> {
    try { await navigator.clipboard.writeText(asText(this.left())); this.copied.set(true); }
    catch { this.error.set('La copie est refusée par le navigateur. Sélectionnez le tableau à la main.'); }
  }

  private reset(): void {
    this.sheet.set(null); this.published.set(null); this.plan.set(null); this.lines.set({}); this.flows.set([]); this.choices.set({}); this.asked.set([]);
    this.copied.set(false); this.on.set('');
  }
  close(): void {
    if (this.dirty() && !confirm('Abandonner le constat ? Vos réponses seront perdues.')) return;
    this.reset(); this.error.set('');
    this.focus(() => this.opener()?.nativeElement);
  }
}
