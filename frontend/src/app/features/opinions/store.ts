import { Injectable, inject, signal } from '@angular/core';
import { Api } from '../../api';
import { Session } from '../../session';

export const verdicts: Record<string, string> = {
  favorable: 'Favorable',
  reserves: 'Favorable avec réserves',
  defavorable: 'Défavorable',
  indetermine: 'Ne peut pas se prononcer',
};
export const labels: Record<string, string> = {
  brouillon: 'Brouillon',
  rendu: 'Rendu',
  maintenu: 'Maintenu',
  remplace: 'Remplacé',
  abandonne: 'Abandonné',
};
export interface OpinionText {
  alignment?: string;
  justification?: string;
  risks?: string;
  reason?: string;
  missing?: string;
  verdict?: string;
  agentAssisted?: boolean;
  reservations?: { condition: string; responsible: string; deadline: string }[];
}
export interface Opinion {
  id: string;
  status: string;
  version: number;
  token: string;
  preparedBy: string;
  samePerson: boolean;
  changed: string[];
  text: OpinionText;
  history: { action: string; actor: string; at: string; reason?: string }[];
  decisions: { id: string; choice: string; status: string; decidedBy?: string; decidedOn?: string }[];
}
interface Scenario {
  id: string;
  name: string;
  status: string;
}

@Injectable()
export class OpinionStore {
  private api = inject(Api);
  readonly session = inject(Session);
  readonly project = signal('');
  readonly scenarios = signal<Scenario[]>([]);
  readonly rows = signal<Opinion[]>([]);
  readonly error = signal('');
  readonly busy = signal(false);
  readonly selected = signal<Opinion | undefined>(undefined);
  private generation = 0;
  private projectId = '';
  scenarioId = '';
  allowed() {
    const s = this.session;
    return s.can('contributeur') && !s.statique() && !s.business() && !s.apercu() && !this.api.etat;
  }
  validate() {
    return this.allowed() && this.session.can('valideur') && this.session.mode() !== 'ouvert';
  }

  async load(id: string, scenario = '', focus?: string) {
    const current = ++this.generation;
    this.projectId = id;
    this.scenarioId = scenario;
    this.rows.set([]);
    this.selected.set(undefined);
    this.error.set('');
    this.busy.set(true);
    if (!this.allowed()) {
      this.busy.set(false);
      return;
    }
    try {
      const path = '/projects/' + encodeURIComponent(id);
      const query = new URLSearchParams({ projectId: id });
      if (scenario) query.set('scenarioId', scenario);
      const [data, scenarios, rows] = await Promise.all([
        this.api.get(path),
        this.api.get<Scenario[]>(path + '/scenarios'),
        this.api.get<Opinion[]>('/avis?' + query),
      ]);
      if (current !== this.generation || !this.allowed()) return;
      this.project.set(data.project.name);
      this.scenarios.set(scenarios);
      this.rows.set(rows);
      this.selected.set(
        rows.find((x) => x.id === focus) ?? rows.find((x) => x.status === 'rendu') ?? rows.at(-1),
      );
    } catch (e) {
      if (current === this.generation) this.error.set((e as Error).message);
    } finally {
      if (current === this.generation) this.busy.set(false);
    }
  }

  async submit(path: string, body: unknown, focus?: string) {
    if (this.busy() || !this.allowed()) return false;
    const current = this.generation;
    this.busy.set(true);
    this.error.set('');
    try {
      const result = await this.api.post(path, body);
      if (current !== this.generation) return false;
      await this.load(this.projectId, this.scenarioId, focus ?? result.id);
      return true;
    } catch (e) {
      if (current === this.generation) {
        this.error.set((e as Error).message);
        this.busy.set(false);
      }
      return false;
    }
  }
}
