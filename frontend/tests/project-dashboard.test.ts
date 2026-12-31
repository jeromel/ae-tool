import { test } from 'node:test';
import assert from 'node:assert/strict';
import { scope, sections, neighbours, type Impact } from '../src/app/features/pilotage/model.ts';

test('La qualification se mesure sur les seuls impacts du périmètre visible', () => {
  const items = ['Création', 'À qualifier', 'Hors périmètre'].map(nature =>
    ({ nature, object: { layerLabel: 'Données' } })) as Impact[];
  const result = scope(items);
  assert.deepEqual([result.percent, result.total, result.excluded], [50, 2, 1]);
  assert.equal(result.groups[0].pending, 1);
  assert.equal(scope([items[2]]).percent, null);
  assert.equal(scope([]).percent, null);
});

test('Les liens de vision ne se confondent pas avec les livrables et les écarts', () => {
  const links = ['Goal', 'Gap', 'Deliverable', 'Outcome'].map(concept => ({ id: concept, concept, name: concept }));
  const shown = (study: boolean) => sections(links, study).flatMap(b => b.items.map(i => i.id));
  assert.deepEqual(shown(false), ['Goal', 'Outcome']);
  assert.deepEqual(shown(true), ['Gap', 'Deliverable']);
});

test('Les adhérences se lisent dans les deux sens et excluent les autres paires', () => {
  const pair = (projectA: string, projectB: string) => ({ projectA, projectB, shared: [], linked: [] });
  const matrix = { projects: ['A', 'B', 'C'].map(id => ({ id, name: id })),
    pairs: [pair('A', 'B'), pair('B', 'C'), pair('A', 'C')] };
  assert.deepEqual(neighbours(matrix, 'B').map(p => p.name), ['A', 'C']);
});
