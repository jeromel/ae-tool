import { signal } from '@angular/core';
import type { Api, Brief } from '../../api';
import type { ReachedItem } from '../../impact-reading';

interface Layer { key: string; label: string; order: number }
interface TypeInfo { label: string; layer: string; roles: string[]; concept: string | null }
interface Model { objectTypes: (Omit<TypeInfo, 'layer'> & { key: string; layerKey: string })[]; layers: Layer[] }

export class ImpactFacade {
  private generation = 0;
  private readonly api: Pick<Api, 'get'>;
  constructor(api: Pick<Api, 'get'>) { this.api = api; }

  readonly state = signal<'idle' | 'loading' | 'ready' | 'error'>('idle');
  readonly subject = signal<Brief | null>(null);
  readonly reached = signal<ReachedItem[]>([]);
  readonly onChains = signal(false);
  readonly types = signal<Record<string, TypeInfo>>({});
  readonly layers = signal<Layer[]>([]);

  async load(id: string | undefined, depth: number) {
    const current = ++this.generation;
    this.subject.set(null);
    this.reached.set([]);
    this.onChains.set(false);
    this.state.set(id ? 'loading' : 'idle');
    if (!id) return;
    try {
      const [model, object, results] = await Promise.all([
        this.api.get<Model>('/metamodel'),
        this.api.get<{ brief: Brief; onChains?: boolean }>(`/objects/${id}`),
        this.api.get<ReachedItem[]>(`/analysis/impact/${id}?depth=${depth}&direction=tous`),
      ]);
      if (current !== this.generation) return;
      this.types.set(Object.fromEntries(model.objectTypes.map(t => [t.key,
        { label: t.label, layer: t.layerKey, roles: t.roles ?? [], concept: t.concept ?? null }])));
      this.layers.set(model.layers);
      this.subject.set(object.brief);
      this.onChains.set(!!object.onChains);
      this.reached.set(results);
      this.state.set('ready');
    } catch {
      if (current === this.generation) this.state.set('error');
    }
  }
}
