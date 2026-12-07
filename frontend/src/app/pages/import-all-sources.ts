import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../api';

interface Entry { nature: string; path: string; sourceKey: string | null; included: boolean; exists?: boolean; }
interface Settings {
  portable: boolean; machine: string;
  natures: { key: string; label: string }[];
  sources: { key: string; label: string; kind: string }[];
  entries: Entry[];
}

/**
 * Sources de « Tout importer » (029 §5), sur l'écran Sources : nature, chemin du fichier, ordre et inclusion. Le chemin
 * est lu par l'exécutable, jamais par le navigateur : l'écran dit sur quelle machine.
 */
@Component({
  selector: 'app-import-all-sources',
  imports: [RouterLink],
  template: `
    <div class="card" id="tout-importer">
      <h2>Fichiers de « Tout importer »</h2>
      <p class="small" style="margin-top: 0">
        Le bouton <a routerLink="/imports">Tout importer</a> lit ces fichiers dans l'ordre de la liste, puis ouvre ce qui reste à décider.
        @if (settings(); as s) {
          @if (s.portable) { Les chemins sont ceux de ce poste ({{ s.machine }}) : un dossier local ou un partage réseau. }
          @else { <b>Les chemins sont ceux du serveur ({{ s.machine }}), pas ceux de votre poste.</b> }
        }
      </p>
      @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
      @if (saved()) { <div class="note" role="status">Liste enregistrée.</div> }
      @if (settings(); as s) {
        @if (rows().length) {
          <div class="scroll">
            <table>
              <tr><th style="width: 44px">Ordre</th><th style="width: 230px">Nature</th><th>Fichier ou source</th><th style="width: 80px">Inclus</th><th style="width: 190px"></th></tr>
              @for (r of rows(); track $index; let i = $index, first = $first, last = $last) {
                <tr>
                  <td class="num">{{ i + 1 }}</td>
                  <td>
                    <select [value]="r.nature" (change)="set(i, { nature: $any($event.target).value })" [attr.aria-label]="'Nature de la ligne ' + (i + 1)">
                      @for (n of s.natures; track n.key) { <option [value]="n.key" [selected]="n.key === r.nature">{{ n.label }}</option> }
                    </select>
                  </td>
                  <td>
                    @if (r.nature === 'source') {
                      <select (change)="set(i, { sourceKey: $any($event.target).value })" [attr.aria-label]="'Source externe de la ligne ' + (i + 1)">
                        <option value="" [selected]="!r.sourceKey">Choisir une source…</option>
                        @for (x of s.sources; track x.key) { <option [value]="x.key" [selected]="x.key === r.sourceKey">{{ x.label }}</option> }
                      </select>
                    }
                    @if (needsPath(r)) {
                      <input type="text" [value]="r.path" (input)="set(i, { path: $any($event.target).value })" autocomplete="off" spellcheck="false"
                        [placeholder]="s.portable ? 'C:\\\\Référentiel\\\\sources\\\\modele.xml' : '/srv/referentiel/sources/modele.xml'"
                        [attr.aria-label]="'Chemin du fichier de la ligne ' + (i + 1)" />
                      @if (r.exists === false) { <div class="small error" style="margin: 4px 0 0">Fichier introuvable à ce chemin.</div> }
                    } @else if (r.nature === 'source' && r.sourceKey) { <div class="muted small">Lue par son API : pas de fichier.</div> }
                  </td>
                  <td><input type="checkbox" [checked]="r.included" (change)="set(i, { included: $any($event.target).checked })" [attr.aria-label]="'Inclure la ligne ' + (i + 1)" /></td>
                  <td class="actions">
                    <button type="button" class="ghost icon" [disabled]="first" (click)="move(i, -1)" title="Monter" [attr.aria-label]="'Monter la ligne ' + (i + 1)">
                      <svg width="14" height="14" viewBox="0 0 16 16" aria-hidden="true"><path d="M8 3 3 9h3.5v4h3V9H13z" fill="currentColor" /></svg>
                    </button>
                    <button type="button" class="ghost icon" [disabled]="last" (click)="move(i, 1)" title="Descendre" [attr.aria-label]="'Descendre la ligne ' + (i + 1)">
                      <svg width="14" height="14" viewBox="0 0 16 16" aria-hidden="true"><path d="M8 13 3 7h3.5V3h3v4H13z" fill="currentColor" /></svg>
                    </button>
                    <button type="button" class="ghost" (click)="remove(i)">Retirer</button>
                  </td>
                </tr>
              }
            </table>
          </div>
        } @else {
          <p class="muted">Aucun fichier pour l'instant. Ajoutez le modèle Archi, puis le classeur d'urbanisation, le catalogue et les dessins, dans l'ordre où ils doivent être lus.</p>
        }
        <div class="tools">
          <button type="button" class="ghost" (click)="add()">Ajouter une ligne</button>
          <button type="button" (click)="save()" [disabled]="busy() || !dirty()">Enregistrer la liste</button>
        </div>
      }
    </div>
  `,
  styles: `
    select, input[type='text'] { width: 100%; }
    .actions { white-space: nowrap; }
    .icon { padding: 4px 8px; }
  `,
})
export class ImportAllSources {
  private api = inject(Api);
  settings = signal<Settings | null>(null);
  rows = signal<Entry[]>([]);
  dirty = signal(false);
  busy = signal(false);
  saved = signal(false);
  error = signal('');

  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    try {
      const s = await this.api.get<Settings>('/import/tout/sources');
      this.settings.set(s);
      this.rows.set(s.entries);
      this.dirty.set(false);
    } catch (e) {
      this.error.set((e as Error).message);
    }
  }

  needsPath(r: Entry): boolean {
    if (r.nature !== 'source') return true;
    return this.settings()?.sources.find((x) => x.key === r.sourceKey)?.kind === 'fichier';
  }

  set(i: number, change: Partial<Entry>): void {
    this.rows.update((all) => all.map((r, j) => (j === i ? { ...r, ...change, exists: undefined } : r)));
    this.dirty.set(true);
    this.saved.set(false);
  }

  move(i: number, step: number): void {
    this.rows.update((all) => {
      const next = [...all];
      [next[i], next[i + step]] = [next[i + step], next[i]];
      return next;
    });
    this.dirty.set(true);
    this.saved.set(false);
  }

  add(): void {
    this.rows.update((all) => [...all, { nature: all.length ? 'drawio' : 'archi', path: '', sourceKey: null, included: true }]);
    this.dirty.set(true);
    this.saved.set(false);
  }

  remove(i: number): void {
    this.rows.update((all) => all.filter((_, j) => j !== i));
    this.dirty.set(true);
    this.saved.set(false);
  }

  async save(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await this.api.put('/import/tout/sources', this.rows().map(({ nature, path, sourceKey, included }) => ({ nature, path, sourceKey, included })));
      await this.load();
      this.saved.set(true);
    } catch (e) {
      this.error.set((e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
