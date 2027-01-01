import { Component, computed, ElementRef, inject, input, output, signal, viewChild } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Api } from '../../api';
import type { Scenario } from './scenario';
import { balance, choosable, explain, OFFLINE_EXPORT_HELP, OFFLINE_EXPORT_LABEL, OFFLINE_RETURN_LABEL, Review, shown, sorted } from './offline-return';

interface Issued { fileName: string; html: string; password: string; due: string; }

/** Plafond du serveur pour un fichier de retour. */
const MAX = 4 * 1024 * 1024;

/** Emporter un scénario en brouillon et trier ce qui revient (041). Rien n'est coché d'avance. */
@Component({
  selector: 'app-offline-panel',
  imports: [DatePipe],
  styles: `
    :host { display: block; margin-top: 10px }
    section { padding: 12px 16px; background: var(--card); border: 1px solid var(--line); border-radius: 8px }
    .bar { display: flex; gap: 8px; flex-wrap: wrap }
    .password { font: 700 20px ui-monospace, monospace; letter-spacing: .04em; user-select: all }
    .wide { overflow-x: auto } h4:focus { outline: none }
    table { width: 100% } td, th { vertical-align: top; text-align: left }
    td.text { white-space: pre-wrap; overflow-wrap: break-word; min-width: 110px; max-width: 320px }
    .bottom { display: flex; gap: 8px; align-items: center; margin-top: 10px; flex-wrap: wrap }
  `,
  template: `
    @if (!issued() && !review()) {
      <p class="muted small">{{ offlineExportHelp }}</p>
      <div class="bar">
        <button type="button" class="ghost" [disabled]="busy()" (click)="take()">{{ offlineExportLabel }}</button>
        <button type="button" class="ghost" [disabled]="busy()" (click)="picker().nativeElement.click()">{{ offlineReturnLabel }}</button>
      </div>
    }
    <input #file type="file" accept=".json,application/json" hidden aria-label="Fichier de retour" (change)="open($event)" />
    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
    @if (message()) { <p role="status">{{ message() }}</p> }
    @if (issued(); as i) {
      <section aria-label="Constat hors ligne exporté">
        <h4 style="margin:0">Constat hors ligne enregistré · {{ i.fileName }}</h4>
        <p class="muted small">{{ offlineExportHelp }}</p>
        <p>Mot de passe, affiché une seule fois : <span class="password">{{ i.password }}</span></p>
        <p class="muted small">Transmettez-le par un autre canal que le fichier. À rapporter avant le {{ i.due | date: 'dd/MM/yyyy' }}.
          Le fichier contient ce scénario et le nom des éléments qu'il cite, y compris dans les descriptions et les notes.</p>
        <div class="bottom">
          <button type="button" (click)="issued.set(null)">J'ai noté le mot de passe</button>
          <button type="button" class="ghost" (click)="download(i)">Enregistrer à nouveau</button>
        </div>
      </section>
    }
    @if (review(); as r) {
      <section aria-label="Tri du retour">
        <h4 #title tabindex="-1" style="margin:0">Retour du constat hors ligne · {{ balance(r.rows) }}</h4>
        <p class="muted small">@if (r.author) { Auteur déclaré, non vérifié : {{ r.author }}. } Cochez ce que vous reprenez. Seul ce brouillon change, le SI existant reste intact.</p>
        @if (rows().length) {
          <div class="wide" tabindex="0" role="region" aria-label="Lignes rapportées"><table>
            <thead><tr><th>Reprendre</th><th>Élément</th><th>Au départ</th><th>Aujourd'hui</th><th>Rapporté</th><th>État</th></tr></thead>
            <tbody>
              @for (row of rows(); track row.key) {
                <tr>
                  <td>@if (choosable(row)) { <input type="checkbox" [checked]="chosen().has(row.key)" (change)="toggle(row.key)" [attr.aria-label]="'Reprendre ' + row.owner + ', ' + row.label" /> }</td>
                  <td>{{ row.owner }}<br /><b>{{ row.label }}</b></td>
                  <td class="text">{{ shown(row, row.start) }}</td>
                  <td class="text">{{ row.state === 'impossible' ? '—' : shown(row, row.current) }}</td>
                  <td class="text">{{ shown(row, row.returned) }}</td>
                  <td><span class="chip" [class.warn]="row.state === 'conflit'">{{ row.state }}</span><div class="muted small">{{ explain(row) }}</div></td>
                </tr>
              }
            </tbody>
          </table></div>
        }
        <div class="bottom">
          <button type="button" [disabled]="busy() || !chosen().size" (click)="apply()">Reprendre {{ chosen().size }} ligne{{ chosen().size > 1 ? 's' : '' }}</button>
          <button type="button" class="ghost" (click)="close()">Fermer sans reprendre</button>
        </div>
      </section>
    }
  `,
})
export class OfflinePanel {
  private api = inject(Api);
  scenario = input.required<Scenario>();
  saved = output<void>();
  picker = viewChild.required<ElementRef<HTMLInputElement>>('file');
  title = viewChild<ElementRef<HTMLElement>>('title');
  issued = signal<Issued | null>(null);
  review = signal<Review | null>(null);
  chosen = signal<ReadonlySet<string>>(new Set());
  error = signal('');
  message = signal('');
  busy = signal(false);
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
      const issued = await this.api.post<Issued>(this.path + '/extrait', {});
      this.issued.set(issued);
      this.download(issued);
    });
  }

  download(i: Issued): void {
    // Jamais ouverte depuis l'outil : son script tournerait dans la session en cours.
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
      if (file.size > MAX) throw new Error('Ce fichier est trop volumineux pour un retour hors ligne.');
      this.content = await file.text();
      await this.compare();
      setTimeout(() => this.title()?.nativeElement.focus());
    });
  }

  private async compare(): Promise<void> {
    this.chosen.set(new Set());
    this.review.set(await this.api.post<Review>(this.path + '/retour/comparaison', { file: this.content }));
  }

  toggle(key: string): void {
    this.chosen.update((all) => { const next = new Set(all); if (!next.delete(key)) next.add(key); return next; });
  }

  apply(): Promise<void> {
    return this.run(async () => {
      try {
        const { written } = await this.api.post<{ written: number }>(this.path + '/retour', { file: this.content, token: this.review()!.token, keys: [...this.chosen()] });
        this.close();
        this.message.set(`${written} ligne${written > 1 ? 's reprises' : ' reprise'} dans le brouillon.`);
        this.saved.emit();
      } catch (e) {
        // Le scénario a bougé : la comparaison affichée ne vaut plus, elle se refait avant tout nouveau choix.
        if ((e as { status?: number }).status !== 409) throw e;
        try { await this.compare(); } catch (closed) { this.close(); throw closed; }
        throw new Error('Le scénario a changé. La comparaison est à jour, refaites vos choix.');
      }
    });
  }

  close(): void { this.review.set(null); this.content = ''; this.chosen.set(new Set()); }
}
