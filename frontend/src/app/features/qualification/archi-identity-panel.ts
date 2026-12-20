import { Component, computed, input, linkedSignal, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SOURCE_LABELS } from '../../api';
import { resolveChoices, type IdentityChoices, type IdentityReview } from './archi-identity';

@Component({
  selector: 'app-archi-identity-panel',
  imports: [RouterLink],
  template: `
    <section class="card" aria-labelledby="identities">
      <h2 id="identities">Vérifier les identités · {{ filename() }}</h2>
      <p class="note" role="status">Import suspendu. Aucune modification enregistrée. Un nom identique ne suffit pas pour reconnaître le même objet.</p>
      <p>Comparez les identifiants et les références. En reliant une fiche, vous conservez ses champs et rattachez les relations et les vues d’Archi à cette fiche. Créez une fiche distincte si les deux objets sont différents.</p>
      <p class="small muted">Une fiche ne peut être retenue qu’une fois. Pour libérer un choix, remettez la ligne en attente. Un autre import annule cette vérification.</p>
      <fieldset [disabled]="busy()">
        <div class="scroll"><table>
          <tr><th>Objet dans Archi</th><th>Décision obligatoire</th></tr>
          @for (item of review().items; track item.id; let i = $index) {
            @let choice = choices().get(item.id);
            <tr>
              <td><b>{{ item.name || '(sans nom)' }}</b> · {{ item.typeLabel }}<br>
                <small>{{ item.id }}</small>
              </td>
              <td>
                <label><input type="radio" [name]="'identity-' + i" [checked]="choice === undefined"
                  (change)="choose(item.id, undefined)"> En attente</label>
                @for (c of item.candidates; track c.id) {
                  @let taken = used().has(c.id) && choice !== c.id;
                  <div class="candidate">
                    <label><input type="radio" [name]="'identity-' + i" [checked]="choice === c.id"
                      [disabled]="taken" (change)="choose(item.id,c.id)">
                      Relier à <b>{{ c.name || '(sans nom)' }}</b> · {{ labels[c.source] || c.source }} · {{ c.id }}
                      @if (taken) { <span class="chip warn">Déjà retenue</span> }
                    </label>
                    <a [routerLink]="['/objets', c.id]" target="_blank" rel="noopener">Ouvrir la fiche ↗</a>
                    <small>{{ c.refs.join(' · ') || 'Aucune référence externe' }}</small>
                  </div>
                }
                <label><input type="radio" [name]="'identity-' + i" [checked]="choice === null"
                  (change)="choose(item.id,null)"> Créer une fiche distincte</label>
              </td>
            </tr>
          }
        </table></div>
        <div class="tools">
          <span role="status">{{ choices().size }} / {{ review().items.length }} décisions prises</span>
          <button type="button" [disabled]="!result()" (click)="submit()">Confirmer et importer</button>
          <button type="button" class="ghost" (click)="cancel.emit()">Annuler l’import</button>
        </div>
      </fieldset>
    </section>
  `,
  styles: [`
    fieldset { border:0; margin:0; padding:0; min-width:0 }
    .scroll { max-height:44vh; overflow:auto }
    th { position:sticky; top:0; background:var(--surface); z-index:1 }
    td { vertical-align:top; overflow-wrap:anywhere }
    td:first-child { width:32% }
    .candidate { margin:6px 0 }
    label { cursor:pointer }
    a { margin-left:8px }
    small { display:block; color:var(--muted) }
    .tools { margin:12px 0 0 }
  `],
})
export class ArchiIdentityPanel {
  readonly review = input.required<IdentityReview>();
  readonly filename = input.required<string>();
  readonly busy = input(false);
  readonly cancel = output<void>();
  readonly confirm = output<IdentityChoices>();
  readonly labels = SOURCE_LABELS;
  readonly choices = linkedSignal({source:this.review, computation: () => new Map<string,string | null>()});
  readonly used = computed(() => new Set(this.choices().values()));
  readonly result = computed(() => resolveChoices(this.review(),this.choices()));

  choose(id: string, value: string | null | undefined) {
    if (this.busy() || (value && this.used().has(value))) return;
    const next = new Map(this.choices());
    if (value === undefined) next.delete(id);
    else next.set(id, value);
    this.choices.set(next);
  }

  submit() {
    const result = this.result();
    if (!this.busy() && result) this.confirm.emit(result);
  }
}
