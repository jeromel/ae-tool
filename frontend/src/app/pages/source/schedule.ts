import { Component, computed, effect, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Api } from '../../api';
import { Session } from '../../session';
import { SourceState } from './model';

interface Schedule {
  key: string;
  label: string;
  cadence: 'daily' | 'weekly' | 'disabled';
  suspended: boolean;
  nextDueAt: string | null;
  lastRunAt: string | null;
  message: string;
}

export function canSchedule() {
  const session = inject(Session);
  const api = inject(Api);
  return computed(() => session.can('administrateur') && !session.business() && !session.apercu() && !session.statique() && !api.etat);
}

@Component({
  selector: 'app-source-schedule',
  imports: [DatePipe, RouterLink],
  styles: `
    .options { display:grid; gap:14px; justify-items:start; margin:16px 0 }
    .line { display:flex; flex-wrap:wrap; gap:12px; align-items:center }
    label { display:flex; align-items:center; gap:8px }
  `,
  template: `
    <section class="card">
      <h2>Comparaison planifiée</h2>
      <p>AE Tool compare les données tant que le serveur fonctionne. Sur un poste portable, laissez l’application ouverte.
      Les changements restent à valider dans le rapprochement.</p>
      @if (error()) { <p role="alert" class="error">{{ error() }} <button class="link" (click)="load()">Réessayer</button></p> }
      @if (current(); as s) {
        <div class="line">
          <span class="chip" [class.warn]="s.suspended">{{ s.cadence === 'disabled' ? 'Désactivée' : s.suspended ? 'Suspendue' : 'Active' }}</span>
          <strong>{{ s.message }}</strong>
          @if (s.lastRunAt) { <span>Dernier passage le {{ s.lastRunAt | date:'dd/MM/yyyy à HH:mm' }}</span> }
          @if (s.nextDueAt) { <span>Prochain passage le {{ s.nextDueAt | date:'dd/MM/yyyy à HH:mm' }}</span> }
          <a [routerLink]="['/sources', s.key]" [queryParams]="{ onglet: 'rapprochement' }">Voir le rapprochement</a>
        </div>
        <div class="options">
          <label>Fréquence
            <select [value]="cadence()" (change)="cadence.set($any($event.target).value)" [disabled]="busy()">
              <option value="disabled">Désactivée</option>
              <option value="weekly">Hebdomadaire (conseillée)</option>
              <option value="daily">Quotidienne</option>
            </select>
          </label>
          @if (cadence() !== 'disabled') {
            <label><input type="checkbox" [checked]="dedicated()" (change)="dedicated.set($any($event.target).checked)" />
              Je confirme que cette source utilise un compte dédié à la lecture.</label>
            @if (s.suspended) {
              <label><input type="checkbox" [checked]="resume()" (change)="resume.set($any($event.target).checked)" />
                Je confirme la reprise pour toutes les sources de même origine utilisant ce compte.</label>
            }
          }
          @if (dirty()) { <span>Enregistrez d’abord la connexion et les correspondances.</span> }
          <button type="button" class="btn" [disabled]="busy() || dirty() || (cadence() !== 'disabled' && (!dedicated() || (s.suspended && !resume())))"
            (click)="save(s)">{{ s.suspended && cadence() !== 'disabled' ? 'Reprendre les comparaisons' : 'Enregistrer la fréquence' }}</button>
        </div>
        <p class="muted small">Changer d’origine ou de compte désactive la planification. Pour les accès par jeton, une suspension concerne tous les jetons de la même origine.</p>
        @if (done()) { <p role="status">Planification enregistrée.</p> }
      } @else if (!error()) { <p role="status">Lecture de la planification…</p> }
    </section>
  `,
})
export class ScheduleTab {
  private api = inject(Api);
  private state = inject(SourceState);
  private generation = 0;
  current = signal<Schedule | null>(null);
  cadence = signal<Schedule['cadence']>('disabled');
  dedicated = signal(false);
  resume = signal(false);
  busy = signal(false);
  error = signal('');
  done = signal(false);
  dirty = computed(() => this.state.connectionDirty() || this.state.mappingDirty());

  constructor() { effect(() => { if (this.state.profile()) void this.load(); }); }

  load() {
    const key = this.state.profile()?.key;
    this.current.set(null);
    if (key) return this.request(this.api.get<Schedule>(`/sources/${encodeURIComponent(key)}/schedule`), false);
    return;
  }

  save(s: Schedule) {
    return this.request(this.api.post<Schedule>(`/sources/${encodeURIComponent(s.key)}/schedule`, {
      cadence: this.cadence(), dedicated: this.dedicated(), resume: this.cadence() !== 'disabled' && this.resume(),
    }), true);
  }

  private async request(response: Promise<Schedule>, saving: boolean) {
    const id = ++this.generation;
    this.error.set('');
    this.done.set(false);
    this.busy.set(true);
    try {
      const value = await response;
      if (id !== this.generation) return;
      this.current.set(value);
      this.cadence.set(value.cadence);
      this.resume.set(false);
      this.dedicated.set(false);
      this.done.set(saving);
    } catch (e) {
      if (id === this.generation) this.error.set((e as Error).message);
    } finally { if (id === this.generation) this.busy.set(false); }
  }
}

@Component({
  selector: 'app-scheduled-sources',
  imports: [RouterLink, DatePipe],
  template: `
    @if (error()) { <p role="alert">Comparaisons indisponibles. <button class="link" (click)="load()">Réessayer</button></p> }
    @if (rows().length) {
      <section class="card">
        <h2>Comparaisons planifiées</h2>
        <table>
          <tr><th>Source</th><th>Dernier passage</th><th>Résultat</th><th>Prochain passage</th></tr>
          @for (s of rows(); track s.key) {
            <tr><td><a [routerLink]="['/sources', s.key]" [queryParams]="{ onglet: 'planification' }">{{ s.label }}</a></td>
              <td>{{ (s.lastRunAt | date:'dd/MM/yyyy HH:mm') || 'Aucun' }}</td>
              <td>{{ s.message }}</td><td>{{ s.suspended ? 'Suspendue' : (s.nextDueAt | date:'dd/MM/yyyy HH:mm') }}</td></tr>
          }
        </table>
      </section>
    }
  `,
})
export class ScheduledSources {
  private api = inject(Api);
  rows = signal<Schedule[]>([]);
  error = signal(false);
  constructor() { void this.load(); }
  async load() {
    this.error.set(false);
    try { this.rows.set(await this.api.get<Schedule[]>('/sources/schedules/active')); }
    catch { this.error.set(true); }
  }
}
