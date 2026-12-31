import { Component, computed, DestroyRef, inject, input, output, signal } from '@angular/core';
import { Api, ApiError } from '../../api';
import { utf8 } from './archi-differences';
import { applyLayout, layoutPath, safePositions, type LayoutPreview } from './drawing-layout';

@Component({
  selector: 'app-drawing-layout-panel',
  templateUrl: './drawing-layout-panel.html',
  styles: [`
    :host { display:block; flex:none; background:var(--card); border-bottom:1px solid var(--line); font-size:.9rem }
    summary { cursor:pointer; padding:7px 14px; font-weight:700; color:var(--accent-fort) }
    .content { padding:0 14px 10px; max-height:43vh; overflow:auto }
    p { margin:5px 0 }
    .line { display:flex; flex-wrap:wrap; align-items:center; gap:6px 12px; margin:6px 0 }
    input[type=file] { max-width:100% }
    .scroll { max-height:23vh; overflow:auto }
    th { position:sticky; top:0; background:var(--surface) }
    td { vertical-align:top; overflow-wrap:anywhere; min-width:100px }
    td.value { max-width:320px; font-variant-numeric:tabular-nums; white-space:pre-wrap }
    tr.conflict { background:var(--warn-soft) }
    @media print { :host { display:none } }
  `],
})
export class DrawingLayoutPanel {
  private api = inject(Api);
  private destroy = inject(DestroyRef);
  readonly id = input.required<string>();
  readonly updated = input<number | null>(null);
  readonly applied = output<number>();
  readonly busy = signal(false);
  readonly file = signal<File | null>(null);
  readonly error = signal('');
  readonly comparison = signal<LayoutPreview | null>(null);
  readonly selected = signal(new Set<number>());
  readonly kinds = { layout:'Disposition', field:'Champ', object:'Objet', relation:'Relation' };
  readonly conflicts = computed(() => this.comparison()?.rows.filter(row => row.conflict).length ?? 0);
  readonly locked = computed(() => this.comparison()?.rows.filter(row => row.locked).length ?? 0);
  readonly contentCount = computed(() => this.comparison()?.rows.filter(row => row.kind && row.kind !== 'layout').length ?? 0);
  readonly safe = computed(() => safePositions(this.comparison()?.rows ?? []));
  private content = '';

  private clear() {
    this.content = '';
    this.comparison.set(null);
    this.uncheck();
    this.error.set('');
  }

  pick(input: HTMLInputElement) {
    this.clear();
    this.file.set(input.files?.[0] ?? null);
  }

  addPositions() {
    this.selected.update(current => new Set([...current, ...this.safe()]));
  }

  uncheck() { this.selected.set(new Set()); }

  toggle(i: number) {
    const row = this.comparison()?.rows[i];
    if (this.busy() || !row || row.locked) return;
    const next = new Set(this.selected());
    if (next.has(i)) next.delete(i);
    else next.add(i);
    this.selected.set(next);
  }

  private async run(task: (path: string) => Promise<void>, keep = false) {
    if (this.busy()) return;
    this.busy.set(true);
    if (!keep) this.clear();
    else this.error.set('');
    try { await task(layoutPath(this.id())); }
    catch (e) {
      if (e instanceof ApiError && e.status === 409) this.clear();
      this.error.set(e instanceof ApiError && e.status === 409
        ? 'La vue ou sa version a changé. Relancez la comparaison avant de choisir les modifications.'
        : (e as Error).message);
    } finally { this.busy.set(false); }
  }

  download(input: HTMLInputElement) {
    return this.run(async path => {
      const file = await this.api.postForFile(path + '/export', {});
      if (this.destroy.destroyed) return;
      this.file.set(null);
      input.value = '';
      const link = document.createElement('a');
      link.href = URL.createObjectURL(file);
      link.download = file.name.toLowerCase().endsWith('.drawio') ? file.name : 'copie-drawio.drawio';
      link.click();
      setTimeout(() => URL.revokeObjectURL(link.href), 30000);
    });
  }

  compare() {
    const file = this.file();
    if (!file) return;
    return this.run(async path => {
      const content = utf8(new Uint8Array(await file.arrayBuffer()));
      if (this.destroy.destroyed) return;
      const comparison = await this.api.post<LayoutPreview>(path + '/compare', {content});
      this.content = content;
      this.comparison.set(comparison);
    });
  }

  apply() {
    const preview = this.comparison();
    if (!preview) return;
    const body = applyLayout(this.content, preview, this.selected());
    if (!body) return;
    return this.run(async path => {
      const result = await this.api.post<{updated:number}>(path + '/apply', body);
      this.clear();
      if (!this.destroy.destroyed) this.applied.emit(result.updated);
    }, true);
  }
}
