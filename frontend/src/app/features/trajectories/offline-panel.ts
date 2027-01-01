import { Component, computed, ElementRef, inject, input, output, signal, viewChild } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Api } from '../../api';
import type { Scenario } from './scenario';
import { balance, choosable, explain, OFFLINE_EXPORT_HELP, OFFLINE_EXPORT_LABEL, OFFLINE_RETURN_LABEL, Review, shown, sorted } from './offline-return';

interface Issued { fileName: string; html: string; password: string; due: string; }
const MAX = 4 * 1024 * 1024;

@Component({
  selector: 'app-offline-panel',
  imports: [DatePipe],
  styles: `
    :host { display: block; margin-top: 10px }
    section { padding: 12px 16px; background: var(--card); border: 1px solid var(--line); border-radius: 8px }
    .bar, .bottom { display: flex; gap: 8px; flex-wrap: wrap; align-items: center }
    .bottom { margin-top: 10px } .password { font: 700 20px ui-monospace, monospace; letter-spacing: .04em; user-select: all }
    .wide { overflow-x: auto } h4:focus { outline: none } table { width: 100% } td, th { vertical-align: top; text-align: left }
    td.text { white-space: pre-wrap; overflow-wrap: break-word; min-width: 120px; max-width: 300px }
    select { max-width: 420px; padding: 6px; font: inherit } .legende { max-width: 900px }
  `,
  template: `
    @if (!issued() && !review()) {
      <p class="muted small legende">{{ offlineExportHelp }}</p>
      <div class="bar">
        <label for="terrain-step-{{ scenario().id }}">Étape emportée</label>
        <select id="terrain-step-{{ scenario().id }}" [value]="stepId()" (change)="selectedStep.set($any($event.target).value)" [disabled]="busy() || !plannedSteps().length">
          @for (st of plannedSteps(); track st.id) { <option [value]="st.id">{{ st.order }}. {{ st.name }}</option> }
        </select>
        <button type="button" class="ghost" [disabled]="busy() || !stepId()" (click)="take()">{{ offlineExportLabel }}</button>
        <button type="button" class="ghost" [disabled]="busy()" (click)="picker().nativeElement.click()">{{ offlineReturnLabel }}</button>
      </div>
      @if (!plannedSteps().length) { <p class="muted small">Aucune étape prévue à emporter.</p> }
    }
    <input #file type="file" accept=".json,application/json" hidden aria-label="Fichier de retour" (change)="open($event)" />
    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
    @if (message()) { <p role="status">{{ message() }}</p> }
    @if (issued(); as i) {
      <section aria-label="Dossier de terrain exporté">
        <h4 style="margin:0">Dossier de terrain prêt · {{ i.fileName }}</h4>
        <p>Mot de passe, affiché une seule fois : <span class="password">{{ i.password }}</span></p>
        <p class="muted small">Transmettez-le par un autre canal que le fichier. À rapporter avant le {{ i.due | date: 'dd/MM/yyyy' }}.
          Sur place, renseignez votre nom et la date d’intervention, puis modifiez les objets, propriétés, flux, vues et positions utiles.</p>
        <div class="bottom">
          <button type="button" (click)="issued.set(null)">J'ai noté le mot de passe</button>
          <button type="button" class="ghost" (click)="download(i)">Enregistrer à nouveau</button>
        </div>
      </section>
    }
    @if (review(); as r) {
      <section aria-label="Comparaison du retour de terrain">
        <h4 #title tabindex="-1" style="margin:0">Retour de « {{ r.scenario || scenario().name }} » · {{ balance(r.rows) }}</h4>
        @if (legacy()) {
          <p class="warn">Ancien fichier 041 : les lignes choisies seront reprises dans le brouillon actuel, sans créer de nouveau brouillon.</p>
        } @else {
          <p class="muted small">Étape « {{ r.step }} ». Auteur déclaré, non vérifié : <strong>{{ r.author }}</strong>. Intervention du {{ r.interventionOn | date: 'dd/MM/yyyy' }}.
            La validation créera un <strong>nouveau brouillon lié</strong> ; le scénario initial et l'existant resteront intacts.</p>
        }
        <p class="small">Rien n'est coché d'avance. Arbitrez chaque ligne, les conflits d'abord.</p>
        @if (rows().length) {
          <div class="wide" tabindex="0" role="region" aria-label="Lignes rapportées"><table>
            <thead><tr><th>Reprendre</th><th>Élément</th><th>Prévu</th><th>Constaté sur site</th><th>Existant actuel</th><th>État</th></tr></thead>
            <tbody>
              @for (row of rows(); track row.key) {
                <tr>
                  <td>@if (choosable(row)) { <input type="checkbox" [checked]="chosen().has(row.key)" (change)="toggle(row.key)" [attr.aria-label]="'Reprendre ' + row.owner + ', ' + row.label" /> }</td>
                  <td>{{ row.owner }}<br /><b>{{ row.label }}</b></td>
                  <td class="text">{{ shown(row, row.start) }}</td>
                  <td class="text">{{ shown(row, row.returned) }}</td>
                  <td class="text">{{ row.state === 'impossible' ? '—' : shown(row, row.current) }}</td>
                  <td><span class="chip" [class.warn]="row.state === 'conflit'">{{ row.state }}</span><div class="muted small">{{ explain(row) }}</div></td>
                </tr>
              }
            </tbody>
          </table></div>
        }
        <div class="bottom">
          <button type="button" [disabled]="busy() || !chosen().size" (click)="apply()">
            {{ legacy() ? 'Reprendre' : 'Créer le brouillon avec' }} {{ chosen().size }} ligne{{ chosen().size > 1 ? 's' : '' }}
          </button>
          <button type="button" class="ghost" (click)="close()">Fermer sans reprendre</button>
        </div>
      </section>
    }
  `,
})
export class OfflinePanel {
  private api = inject(Api);
  scenario = input.required<Scenario>();
  saved = output<string>();
  picker = viewChild.required<ElementRef<HTMLInputElement>>('file');
  title = viewChild<ElementRef<HTMLElement>>('title');
  issued = signal<Issued | null>(null);
  review = signal<Review | null>(null);
  chosen = signal<ReadonlySet<string>>(new Set());
  selectedStep = signal<string | null>(null);
  legacy = signal(false);
  error = signal('');
  message = signal('');
  busy = signal(false);
  plannedSteps = computed(() => this.scenario().steps.filter((s) => s.status === 'Prévue').sort((a, b) => a.order - b.order));
  stepId = computed(() => {
    const selected = this.selectedStep();
    return this.plannedSteps().some((s) => s.id === selected) ? selected! : this.plannedSteps().at(-1)?.id ?? '';
  });
  rows = computed(() => sorted(this.review()?.rows ?? []));
  balance = balance; choosable = choosable; explain = explain; shown = shown;
  readonly offlineExportLabel = OFFLINE_EXPORT_LABEL;
  readonly offlineReturnLabel = OFFLINE_RETURN_LABEL;
  readonly offlineExportHelp = OFFLINE_EXPORT_HELP;
  private content = '';

  private get path(): string { return `/scenarios/${encodeURIComponent(this.scenario().id)}`; }

  private async run(action: () => Promise<void>): Promise<void> {
    this.error.set(''); this.message.set(''); this.busy.set(true);
    try { await action(); } catch (e) { this.error.set((e as Error).message); } finally { this.busy.set(false); }
  }

  take(): Promise<void> {
    return this.run(async () => {
      const issued = await this.api.post<Issued>(this.path + '/terrain/extrait', { stepId: this.stepId() });
      this.issued.set(issued);
      this.download(issued);
    });
  }

  download(i: Issued): void {
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob([i.html], { type: 'application/octet-stream' }));
    a.download = i.fileName;
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 10000);
  }

  open(event: Event): Promise<void> {
    const target = event.target as HTMLInputElement;
    const file = target.files?.[0];
    return this.run(async () => {
      if (!file) return;
      target.value = '';
      if (file.size > MAX) throw new Error('Ce fichier est trop volumineux pour un retour de terrain.');
      this.content = await file.text();
      let version = 0;
      try { version = JSON.parse(this.content).version; } catch { /* le serveur donnera le message de format */ }
      this.legacy.set(version === 1);
      await this.compare();
      setTimeout(() => this.title()?.nativeElement.focus());
    });
  }

  private async compare(): Promise<void> {
    this.chosen.set(new Set());
    const path = this.path + (this.legacy() ? '/retour/comparaison' : '/terrain/retour/comparaison');
    this.review.set(await this.api.post<Review>(path, { file: this.content }));
  }

  toggle(key: string): void {
    this.chosen.update((all) => { const next = new Set(all); if (!next.delete(key)) next.add(key); return next; });
  }

  apply(): Promise<void> {
    return this.run(async () => {
      try {
        const path = this.path + (this.legacy() ? '/retour' : '/terrain/retour');
        const result = await this.api.post<{ written: number; scenarioId?: string }>(path, { file: this.content, token: this.review()!.token, keys: [...this.chosen()] });
        const id = result.scenarioId ?? this.scenario().id;
        const legacy = this.legacy();
        this.close();
        this.message.set(legacy
          ? `${result.written} ligne${result.written > 1 ? 's reprises' : ' reprise'} dans le brouillon actuel (ancien format).`
          : `Nouveau brouillon lié créé avec ${result.written} ligne${result.written > 1 ? 's' : ''}. Le scénario initial et l'existant n'ont pas changé.`);
        this.saved.emit(id);
      } catch (e) {
        if ((e as { status?: number }).status !== 409) throw e;
        try { await this.compare(); } catch (closed) { this.close(); throw closed; }
        throw new Error('Le scénario a changé. La comparaison est à jour, refaites vos choix.');
      }
    });
  }

  close(): void { this.review.set(null); this.content = ''; this.chosen.set(new Set()); this.legacy.set(false); }
}
