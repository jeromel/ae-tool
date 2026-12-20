import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { Api, ApiError } from '../../api';
import { describe, indexes, nonConflicting, utf8, type Comparison } from './archi-differences';

interface Documents { original?: string; exportId?: string; returned: string }
interface SavedExport { id: string; filename: string; createdAt: string }
const exportsPath = '/import/archimate/exports';

@Component({
  selector: 'app-archi-return',
  templateUrl: './archi-return.html',
  styles: [`
    summary { cursor:pointer; font-weight:700; color:var(--accent-fort) }
    p { margin:7px 0 }
    .line { display:flex; flex-wrap:wrap; gap:8px 18px; align-items:center; margin:10px 0 }
    .files label { display:grid; gap:5px; font-weight:600; min-width:0 }
    input[type=file] { max-width:100% }
    .scroll { max-height:43vh; overflow:auto }
    th { position:sticky; top:0; background:var(--surface); z-index:1 }
    td { min-width:110px; max-width:320px; overflow-wrap:anywhere; vertical-align:top }
    td:first-child { min-width:80px }
    td.value { white-space:pre-wrap; min-width:140px }
    td.operation { min-width:165px; max-width:260px }
    .reason { margin:4px 0; font-size:.88rem }
    .archive { color:var(--warn); font-weight:700 }
    .conflict { background:var(--warn-soft) }
    small { display:block; color:var(--muted) }
  `],
})
export class ArchiReturn {
  readonly api = inject(Api);
  readonly importing = input(false);
  readonly working = output<boolean>();
  readonly applied = output<void>();
  readonly versions = signal<SavedExport[]>([]);
  readonly exportId = signal('');
  readonly versionLabel = (v: SavedExport) =>
    new Date(v.createdAt).toLocaleString('fr-FR') + ' · ' + v.filename.slice(0,14);
  readonly original = signal<File | null>(null);
  readonly returned = signal<File | null>(null);
  readonly comparison = signal<Comparison | null>(null);
  readonly selected = signal(new Set<number>());
  readonly error = signal('');
  readonly updated = signal<number | null>(null);
  readonly busy = signal(false);
  readonly labels = signal(new Map<string,string>());

  readonly rows = computed(() => this.comparison()?.rows ?? []);
  readonly display = computed(() => this.rows().map(row => describe(row, this.labels())));
  readonly structural = computed(() => this.rows().filter(row => (row.kind ?? 'field') !== 'field').length);
  readonly archives = computed(() => this.choices().filter(i => this.rows()[i].action === 'archive').length);
  readonly choices = computed(() => indexes(this.rows(), this.selected()));
  readonly safe = computed(() => nonConflicting(this.rows()));
  readonly conflicts = computed(() => this.rows().filter(row => row.conflict).length);
  readonly locked = computed(() => this.rows().filter(row => row.locked).length);
  private documents: Documents | null = null;
  private generation = 0;

  constructor() {
    effect(() => { if (this.importing()) this.clear(); });
  }

  private clear() {
    ++this.generation;
    this.comparison.set(null);
    this.documents = null;
    this.selected.set(new Set());
    this.error.set('');
    this.updated.set(null);
  }

  choose(id: string) {
    this.clear();
    this.exportId.set(id);
    this.original.set(null);
  }

  async loadVersions() {
    if (this.busy()) return;
    this.progress(true);
    try {
      const versions = await this.api.get<SavedExport[]>(exportsPath);
      this.versions.set(versions);
      if (this.exportId() && !versions.some(v => v.id === this.exportId())) this.choose('');
    } catch (e) { this.error.set((e as Error).message); }
    finally { this.progress(false); }
  }

  async createExport(input: HTMLInputElement) {
    if (this.busy() || this.importing()) return;
    this.clear();
    this.progress(true);
    try {
      const file = await this.api.postForFile(exportsPath, {});
      const link = document.createElement('a');
      link.href = URL.createObjectURL(file);
      link.download = file.name;
      link.click();
      setTimeout(() => URL.revokeObjectURL(link.href), 30000);
      const versions = await this.api.get<SavedExport[]>(exportsPath);
      this.versions.set(versions);
      const saved = versions.find(v => v.filename === file.name);
      if (!saved) throw Error('Export téléchargé. Actualisez la liste pour retrouver sa référence.');
      this.choose(saved.id);
      this.returned.set(null);
      input.value = "";
    } catch (e) { this.error.set((e as Error).message); }
    finally { this.progress(false); }
  }

  async removeExport() {
    const id = this.exportId();
    if (!id || this.busy() || this.importing() ||
        !confirm('Supprimer la copie initiale du serveur ? Un prochain retour nécessitera votre fichier XML initial.')) return;
    this.progress(true);
    try {
      await this.api.delete(exportsPath + '/' + id);
      this.versions.update(list => list.filter(v => v.id !== id));
      this.choose('');
    } catch (e) { this.error.set((e as Error).message); }
    finally { this.progress(false); }
  }

  pick(event: Event, which: 'original' | 'returned') {
    this.clear();
    this[which].set((event.target as HTMLInputElement).files?.[0] ?? null);
  }

  private progress(busy: boolean) {
    this.busy.set(busy);
    this.working.emit(busy);
  }

  private async read(file: File) {
    try { return utf8(new Uint8Array(await file.arrayBuffer())); }
    catch (e) { throw Error(file.name + ' · ' + (e as Error).message); }
  }

  async compare() {
    const initial = this.original(), changed = this.returned(), exportId = this.exportId();
    if ((!initial && !exportId) || !changed || this.busy() || this.importing()) return;
    this.clear();
    const current = this.generation;
    this.progress(true);
    try {
      const returned = await this.read(changed);
      const documents: Documents = exportId ? {exportId, returned} : {original: await this.read(initial!), returned};
      if (current !== this.generation) return;

      const [comparison, meta] = await Promise.all([
        this.api.post<Comparison>('/import/archimate/compare', documents),
        this.api.get<{propertyDefinitions:{key:string;label:string}[]}>('/metamodel').catch(() => null),
      ]);
      if (current !== this.generation) return;
      this.labels.set(new Map((meta?.propertyDefinitions ?? []).map(p => [p.key,p.label])));
      this.documents = documents;
      this.comparison.set(comparison);
    } catch (e) {
      if (current === this.generation) this.error.set((e as Error).message);
    } finally { this.progress(false); }
  }

  uncheck() { this.selected.set(new Set()); }

  toggle(index: number) {
    const row = this.rows()[index];
    if (!row || row.locked || this.busy()) return;
    const next = new Set(this.selected());
    if (next.has(index)) next.delete(index);
    else next.add(index);
    this.selected.set(next);
  }

  async apply() {
    const token = this.comparison()?.token, indexes = this.choices();
    if (!token || !indexes.length || !this.documents || this.busy() || this.importing()) return;
    this.progress(true);
    try {
      const result = await this.api.post<{updated:number}>('/import/archimate/apply', {...this.documents,token,indexes});
      this.clear();
      this.updated.set(result.updated);
      this.applied.emit();
    } catch (e) {
      this.clear();
      this.error.set(e instanceof ApiError && e.status === 409
        ? 'Comparaison périmée. Comparez de nouveau les fichiers avant de sélectionner les modifications.'
        : (e as Error).message + ' Relancez la comparaison avant toute nouvelle application.');
    } finally { this.progress(false); }
  }
}
