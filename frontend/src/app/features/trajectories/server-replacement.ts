import { Component, ElementRef, afterNextRender, computed, inject, input, output, resource, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api } from '../../api';
import { compareFlows, type ServerComparison } from './server-reading';
import type { Scenario } from './scenario';

interface Choice { id: string; name: string; }

function stepPath(scenarioId: string, stepId: string) {
  return `/scenarios/${encodeURIComponent(scenarioId)}/etapes/${encodeURIComponent(stepId)}`;
}

@Component({
  selector: 'app-duplicate-server',
  imports: [FormsModule],
  styles: `
    :host { display: block; margin-top: 6px; }
    .fields { display: flex; flex-wrap: wrap; align-items: end; gap: 8px; }
    label { display: grid; gap: 4px; max-width: 100%; }
    select { max-width: min(32rem, 75vw); }
  `,
  template: `
    @if (!open()) {
      <button type="button" class="ghost" (click)="open.set(true)">Dupliquer un serveur</button>
    } @else {
      <p class="small">La copie reprend le type et les liens. Elle a une nouvelle identité, sans propriétés ni adresse IP copiées.
        L’ancien serveur est retiré de la projection. L’existant reste intact.</p>
      <div class="fields">
        @if (choices.error(); as err) {
          <span role="alert">{{ err.message }}</span>
          <button type="button" (click)="choices.reload()">Réessayer</button>
        } @else if (choices.isLoading()) {
          <span role="status">Recherche des serveurs…</span>
        } @else if (choices.value()?.length) {
          <label>Serveur d’origine
            <select [(ngModel)]="elementId" [disabled]="busy()">
              <option value="">Choisir un serveur</option>
              @for (item of choices.value(); track item.id) {
                <option [value]="item.id">{{ item.name }} @if (duplicates().has(item.name)) { · {{ item.id }} }</option>
              }
            </select>
          </label>
          <label>Nom du nouveau serveur <input [(ngModel)]="name" [disabled]="busy()" maxlength="160" /></label>
          <button type="button" [disabled]="busy() || !elementId || !validName()" (click)="save()">Prévoir le remplacement</button>
        } @else {
          <span>Aucun serveur de l’existant connu à cette étape.</span>
        }
        <button type="button" class="ghost" [disabled]="busy()" (click)="close()">Annuler</button>
      </div>
      @if (error()) { <p role="alert">{{ error() }}</p> }
    }
  `,
})
export class DuplicateServer {
  private api = inject(Api);
  scenario = input.required<Scenario>();
  stepId = input.required<string>();
  saved = output<Scenario>();
  open = signal(false);
  busy = signal(false);
  error = signal('');
  elementId = '';
  name = '';
  private path = computed(() => stepPath(this.scenario().id, this.stepId()));
  choices = resource({
    params: () => this.open() ? this.path() : undefined,
    loader: ({ params }) => this.api.get<Choice[]>(params + '/serveurs'),
  });
  duplicates = computed(() => {
    const seen = new Set<string>(), duplicates = new Set<string>();
    for (const item of this.choices.value() ?? []) {
      if (seen.has(item.name)) duplicates.add(item.name);
      seen.add(item.name);
    }
    return duplicates;
  });

  close() {
    this.open.set(false);
    this.error.set('');
    this.name = this.elementId = '';
  }

  validName() {
    return !!this.name.trim() && this.name.length <= 160 && !/\p{Cc}/u.test(this.name);
  }

  async save() {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const result = await this.api.post<Scenario>(this.path() + '/dupliquer-serveur', { elementId: this.elementId, name: this.name.trim() });
      this.close();
      this.saved.emit(result);
    } catch (e) {
      this.error.set((e as Error).message);
    } finally { this.busy.set(false); }
  }
}

@Component({
  selector: 'app-server-comparison',
  styles: `
    :host { display: block; margin: 8px 0; }
    .scroll { max-height: 32vh; }
    th, td { width: 50%; white-space: normal; overflow-wrap: anywhere; }
    th { vertical-align: top; }
    p { margin: 6px 0; }
  `,
  template: `
    @if (result.error(); as err) {
      <p role="alert">{{ err.message }}</p>
      <button type="button" (click)="result.reload()">Réessayer</button>
    } @else if (result.value(); as data) {
      <p class="small">Applications hébergées et flux du serveur ou de ces applications.
        Les ports de destination viennent des flux, indépendamment des écoutes du récepteur.</p>
      <div class="scroll">
        <table aria-label="Comparaison des serveurs">
          <thead><tr>
            <th scope="col">Existant · {{ data.before.name }}</th>
            <th scope="col">À cette étape · {{ data.after.name }}</th>
          </tr></thead>
          <tbody>
            <tr>
              @for (side of [data.before, data.after]; track $index) {
                <td><strong>Applications · </strong>{{ side.applications.join(', ') || 'Aucune application liée connue' }}</td>
              }
            </tr>
            @for (row of rows(); track row.id) {
              <tr>
                @for (flow of [row.before, row.after]; track $index) {
                  <td>
                    @if (flow) {
                      {{ flow.sourceName }} → {{ flow.targetName }}
                      @if (flow.name) { · {{ flow.name }} }
                      @if (flow.protocol) { · {{ flow.protocol }} }
                      <br><strong>Port de destination · {{ flow.destinationPort || 'Non renseigné' }}</strong>
                    } @else { Flux absent de cette sélection }
                  </td>
                }
              </tr>
            } @empty { <tr><td colspan="2">Aucun flux connu dans cette sélection.</td></tr> }
          </tbody>
        </table>
      </div>
    } @else { <span role="status">Comparaison en cours…</span> }
  `,
})
export class ServerComparisonPanel {
  constructor() {
    const host = inject(ElementRef<HTMLElement>);
    afterNextRender(() => host.nativeElement.scrollIntoView({block: 'center'}));
  }
  private api = inject(Api);
  scenario = input.required<Scenario>();
  stepId = input.required<string>();
  changeId = input.required<string>();
  result = resource({
    params: () => ({ scenario: this.scenario(), step: this.stepId(), change: this.changeId() }),
    loader: ({ params: p }) => this.api.get<ServerComparison>(stepPath(p.scenario.id, p.step) + '/changements/' + encodeURIComponent(p.change) + '/serveur'),
  });
  rows = computed(() => {
    const data = this.result.value();
    return data ? compareFlows(data.before.flows, data.after.flows) : [];
  });
}
