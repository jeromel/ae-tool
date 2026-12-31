import type { Rule } from './rules';

export interface Summary { id: string; name: string; version: number; updatedAt: string }
export interface Choice { key: string; typeKey: string; value: string }
export interface Workshop { relationIds?: string[]; viewIds?: string[]; excluded?: string[]; xml: string; choices: Choice[]; property: string; rules: Rule[] }
export interface Integration { pending: string[]; addedKeys: string[]; unchangedKeys: string[]; added: number; unchanged: number; conflicts: string[] }

export function selection(choices: unknown, keys: Set<string>) {
  const result = new Map<string, {typeKey: string; value: string}>();
  if (!Array.isArray(choices)) throw Error('Sélection illisible.');
  for (const c of choices) {
    if (!keys.has(c?.key) || result.has(c.key) || typeof c.typeKey !== 'string' || !c.typeKey || typeof c.value !== 'string')
      throw Error('Sélection incompatible avec le modèle enregistré.');
    result.set(c.key, {typeKey: c.typeKey, value: c.value});
  }
  return result;
}

export function integrationEntries(choices: Choice[], property: string, marker: string, types: {key: string}[]) {
  const active = new Set(types.map(t => t.key));
  if (!marker || property !== marker || choices.some(c => c.value !== c.typeKey || !active.has(c.typeKey))) return [];
  return choices.map(({key, typeKey}) => ({key, typeKey}));
}

export function checkedIds(ids: unknown, items: {key: string}[]): string[] {
  if (ids === undefined) return [];
  const keys = new Set(items.map(i => i.key));
  if (!Array.isArray(ids) || new Set(ids).size !== ids.length || ids.some(id => !keys.has(id)))
    throw Error('Sélection de relations ou de vues incompatible avec le modèle.');
  return ids;
}

export function batchReady(objects: number, validObjects: number, relations: number, views: number) {
  const count = objects + relations + views;
  return count >= 1 && count <= 1000 && objects === validObjects;
}
