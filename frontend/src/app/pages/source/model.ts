import { Injectable, computed, inject, signal } from '@angular/core';
import { Api } from '../../api';

import { toDraft, toPayload, simulationInput, type Mapping, type Simulation } from './mapping-data';
import { decisionsOutdated } from './report-data';
export { toDraft, toPayload, type TypeRow, type FieldRow, type Mapping } from './mapping-data';

export interface Profile {
  key: string; label: string; kind: 'fichier' | 'api';
  connection: Record<string, string>; mapping: any; sourceIsMaster: boolean;
  ignoredCount: number; lastRunAt: string | null; lastRunBy: string | null; hasSecret: boolean; hasReport: boolean;
  workstations: { pivotField: string; siteField: string | null; entityField: string | null; modelField: string | null; filterField: string | null; filterValue: string | null } | null;
}

export interface Preview {
  columns: string[]; rows: Record<string, string | null>[]; rowCount: number; total: number | null; truncated: boolean;
  missingColumns: string[]; issues: { severity: string; code: string; message: string; ref?: string }[];
}

export interface Candidate { id: string; name: string; typeKey: string; }
export interface Difference { field: string; label: string; repositoryValue: string | null; sourceValue: string | null; }
export interface Line {
  externalId: string; name: string; typeValue: string | null; status: string; typeKey: string | null;
  objectId: string | null; objectName: string | null; candidates: Candidate[]; differences: Difference[]; message: string | null;
}
export interface Report {
  /** Identifiant du rapport, renvoyé à « Appliquer ». */
  token: string;
  at: string; sourceName: string | null; rowsRead: number; sourceTotal: number | null; truncated: boolean;
  counts: Record<string, number>; linesTotal: number; lines: Line[];
  missing: { id: string; name: string; typeKey: string; externalId: string }[];
  unlinkedCount: number; unlinked: Candidate[];
  issues: { severity: string; code: string; message: string; ref?: string }[]; notes: string[];
}

/** Décision en attente : elle n'atteint le référentiel qu'à « Appliquer ». `status` sert au décompte des propositions. */
export interface Pending { externalId: string; name: string; action: 'lier' | 'creer' | 'ignorer' | 'delier'; objectId?: string; objectName?: string; status: string; }

export const ACTION_LABELS: Record<Pending['action'], string> = { lier: 'Lier', creer: 'Créer', ignorer: 'Ignorer', delier: 'Délier' };

/**
 * État d'une source ouverte, partagé par ses trois onglets : changer d'onglet ne fait perdre ni un brouillon,
 * ni le fichier choisi, ni les décisions en attente. Fourni par la page « source ».
 */
@Injectable()
export class SourceState {
  private api = inject(Api);

  readonly profile = signal<Profile | null>(null);
  readonly error = signal('');
  readonly layers = signal<{ key: string; label: string }[]>([]);
  readonly types = signal<{ key: string; label: string; layerKey: string }[]>([]);
  readonly properties = signal<{ key: string; label: string }[]>([]);

  readonly mapping = signal<Mapping | null>(null);
  readonly master = signal(false);
  readonly connection = signal<Record<string, string>>({});
  readonly preview = signal<Preview | null>(null);
  readonly file = signal<File | null>(null);
  readonly pending = signal<Pending[]>([]);
  readonly acceptAll = signal(false);
  /** Rapport sur lequel portent les décisions en attente : elles survivent à un changement d'onglet, pas à un autre rapport. */
  private decidedOn: string | null = null;

  readonly typeLabel = computed(() => {
    const labels = new Map(this.types().map((t) => [t.key, t.label]));
    return (key: string | null | undefined) => (key ? (labels.get(key) ?? key) : '');
  });
  readonly mappingDirty = computed(() => {
    const p = this.profile(), m = this.mapping();
    return !!p && !!m && (JSON.stringify(toPayload(m)) !== JSON.stringify(toPayload(toDraft(p.mapping))) || this.master() !== p.sourceIsMaster);
  });
  readonly connectionDirty = computed(() => {
    const p = this.profile();
    return !!p && JSON.stringify(this.connection()) !== JSON.stringify(p.connection);
  });
  readonly columns = computed(() => this.preview()?.columns ?? []);

  async mappings() {
    const profiles = await this.api.get<Profile[]>('/sources');
    return profiles.filter(p => p.key !== this.profile()?.key)
      .map(p => ({key:p.key, label:p.label, mapping:p.mapping ? toDraft(p.mapping) : null}));
  }

  async mappingFrom(key: string) {
    const profile = await this.api.get<Profile>('/sources/' + encodeURIComponent(key));
    return toDraft(profile.mapping);
  }

  simulate(mapping: Mapping, preview: Preview) {
    return this.api.post<Simulation>('/sources/' + encodeURIComponent(this.profile()!.key) + '/simulate',
      simulationInput(mapping, preview.rows));
  }

  async open(key: string): Promise<void> {
    this.error.set('');
    try {
      const [profile, metamodel] = await Promise.all([this.api.get<Profile>(`/sources/${key}`), this.api.get('/metamodel')]);
      this.layers.set([...metamodel.layers].sort((a: any, b: any) => a.order - b.order));
      this.types.set(metamodel.objectTypes.filter((t: any) => !t.archived));
      this.properties.set(metamodel.propertyDefinitions.map((p: any) => ({ key: p.key, label: p.label ?? p.key })));
      this.adopt(profile);
    } catch (e) {
      this.error.set((e as Error).message);
    }
  }

  /** Remplace le profil enregistré et, sauf demande contraire, les brouillons qui en dépendent. */
  adopt(profile: Profile, keep: { mapping?: boolean; connection?: boolean } = {}): void {
    this.profile.set(profile);
    if (!keep.mapping) { this.mapping.set(toDraft(profile.mapping)); this.master.set(profile.sourceIsMaster); }
    if (!keep.connection) this.connection.set({ ...profile.connection });
  }

  /** Enregistre la partie demandée ; l'autre partie du profil reste telle qu'elle est enregistrée. */
  /** Enregistre ; renvoie ce que le serveur a fait de lui-même (secret effacé quand l'adresse change d'origine), ou null. */
  async save(part: 'mapping' | 'connection', secret?: string): Promise<string | null> {
    const p = this.profile()!;
    const body: any = {
      label: p.label, kind: p.kind,
      connection: part === 'connection' ? this.connection() : p.connection,
      mapping: part === 'mapping' ? toPayload(this.mapping()!) : p.mapping,
      sourceIsMaster: part === 'mapping' ? this.master() : p.sourceIsMaster,
    };
    if (secret !== undefined) body.secret = secret;
    const saved = await this.api.put<Profile & { notice?: string | null }>(`/sources/${p.key}`, body);
    this.adopt(saved, { mapping: part !== 'mapping' && this.mappingDirty(), connection: part !== 'connection' && this.connectionDirty() });
    return saved.notice ?? null;
  }

  async refreshProfile(): Promise<void> {
    const p = this.profile();
    if (p) this.adopt(await this.api.get<Profile>(`/sources/${p.key}`), { mapping: this.mappingDirty(), connection: this.connectionDirty() });
  }

  /** Lit un aperçu : le fichier choisi (profil fichier) ou un appel de l'API (profil API REST). */
  async loadPreview(): Promise<void> {
    const p = this.profile()!;
    const file = this.file();
    const path = `/sources/${p.key}/preview` + (file ? `?name=${encodeURIComponent(file.name)}` : '');
    this.preview.set(p.kind === 'fichier' ? await this.api.upload<Preview>(path, file!) : await this.api.post<Preview>(path, {}));
  }

  decisionOf(externalId: string): Pending | undefined {
    return this.pending().find((d) => d.externalId === externalId);
  }

  decide(d: Pending): void {
    this.pending.update((all) => [...all.filter((x) => x.externalId !== d.externalId), d]);
  }

  undecide(externalId: string): void {
    this.pending.update((all) => all.filter((x) => x.externalId !== externalId));
  }

  /** À l'affichage d'un rapport : retire les décisions prises sur un autre, et dit s'il y en avait. */
  adoptReport(token: string): boolean {
    const outdated = decisionsOutdated(this.decidedOn, token, this.pending(), this.acceptAll());
    if (outdated) this.clearDecisions();
    this.decidedOn = token;
    return outdated;
  }

  clearDecisions(): void {
    this.pending.set([]);
    this.acceptAll.set(false);
  }
}
