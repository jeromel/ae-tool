import { Component, ElementRef, inject, input, output, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Api } from '../api';

interface Review {
  name: string;
  version: string;
  fields: {key: string; value: string | null}[];
  history: {at: string; user: string; changes: {field: string; before: string; after: string}[]}[];
}

@Component({
  selector: 'app-field-return',
  imports: [DatePipe, FormsModule],
  styles: `
    :host {display:block;margin:.4rem 0}
    section {padding:12px;background:var(--card);border:1px solid var(--line);border-radius:8px}
    .row {display:flex;gap:12px;flex-wrap:wrap;align-items:end;margin:8px 0}
    label {display:grid;gap:4px}
    p {overflow-wrap:anywhere}
  `,
  template: `
    <button class="ghost" type="button" [disabled]="busy()" (click)="review() ? close() : load()">
      {{review() ? 'Fermer le retour' : 'Examiner le retour terrain'}}
    </button>
    @if (error()) { <p role="alert">{{error()}}</p> }
    @if (review(); as r) {
      <section>
        <strong>Remplaçant prévu · {{r.name}}</strong>
        <p>Le constat ajuste le scénario à partir de cette étape. Le SI existant reste inchangé.</p>
        <div class="row">
          <label>Nom constaté <input [(ngModel)]="name" maxlength="160"></label>
          @if (r.fields.length) {<label>Propriété à vérifier
            <select [ngModel]="key" (ngModelChange)="choose($event)">
              <option value="">Aucune</option>
              @for (f of r.fields; track f.key) {<option [value]="f.key">{{f.key}}</option>}
            </select>
          </label>}
          @if (key) {<label>Valeur constatée <input [(ngModel)]="value" maxlength="500"></label>}
        </div>
        @if (name.trim() !== r.name) { <p>Nom · {{r.name}} → {{name.trim()}}</p> }
        @if (key) { <p>{{key}} · {{before || 'Non renseigné'}} → {{value.trim()}}</p> }
        <button type="button" class="primary" (click)="save()" [disabled]="busy() || !name.trim() || (key && !value.trim())">
          {{name.trim() !== r.name || (key && value.trim() !== before) ? 'Appliquer les écarts au scénario' : 'Confirmer le constat conforme'}}
        </button>
        <h4>Historique des retours · 50 derniers</h4>
        @for (entry of r.history; track $index) {
          <p>{{entry.at | date:'dd/MM/yyyy HH:mm'}} · {{entry.user}}
            @for (item of entry.changes; track $index) {
              <br>{{item.field}} · {{item.before || 'Non renseigné'}} → {{item.after}}
            } @empty { · Conforme }
          </p>
        } @empty { <p>Aucun retour enregistré.</p> }
      </section>
    }
  `
})
export class FieldReturn {
  scenarioId = input.required<string>();
  stepId = input.required<string>();
  changeId = input.required<string>();
  saved = output<void>();
  private api = inject(Api);
  private host = inject(ElementRef<HTMLElement>);
  review = signal<Review | null>(null);
  error = signal('');
  busy = signal(false);
  name = ''; key = ''; value = ''; before = '';
  private get path() {
    return '/retours-terrain/' + [this.scenarioId(), this.stepId(), this.changeId()].map(encodeURIComponent).join('/');
  }
  choose(key: string) {
    this.key = key;
    this.value = this.before = this.review()?.fields.find(f => f.key === key)?.value ?? '';
  }
  close() { this.review.set(null); this.error.set(''); }
  async load() {
    this.close();
    this.busy.set(true);
    try {
      const r = await this.api.get<Review>(this.path);
      this.review.set(r);
      this.name = r.name;
      this.choose('');
      requestAnimationFrame(() => this.host.nativeElement.scrollIntoView({block: 'nearest'}));
    } catch (e) { this.error.set((e as Error).message); }
    finally { this.busy.set(false); }
  }
  async save() {
    this.busy.set(true);
    try {
      await this.api.post(this.path, {version: this.review()?.version, name: this.name, key: this.key, value: this.value});
      this.saved.emit();
      await this.load();
    } catch (e) {
      this.close();
      this.error.set((e as Error).message);
    } finally { this.busy.set(false); }
  }
}
