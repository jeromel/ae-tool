import { inject, Injectable, signal } from '@angular/core';
import { Api } from '../../api';
import { valid } from './rules';
import type { DrawingState } from './drawing-resume';
import type { Summary } from './archi-session';

@Injectable()
export class DrawingSessions {
  private api = inject(Api);
  private url = '/import/drawio/sessions';
  current = signal<Summary|null>(null);
  list = signal<Summary[]|null>(null);
  name = signal('');
  saved = signal('');
  fingerprint(data: Omit<DrawingState,'content'>) {
    return JSON.stringify([this.name(),data.fileName,data.rules,data.choices,data.sameDrawing]);
  }
  async refresh() { this.list.set(await this.api.get<Summary[]>(this.url)); }
  async load(id:string) {
    const {state,...info} = await this.api.get<Summary & {state:string}>(this.url + '/' + encodeURIComponent(id));
    const data: DrawingState = JSON.parse(state);
    if (!Array.isArray(data.rules) || data.rules.length > 100 || !data.rules.every(valid) ||
        Object.values(data.sameDrawing).some(v => typeof v !== 'boolean') ||
        Object.values(data.choices).some(c => !['créer','lier','dessin'].includes(c?.action)))
      throw Error('Session de dessin incompatible.');
    return {data,info};
  }
  async save(data: DrawingState) {
    const old = this.current();
    const fingerprint = this.fingerprint(data);
    const info = await this.api.post<Summary>(this.url, {id:old?.id ?? null, version:old?.version ?? 0,
      name:this.name(),state:JSON.stringify(data)});
    this.current.set(info);
    this.saved.set(fingerprint);
    this.list.set(null);
  }
}
