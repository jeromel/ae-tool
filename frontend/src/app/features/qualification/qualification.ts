import { Component, computed, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { fields, suggest, valid, type ElementRow, type Rule } from './rules';

@Component({
  selector: 'app-qualification',
  imports: [FormsModule],
  styles: [`
    details { margin:12px 0; padding:14px; border:1px solid var(--border,#daddea); border-radius:10px }
    summary {cursor:pointer;font-weight:600;color:var(--accent)}
    .row {display:flex;align-items:center;gap:8px;flex-wrap:wrap;margin:8px 0}
    select,input {max-width:290px}
    .scroll {overflow:auto;max-height:300px}
    .error {overflow-wrap:anywhere}
  `],
  template: `
    <details [open]="!drawing()">
      <summary>Qualifier par règles · {{ results().length }} correspondances sur {{ rows().length }} éléments</summary>
      <p class="small">Les règles proposent un type. Vérifiez les indices avant de retenir un résultat.
        @if (drawing()) { Les liens déjà proposés restent à examiner dans le tableau du dessin. }
      </p>
      <div class="row">
        <label class="btn ghost">Charger un profil<input type="file" hidden accept=".json" (change)="load($event)"></label>
        <button type="button" class="ghost" [disabled]="!rules().length" (click)="save()">Exporter les règles</button>
      </div>
      @if (error()) { <p class="error">{{error()}}</p> }
      @for (rule of rules(); track $index; let index = $index) {
        <div class="row small"><b>{{label(rule.typeKey)}}</b>
          @for (c of rule.conditions; track $index; let first = $first) {
            @if (!first) { {{rule.all ? ' ET ' : ' OU '}} } {{c.field}} {{c.op}} « {{c.value}} »
          }
          <button type="button" class="ghost" (click)="remove(index)">Retirer</button>
        </div>
      }
      <div class="row">Si
        <select aria-label="Combiner les conditions" [(ngModel)]="draft.all">
          <option [ngValue]="true">toutes les conditions sont remplies</option>
          <option [ngValue]="false">au moins une condition est remplie</option>
        </select>
        <button type="button" class="ghost" [disabled]="draft.conditions.length >= 20" (click)="add()">+ Condition</button>
      </div>
      @for (c of draft.conditions; track c; let index = $index) {
        <div class="row">
          <select aria-label="Champ source" [(ngModel)]="c.field">
            @for (k of keys(); track k) { <option [value]="k">{{k}}</option> }
          </select>
          <select aria-label="Comparaison" [(ngModel)]="c.op"><option>=</option><option>contient</option><option>commence par</option></select>
          <input aria-label="Valeur recherchée" placeholder="Valeur recherchée" [(ngModel)]="c.value">
          @if (draft.conditions.length > 1) { <button type="button" class="ghost" (click)="draft.conditions.splice(index,1)">Retirer</button> }
        </div>
      }
      <div class="row">Proposer
        <select aria-label="Type cible" [(ngModel)]="draft.typeKey">
          <option value="">Choisir un type…</option>
          @for (t of types(); track t.key) { <option [value]="t.key">{{t.label}}</option> }
        </select>
        <button type="button" [disabled]="!valid(draft) || rules().length >= 100" (click)="simulate()">Ajouter et simuler</button>
      </div>
      @if (rules().length && !results().length) { <p>Aucun élément ne satisfait les règles.</p> }
      @if (results().length) {
        <div class="scroll"><table>
          <tr><th>Élément</th><th>Indices du fichier</th><th>Proposition à valider</th></tr>
          @for (r of results(); track r.item.key) {
            <tr><td><b>{{r.item.label || '(sans nom)'}}</b><div class="small">{{r.item.page}} · {{r.item.key}}</div></td>
              <td class="small">{{r.detail}}</td>
              <td>
                @if (r.hits.length > 1) { <b>Plusieurs types possibles</b> }
                @for (hit of r.hits; track hit.typeKey) {
                  <div class="row">
                    <button type="button" class="ghost" [disabled]="!r.item.label || r.item.proposal === 'lier'"
                      (click)="choose(r.item.key,hit.typeKey)">{{drawing() ? 'Préparer la création' : 'Retenir'}} · {{label(hit.typeKey)}}</button>
                    <span class="small">{{hit.reason}}</span>
                  </div>
                }
                @if (r.item.proposal === 'lier') { Lien proposé, examinez la fiche avant de créer. }
                @if (!drawing() && accepted().has(r.item.key)) { Élément retenu dans la liste ci-dessous. }
              </td>
            </tr>
          }
        </table></div>
      }
    </details>
  `,
})
export class Qualification {
  rows = input.required<ElementRow[]>();
  types = input.required<{key:string;label:string}[]>();
  drawing = input(false);
  accept = output<{key:string;typeKey:string}>();
  rules = model<Rule[]>([]);
  accepted = input<ReadonlySet<string>>(new Set());
  error = signal('');
  valid = valid;
  draft = this.empty();
  keys = computed(() => [...new Set(['Nom', 'Toute propriété', ...this.rows().flatMap(i => Object.keys(fields(i)))])]);
  results = computed(() => {
    const rules = this.rules();
    if (!rules.length) return [];
    return this.rows().flatMap(item => {
      const hits = suggest(item, rules);
      const detail = Object.entries(fields(item)).filter(([k,v]) => v && k !== 'Nom' && k !== 'Page')
        .map(([k,v]) => k.replace(/^Propriété · /,'') + ' = ' + v).join(' · ');
      return hits.length ? [{item,hits,detail}] : [];
    });
  });
  label(key:string) { return this.types().find(t => t.key === key)?.label ?? key; }
  empty(): Rule { return {all:true, typeKey:'', conditions:[{field:'Nom',op:'contient',value:''}]}; }
  add() { this.draft.conditions.push({field:'Concept',op:'=',value:''}); }
  remove(index:number) { this.rules.update(list => list.filter((_,i) => i !== index)); }
  simulate() {
    this.rules.update(list => [...list,this.draft]);
    this.draft = this.empty();
  }
  choose(key:string,typeKey:string) {
    this.accept.emit({key,typeKey});

  }
  save() {
    const link = document.createElement('a');
    link.href = URL.createObjectURL(new Blob([JSON.stringify({version:1,rules:this.rules()},null,2)],{type:'application/json'}));
    link.download = 'qualification.json';
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href),1000);
  }
  async load(event:Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    input.value = '';
    this.error.set('');
    try {
      if (file.size > 200000) throw Error();
      const p = JSON.parse(await file.text());
      if (p.version !== 1 || !Array.isArray(p.rules) || p.rules.length > 100 ||
          !p.rules.every((r:Rule) => valid(r) && this.types().some(t => t.key === r.typeKey))) throw Error();
      this.rules.set(p.rules);
    } catch { this.error.set('Profil illisible, trop volumineux ou incompatible avec les types du métamodèle.'); }
  }
}
