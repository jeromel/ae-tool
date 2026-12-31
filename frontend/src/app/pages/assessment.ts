import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../api';
import { RetryNotice } from '../design-system/molecules/retry-notice';
import { Session } from '../session';

/** Notation d'une application : preuves par sous-critère, déclencheurs rouges, décision retenue. Le résultat est calculé par le serveur. */
@Component({
  imports: [RetryNotice, RouterLink],
  styles: `
    fieldset { border: 0; padding: 0; margin: 0; min-width: 0; }
    .stat .result-label { font-size: 1.1rem; }
    .criterion-heading h2 { margin: 0; }
    .criterion-hint { margin: 0 0 8px; }
    .reference { width: 100%; }
  `,
  template: `
    <h1>Notation@if (name()) { · {{ name() }} }</h1>
    @if (session.statique()) {
      <p class="note">La notation est indisponible dans cette publication.</p>
    } @else if (loadError()) {
      <app-retry-notice [message]="loadError()" (retry)="load(id())" />
    } @else if (!a()) {
      <p role="status">Chargement de la notation…</p>
    }
    @if (a(); as a) {
      <div class="tools sticky">
        <a class="btn ghost" [routerLink]="['/objets', id()]">Ouvrir la fiche de l’application</a>
        @if (canEdit()) {
          <button type="button" [disabled]="!dirty() || saving()" (click)="save()">Enregistrer et recalculer</button>
          <span role="status">
            @if (saving()) { Enregistrement… }
            @else if (saved()) { <span class="chip ok">Enregistré</span> }
            @else if (dirty()) { <span class="muted">Modifications non enregistrées</span> }
          </span>
        } @else {
          <span class="muted">Lecture seule</span>
        }
        @if (saveError()) { <span class="error" role="alert">{{ saveError() }}</span> }
      </div>
      @if (result(); as r) {
        <div class="stats">
          @for (c of grid().criteria; track c.code) {
            <div class="stat">
              <b>{{ r.notes[c.code] ?? '–' }}</b><span>{{ c.code }} · {{ c.label }}
                @if (r.rates[c.code] !== null && r.rates[c.code] !== undefined) { ({{ pct(r.rates[c.code]) }}) }</span>
            </div>
          }
          <div class="stat"><b>{{ r.mastery ?? '–' }}</b><span>maîtrise technique</span></div>
          <div class="stat" [class.alert]="r.computedDecision === 'À instruire'"><b class="result-label">{{ r.computedDecision ?? '–' }}</b><span>décision calculée</span></div>
          <div class="stat" [class.alert]="r.priority === 'Haute'"><b class="result-label">{{ r.priority ?? '–' }}</b><span>priorité @if (r.urgency !== null) { (U = {{ r.urgency }}) }</span></div>
        </div>
        <div class="card">
          <b>Contrôle :</b> {{ r.control }}
          @if (r.missing.length) { · <span class="muted">à collecter : {{ r.missing.join(' ; ') }}</span> }
          @if (r.securityAction) { · action sécurité : <span class="chip warn">{{ r.securityAction }}</span> }
          @if (r.heritageAction) { · action patrimoine : <span class="chip info">{{ r.heritageAction }}</span> }
        </div>
      }
      <fieldset [disabled]="!canEdit() || saving()">
      <div class="card">
        <h2>Validation métier et décision</h2>
        <dl class="kv">
          <dt><label for="notation-cm">Criticité métier (CM)</label></dt>
          <dd>
            <select id="notation-cm" aria-describedby="notation-cm-aide" (change)="a.cm = num($any($event.target).value); touch()">
              <option value="" [selected]="a.cm === null">À valider</option>
              @for (v of [1, 2, 3, 4]; track v) { <option [value]="v" [selected]="a.cm === v">{{ v }}</option> }
            </select>
            <span class="muted small" id="notation-cm-aide"> 1 confort · 2 support opérationnel · 3 impact financier, réglementaire ou client sous 48 h · 4 sécurité ou continuité du transport</span>
          </dd>
          <dt><label for="notation-besoin">Besoin maintenu ?</label></dt>
          <dd>
            <select id="notation-besoin" (change)="a.need = $any($event.target).value; touch()">
              @for (v of ['Oui', 'Non', 'À confirmer']; track v) { <option [selected]="a.need === v">{{ v }}</option> }
            </select>
          </dd>
          <dt><label for="notation-patrimoine">Enjeu patrimonial à traiter ?</label></dt>
          <dd>
            <select id="notation-patrimoine" (change)="a.heritageStake = $any($event.target).value; touch()">
              @for (v of ['Oui', 'Non', 'À confirmer']; track v) { <option [selected]="a.heritageStake === v">{{ v }}</option> }
            </select>
          </dd>
          <dt><label for="notation-decision">Décision retenue en comité</label></dt>
          <dd>
            <select id="notation-decision" (change)="a.retainedDecision = $any($event.target).value || null; touch()">
              <option value="" [selected]="!a.retainedDecision">Non décidée</option>
              @for (v of decisions(); track v) { <option [selected]="a.retainedDecision === v">{{ v }}</option> }
            </select>
          </dd>
          <dt><label for="notation-justification">Justification</label></dt>
          <dd><textarea id="notation-justification" [value]="a.justification ?? ''" (input)="a.justification = $any($event.target).value; touch()"></textarea></dd>
        </dl>
      </div>
      @for (c of grid().criteria; track c.code) {
        <div class="card">
          <div class="tools criterion-heading">
            <h2>{{ c.code }} · {{ c.label }}</h2>
            <span class="muted small">noté par : {{ c.scoredBy }}</span>
            <label class="right">Déclencheur rouge
              <select [attr.aria-label]="'Déclencheur rouge · ' + c.label" (change)="a.redTriggers[c.code] = $any($event.target).value; touch()">
                @for (v of ['NC', 'Non', 'Oui']; track v) { <option [selected]="a.redTriggers[c.code] === v">{{ v }}</option> }
              </select>
            </label>
          </div>
          <p class="muted small criterion-hint">Rouge si : {{ c.redTrigger }}</p>
          <div class="scroll"><table>
            <tr><th>Sous-critère</th><th class="num">Poids</th><th>Preuve attendue</th><th>Preuve</th><th style="width: 34%">Référence / justification (obligatoire)</th></tr>
            @for (s of c.subCriteria; track s.label) {
              @if (evidence(c.code, s.label); as e) {
                <tr>
                  <td>{{ s.label }}</td><td class="num">{{ s.weight }}</td><td class="muted">{{ s.expectedEvidence }}</td>
                  <td>
                    <select [attr.aria-label]="'Preuve · ' + s.label" (change)="e.value = $any($event.target).value; touch()">
                      @for (v of values; track v.value) { <option [value]="v.value" [selected]="e.value === v.value">{{ v.label }}</option> }
                    </select>
                  </td>
                  <td><input type="text" class="reference" [attr.aria-label]="'Référence ou justification · ' + s.label" [value]="e.reference ?? ''" (input)="e.reference = $any($event.target).value; touch()" /></td>
                </tr>
              }
            }
          </table></div>
        </div>
      }
      </fieldset>
    }
  `,
})
export class AssessmentPage {
  private api = inject(Api);
  private loadVersion = 0;
  session = inject(Session);
  id = input.required<string>();
  name = signal('');
  a = signal<any>(null);
  result = signal<any>(null);
  grid = signal<any>({ criteria: [] });
  decisions = signal<string[]>([]);
  dirty = signal(false);
  saved = signal(false);
  saving = signal(false);
  loadError = signal('');
  saveError = signal('');
  private editable = signal(false);
  canEdit = computed(() => this.editable() && this.session.can('contributeur') && !this.session.apercu() && !this.session.statique() && !this.api.etat);

  values = [
    { value: 'NC', label: 'NC · non connu' },
    { value: '0', label: '0 · absent, non conforme, non testé' },
    { value: '0.5', label: '0,5 · partiel, ancien, non validé' },
    { value: '1', label: '1 · présent, à jour, démontré' },
    { value: 'N/A', label: 'N/A · non applicable' },
  ];

  constructor() {
    effect(() => { void this.load(this.id()); });
  }

  async load(id: string): Promise<void> {
    const version = ++this.loadVersion;
    this.name.set('');
    this.a.set(null);
    this.loadError.set('');
    this.saveError.set('');
    this.saved.set(false);
    this.dirty.set(false);
    this.saving.set(false);
    if (this.session.statique()) return;
    try {
      const [d, object] = await Promise.all([this.api.get(`/portfolio/${id}`), this.api.get(`/objects/${id}`)]);
      if (version !== this.loadVersion) return;
      this.name.set(object.brief.name);
      this.editable.set(!object.object.archived && (object.scorable || object.hasAssessment));
      this.result.set(d.result);
      this.grid.set(d.grid);
      this.decisions.set(d.grid.decisions);
      this.a.set(d.assessment);
    } catch (e) {
      if (version === this.loadVersion) this.loadError.set((e as Error).message);
    }
  }

  evidence(code: string, label: string): any {
    return this.a().evidences.find((e: any) => e.code === code && e.subCriterion === label);
  }

  num(v: string): number | null {
    return v === '' ? null : Number(v);
  }

  pct(rate: number): string {
    return Math.round(rate * 100) + ' %';
  }

  touch(): void {
    this.dirty.set(true);
    this.saved.set(false);
  }

  async save(): Promise<void> {
    if (!this.canEdit() || !this.dirty() || this.saving()) return;
    const version = this.loadVersion;
    this.saveError.set('');
    this.saving.set(true);
    try {
      const d = await this.api.put(`/portfolio/${this.id()}`, this.a());
      if (version !== this.loadVersion) return;
      this.a.set(d.assessment);
      this.result.set(d.result);
      this.dirty.set(false);
      this.saved.set(true);
    } catch (e) {
      if (version === this.loadVersion) this.saveError.set((e as Error).message);
    } finally {
      if (version === this.loadVersion) this.saving.set(false);
    }
  }
}
