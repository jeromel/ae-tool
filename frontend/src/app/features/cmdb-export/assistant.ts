import { Component, computed, DestroyRef, effect, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, type Brief } from '../../api';
import { ObjectSearch } from '../../object-search';
import { Session } from '../../session';
import { request, type Draft, type Options, type Preview, type Step } from './model';

interface Profile {key:string; label:string}

@Component({
  selector: 'app-cmdb-export',
  imports: [FormsModule, ObjectSearch],
  templateUrl: './assistant.html',
  styles: [`
    :host { display:block }
    .card { margin:8px 0; min-width:0 }
    h2,p { margin:6px 0 }
    .line { display:flex; flex-wrap:wrap; align-items:center; gap:6px 14px; margin:6px 0 }
    select { max-width:min(100%,360px) }
    .columns { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,205px),1fr)); gap:5px 12px; max-height:130px; overflow:auto }
    .columns label { overflow-wrap:anywhere }
    app-object-search { width:min(100%,340px) }
    .scroll { max-height:285px; overflow:auto }
    td { min-width:100px; max-width:320px; overflow-wrap:anywhere; white-space:pre-wrap }
    th { position:sticky; top:0; background:var(--surface) }
    fieldset { border:0; margin:0; padding:0; min-width:0 }
    .end { margin-left:auto }
    @media print { :host { display:none } }
  `],
})
export class CmdbExport {
  private api = inject(Api);
  private session = inject(Session);
  private destroy = inject(DestroyRef);
  readonly project = input<string | null>(null);
  readonly allowed = computed(() => this.session.can('administrateur') && !this.session.business()
    && !this.session.statique() && !this.session.apercu() && !this.api.etat);
  readonly open = signal(false);
  readonly profiles = signal<Profile[]>([]);
  readonly options = signal<Options | null>(null);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly preview = signal<Preview | null>(null);
  readonly key = signal('');
  readonly mode = signal<Draft['mode']>('selection');
  readonly projectId = signal<string | null>(null);
  readonly step = signal<Step | null>(null);
  readonly objects = signal<Brief[]>([]);
  readonly selected = signal<string[]>([]);
  readonly steps = computed(() => this.options()?.projects.find(p => p.id === this.projectId())?.steps ?? []);
  readonly columns = computed(() => (this.options()?.columns ?? []).filter(c => c.key !== '@change' || this.mode() === 'delta'));
  readonly body = computed(() => request({
    mode:this.mode(), projectId:this.projectId(), step:this.step(),
    objectIds:this.objects().map(o => o.id),
    columns:this.columns().filter(c => this.selected().includes(c.key)).map(c => c.key),
  }));
  private generation = 0;
  private get path() { return '/sources/' + encodeURIComponent(this.key()); }

  constructor() {
    effect(() => {
      const project = this.project();
      this.open.set(false);
      this.reset(project);
    });
  }

  private reset(project: string | null) {
    ++this.generation;
    this.busy.set(false);
    this.mode.set(project ? 'current' : 'selection');
    this.projectId.set(project);
    this.step.set(null);
    this.objects.set([]);
    this.options.set(null);
    this.key.set('');
    this.invalidate();
  }

  invalidate() {
    this.preview.set(null);
    this.error.set('');
  }

  private async run<T>(load: () => Promise<T>, apply: (result:T) => void) {
    if (!this.allowed() || this.busy()) return;
    const generation = ++this.generation;
    this.busy.set(true);
    this.error.set('');
    try {
      const result = await load();
      if (generation === this.generation && !this.destroy.destroyed && this.allowed()) apply(result);
    } catch (e) {
      if (generation === this.generation) {
        this.preview.set(null);
        this.error.set((e as Error).message);
      }
    } finally { if (generation === this.generation) this.busy.set(false); }
  }

  start() {
    this.reset(this.project());
    this.open.set(true);
    this.profiles.set([]);
    return this.run(() => this.api.get<Profile[]>('/sources'), list =>
      this.profiles.set(list.map(({key,label}) => ({key,label}))));
  }

  choose(key: string) {
    this.reset(this.project());
    this.key.set(key);
    if (!key) return;
    return this.run(() => this.api.get<Options>(this.path + '/export-options'), options => {
      this.options.set(options);
      this.selected.set(options.columns.filter(c => c.key !== '@change').map(c => c.key));
      if (!options.projects.some(p => p.id === this.projectId())) this.projectId.set(null);
    });
  }

  selectAll() {
    this.selected.set(this.columns().map(c => c.key));
    this.invalidate();
  }

  toggleColumn(key:string) {
    this.selected.update(keys => keys.includes(key) ? keys.filter(k => k !== key) : [...keys,key]);
    this.invalidate();
  }

  pick(item:Brief) {
    if (this.busy()) return;
    if (!this.objects().some(o => o.id === item.id)) this.objects.update(list => [...list,item]);
    this.invalidate();
  }

  remove(id:string) {
    this.objects.update(list => list.filter(o => o.id !== id));
    this.invalidate();
  }

  simulate() {
    const body = this.body();
    if (!body) return;
    this.invalidate();
    return this.run(() => this.api.post<Preview>(this.path + '/export-preview', body), result => {
      if (this.body() === body) this.preview.set(result);
    });
  }

  download() {
    const body = this.body(), token = this.preview()?.token;
    if (!body || !token) return;
    return this.run(() => this.api.postForFile(this.path + '/export.csv', {...body,token}), file => {
      const a = document.createElement('a');
      a.href = URL.createObjectURL(file);
      a.download = file.name.endsWith('.csv') ? file.name : 'export-cmdb.csv';
      a.click();
      setTimeout(() => URL.revokeObjectURL(a.href), 30000);
    });
  }
}
