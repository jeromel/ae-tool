import { Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Api } from '../../api';
import { Session } from '../../session';
import { ObjectSearch } from '../../object-search';
import { blank, canSave, criterion, exception, valid, type Group, type Result } from './model';

interface Definition { key: string; label: string; archived?: boolean; appliesTo?: string[] }
interface Meta { objectTypes: Definition[]; propertyDefinitions: Definition[] }

@Component({
  selector: 'app-group-panel',
  imports: [FormsModule, RouterLink, ObjectSearch],
  templateUrl: './group-panel.html',
  styles: [`
    .line { display:flex; flex-wrap:wrap; gap:8px; align-items:center; margin:6px 0 }
    h2,p { margin:6px 0 }
    fieldset { border:0; margin:0; padding:0; min-width:0 }
    select,input { max-width:min(100%,310px) }
    app-object-search { flex:1 1 270px; max-width:440px }
    .scroll { max-height:330px; overflow:auto }
    td { overflow-wrap:anywhere }
    button { font-size:.88rem }
    .end { margin-left:auto }
  `],
})
export class GroupPanel {
  private api = inject(Api);
  private session = inject(Session);
  readonly id = input.required<string>();
  readonly meta = input.required<Meta>();
  readonly editable = computed(() => this.session.can('contributeur') && !this.session.statique() &&
    !this.session.business() && !this.session.apercu() && !this.api.etat);
  fields(): Definition[] { return [{key:'@name',label:'Nom'}, {key:'@source',label:'Clé de source externe'},
    ...this.meta().propertyDefinitions.filter(d => !d.appliesTo?.length || d.appliesTo.includes(this.draft.typeKey))]; }
  readonly types = computed(() => this.meta().objectTypes.filter(t => !t.archived));
  readonly operators = {equals:'égal à', starts:'commence par', contains:'contient'};
  readonly sections = [
    {key:'members',label:'Membres'}, {key:'unknown',label:'À qualifier'}, {key:'excluded',label:'Exclusions'},
  ] as const;
  readonly names = new Map<string,string>();
  readonly ready = signal(false);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly notice = signal('');
  saved: Group = {rule:null, result:null};
  draft = blank();
  result: Result | null = null;
  simulated = '';
  editing = false;
  section: 'members' | 'unknown' | 'excluded' = 'members';
  query = '';
  criterion = criterion;
  valid = valid;
  canSave = canSave;
  get url() { return '/groups/' + encodeURIComponent(this.id()); }
  ngOnInit() { this.load(); }

  private async run(action: () => Promise<void>) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.notice.set('');
    try { await action(); }
    catch (e) { this.error.set((e as Error).message); }
    finally { this.busy.set(false); }
  }

  load() {
    return this.run(async () => {
      this.saved = await this.api.get<Group>(this.url);
      this.reset();
      this.ready.set(true);
    });
  }

  reset() {
    this.draft = this.saved.rule ? structuredClone(this.saved.rule) : blank();
    this.editing = false;
    this.simulated = '';
    this.show(this.saved.result);
    this.error.set('');
  }

  show(result: Result | null) {
    this.result = result;
    this.section = 'members';
    this.query = '';
    if (result) for (const section of this.sections)
      for (const item of result[section.key]) this.names.set(item.id, item.name);
  }

  switchType(key: string) {
    this.draft = {...blank(), typeKey:key};
    this.change();
  }

  change() { this.simulated = ''; this.result = null; this.notice.set(''); this.error.set(''); }

  exception(row: {id:string; name:string}, action: 'include' | 'exclude' | null) {
    if (this.busy()) return;
    if (row.id === this.id()) { this.error.set('Le groupe ne peut pas se contenir lui-même.'); return; }
    this.names.set(row.id, row.name);
    this.draft = exception(this.draft, row.id, action);
    this.change();
  }

  preview() {
    if (!this.editable() || !valid(this.draft)) return;
    return this.run(async () => {
      const snapshot = JSON.stringify(this.draft);
      this.change();
      const result = await this.api.post<Result>(this.url + '/preview', this.draft);
      if (!canSave(this.draft, snapshot)) return;
      this.show(result);
      this.simulated = snapshot;
    });
  }

  save() {
    if (!this.editable() || !canSave(this.draft, this.simulated)) return;
    return this.run(async () => {
      this.saved = await this.api.put<Group>(this.url, this.draft);
      this.reset();
      this.notice.set('Règle enregistrée.');
    });
  }

  disable() {
    if (!this.editable() || !this.saved.rule || !confirm('Désactiver le groupe dynamique ? Les fiches seront conservées.')) return;
    return this.run(async () => {
      await this.api.delete(this.url);
      this.saved = {rule:null, result:null};
      this.reset();
      this.notice.set('Groupe dynamique désactivé.');
    });
  }

  label(defs: Definition[], key: string) { return defs.find(d => d.key === key)?.label || key; }
  visible(result: Result) {
    const q = this.query.trim().toLowerCase();
    return result[this.section].filter(row => !q || row.name.toLowerCase().includes(q));
  }
}
