import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, ApiError } from '../../api';
import { authorityName, authorityRequest, effectText, sources, type Field } from './model';

interface Origins { fields: Field[] }

@Component({
  selector: 'app-origins-panel',
  imports: [DatePipe, FormsModule],
  templateUrl: './origins-panel.html',
  styles: [`
    .bar,summary { display:flex; flex-wrap:wrap; align-items:center; gap:6px 12px }
    h2,p { margin:5px 0 }
    .end { margin-left:auto }
    details { border-top:1px solid var(--line); overflow-wrap:anywhere }
    summary { cursor:pointer; padding:8px 0 }
    summary::before { content:'▸'; color:var(--accent) }
    details[open] summary::before { content:'▾' }
    summary strong { flex:1 1 155px }
    summary .value { flex:2 1 210px; overflow:hidden; text-overflow:ellipsis; white-space:nowrap }
    .scroll { max-height:250px; overflow:auto }
    td { min-width:105px; vertical-align:top; white-space:pre-wrap }
    select { max-width:100% }
    .decision { background:var(--surface); padding:10px; margin:6px 0 12px }
    .actual { white-space:pre-wrap }
    button,select { font-size:.9rem }
  `],
})
export class OriginsPanel {
  private api = inject(Api);
  readonly id = input.required<string>();
  readonly changed = output<void>();
  readonly close = output<void>();
  readonly fields = signal<Field[]>([]);
  readonly conflicts = computed(() => this.fields().filter(f => f.conflict).length);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly stale = signal(false);
  readonly notice = signal('');
  readonly selected = signal<string | null>(null);
  readonly authority = signal<string | null>(null);
  readonly sources = sources;
  readonly authorityName = authorityName;
  readonly effectText = effectText;
  readonly request = authorityRequest;
  private generation = 0;

  constructor() {
    effect(() => { this.load(this.id()); });
  }

  private path(id: string) { return '/objects/' + encodeURIComponent(id) + '/origins'; }

  async load(id: string) {
    const current = ++this.generation;
    this.fields.set([]);
    this.selected.set(null);
    this.error.set('');
    this.notice.set('');
    this.busy.set(true);
    try {
      const result = await this.api.get<Origins>(this.path(id));
      if (current !== this.generation) return;
      this.fields.set(result.fields);
      this.stale.set(false);
    } catch (e) {
      if (current === this.generation) this.error.set((e as Error).message);
    } finally {
      if (current === this.generation) this.busy.set(false);
    }
  }

  toggle(field: Field) {
    if (this.busy()) return;
    this.selected.set(this.selected() === field.key ? null : field.key);
    this.authority.set(field.authority);
  }

  async save(field: Field) {
    const body = authorityRequest(field, this.authority());
    if (!body || this.busy() || this.stale() || this.selected() !== field.key || !this.fields().includes(field)) return;
    const current = ++this.generation;
    this.busy.set(true);
    this.notice.set('');
    this.error.set('');
    try {
      const result = await this.api.put<Origins>(this.path(this.id()), body);
      if (current !== this.generation) return;
      this.fields.set(result.fields);
      this.selected.set(null);
      this.notice.set('Choix enregistré pour « ' + (field.label || field.key) + ' ».');
      this.changed.emit();
    } catch (e) {
      if (current !== this.generation) return;
      this.stale.set(e instanceof ApiError && e.status === 409);
      this.error.set(this.stale() ? 'Les valeurs ont changé depuis votre lecture. Aucun choix enregistré. Rechargez les origines avant de décider.' : (e as Error).message);
    } finally {
      if (current === this.generation) this.busy.set(false);
    }
  }
}
