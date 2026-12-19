import { Component, computed, inject, signal } from '@angular/core';
import { Qualification } from './qualification';
import { enrich, readArchi } from './archi-xml';
import { Api } from '../../api';

interface Meta {
  objectTypes: {archived?: boolean; key: string; label: string}[];
  transcoding: {
    typeMarkerProperty: string;
    elements: {archimateType: string; typeKey: string; whenProperty?: string; whenValue?: string}[];
  };
}

@Component({
  selector: 'app-archi',
  imports: [Qualification],
  template: `
    <details class="card">
      <summary>Préqualifier un modèle Archi avant import (facultatif)</summary>
      <p>Choisissez un XML Open Exchange 3. Le fichier reste dans ce navigateur. Changer de fichier ou quitter cet écran efface les validations locales.</p>
      <input type="file" accept=".xml" aria-label="Modèle à préqualifier" [disabled]="loading()" (change)="load($event)" />
      @if (loading()) { <p role="status">Lecture du modèle…</p> }
      @if (model()) {
        <p>{{rows().length}} éléments · {{marked()}} portent déjà un marqueur de type reconnu.
          Pour poursuivre plus tard, rechargez la copie enrichie.</p>
        <label><input type="checkbox" [checked]="skip()" (change)="skip.set($any($event.target).checked)"> Masquer les types déjà marqués</label>
        <app-qualification [accepted]="accepted()" [rows]="scope()" [types]="types()" (accept)="accept($event)" />
        <details>
          <summary>Rechercher et qualifier manuellement</summary>
          <input type="search" placeholder="Nom, concept ou identifiant" [value]="query()" (input)="query.set($any($event.target).value)" />
          <p>Les 30 premiers résultats sont affichés. Affinez la recherche au besoin.</p>
          <table>
            @for (r of manual(); track r.key) {
              <tr><td>{{r.label}}<br><small>{{r.key}}</small></td><td>{{r.concept}}</td>
                <td><select #type (change)="0" [attr.aria-label]="'Type de ' + r.label">
                  <option value="">Choisir un type…</option>
                  @for (t of types(); track t.key) { <option [value]="t.key">{{t.label}}</option> }
                </select></td>
                <td><button type="button" [disabled]="!type.value" (click)="accept({key:r.key,typeKey:type.value})">Retenir</button></td>
              </tr>
            }
          </table>
        </details>
        @if (choices().length) {
          <h3>Copie enrichie · {{ choices().length }} élément(s) validé(s)</h3>
          <label>Propriété texte <input [value]="property()" (input)="property.set($any($event.target).value)" /></label>
          <p>Le marqueur configuré « {{ marker() }} » attend la clé du type. Pour une autre propriété, vérifiez les conditions dans Métamodèle › Transcodification ArchiMate. Un marqueur existant peut primer sur ces conditions.</p>
          <div class="scroll"><table>
            <tr><th>Élément</th><th>Type validé</th><th>Avant</th><th>Valeur à écrire</th><th>Correspondance</th><th></th></tr>
            @for (c of choices(); track c.key) {
              <tr><td>{{ c.label }} · {{ c.key }}</td><td>{{ c.typeKey }}</td><td>{{ c.before ?? '—' }}</td>
                <td><input [attr.aria-label]="'Valeur pour ' + c.label" [value]="c.value" (input)="edit(c, $any($event.target).value)" /></td>
                <td>{{ c.hint }}</td>
                <td><button class="btn ghost" (click)="remove(c.key)">Retirer</button></td></tr>
            }
          </table></div>
          <p>La copie conserve tout le modèle et remplace les valeurs indiquées uniquement pour les éléments validés. L’import reste séparé et peut conserver le type d’une fiche existante.</p>
          <button type="button" (click)="download()" [disabled]="invalid()">Télécharger la copie XML</button>
        }
      }
      @if (error()) { <p role="alert" class="error">{{ error() }}</p> }
    </details>
  `,
  styles: ['summary { cursor:pointer; font-weight:700 } td { overflow-wrap:anywhere }'],
})
export class Archi {
  private api = inject(Api);
  private meta = signal<Meta | null>(null);
  private selected = signal(new Map<string, {typeKey: string; value: string}>());
  readonly model = signal<ReturnType<typeof readArchi> | null>(null);
  readonly rows = computed(() => this.model()?.rows ?? []);
  readonly types = computed(() => this.meta()?.objectTypes.filter(t => !t.archived) ?? []);
  readonly marker = computed(() => this.meta()?.transcoding.typeMarkerProperty ?? '');
  readonly accepted = computed(() => new Set(this.selected().keys()));
  readonly query = signal('');
  readonly skip = signal(false);
  readonly unmarked = computed(() => {
    const keys = new Set(this.types().map(t => t.key));
    return this.rows().filter(r => !keys.has(r.properties[this.marker()]));
  });
  readonly marked = computed(() => this.rows().length - this.unmarked().length);
  readonly scope = computed(() => this.skip() ? this.unmarked() : this.rows());
  readonly manual = computed(() => {
    const q = this.query().trim().toLowerCase();
    return this.scope().filter(r => [r.label, r.key, r.concept].some(s => s?.toLowerCase().includes(q))).slice(0,30);
  });
  readonly property = signal('');
  readonly error = signal('');
  readonly loading = signal(false);
  readonly choices = computed(() => {
    const name = this.property().trim();
    const selected = this.selected();
    return this.rows().filter(r => selected.has(r.key)).map(r => {
      const {typeKey, value} = selected.get(r.key)!;
      const rule = this.meta()?.transcoding.elements.find(e => e.archimateType === r.concept &&
        e.typeKey === typeKey && e.whenProperty === name && !!name && e.whenValue?.trim().toLowerCase() === value.trim().toLowerCase());
      const hint = name === this.marker() ? (value.trim() === typeKey ? 'Marqueur conforme' : 'Clé différente du type validé')
        : rule ? 'Condition trouvée' : 'Condition non trouvée';
      return { key: r.key, label: r.label, before: r.properties[name], typeKey, value, hint };
    });
  });
  readonly invalid = computed(() => !this.property().trim() || !this.choices().length || this.choices().some(c => !c.value.trim()));

  async load(event: Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    input.value = '';
    this.loading.set(true);
    this.model.set(null);
    this.query.set('');
    this.skip.set(false);
    this.selected.set(new Map());
    this.error.set('');
    try {
      const [text, meta] = await Promise.all([file.text(), this.api.get<Meta>('/metamodel')]);
      this.meta.set(meta);
      this.property.set(this.marker());
      this.model.set(readArchi(text));
    } catch (e) { this.error.set((e as Error).message); }
    finally { this.loading.set(false); }
  }

  accept(c: {key: string; typeKey: string}) { this.edit(c, c.typeKey); }

  edit(c: {key: string; typeKey: string}, value: string) {
    this.selected.update(m => new Map(m).set(c.key, {typeKey: c.typeKey, value}));
  }

  remove(key: string) {
    const next = new Map(this.selected());
    next.delete(key);
    this.selected.set(next);
  }

  download() {
    if (this.invalid()) return;
    this.error.set('');
    try {
      const xml = enrich(this.model()!, this.property().trim(), new Map(this.choices().map(c => [c.key, c.value.trim()])));
      const a = document.createElement('a');
      a.href = URL.createObjectURL(new Blob([xml], {type: 'application/xml'}));
      a.download = 'modele-qualifie.xml';
      a.click();
      setTimeout(() => URL.revokeObjectURL(a.href), 30000);
    } catch (e) { this.error.set((e as Error).message); }
  }
}
