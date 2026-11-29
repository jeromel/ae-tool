// Tests de archi-layer.ts (couleur d'une carte de vue par couche, T5 du 29/11), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { layerColors, layerLegend, layerOf } from '../src/app/archi-layer.ts';

test('stratégie : capacité, chaîne de valeur, ressource, orientation', () => {
  for (const c of ['Capability', 'ValueStream', 'Resource', 'CourseOfAction']) assert.equal(layerOf(c), 'poste', c);
});
test('métier, application, donnée, technologie et physique', () => {
  assert.equal(layerOf('BusinessProcess'), 'etape');
  assert.equal(layerOf('BusinessObject'), 'etape');
  assert.equal(layerOf('Contract'), 'etape');
  assert.equal(layerOf('ApplicationComponent'), 'app');
  assert.equal(layerOf('ApplicationService'), 'app');
  assert.equal(layerOf('DataObject'), 'donnee');
  for (const c of ['Node', 'Device', 'SystemSoftware', 'TechnologyService', 'CommunicationNetwork', 'Equipment', 'Facility']) assert.equal(layerOf(c), 'hote', c);
});
test('le reste est neutre : motivation, implémentation, regroupement, inconnu', () => {
  for (const c of ['Goal', 'Requirement', 'WorkPackage', 'Plateau', 'Grouping', 'Location', '', null, undefined]) assert.equal(layerOf(c as string), 'autre', String(c));
  assert.deepEqual(layerColors('autre'), { fill: 'var(--surface)', stroke: 'var(--line-fort)' });
  assert.deepEqual(layerColors('app'), { fill: 'var(--app-fond)', stroke: 'var(--app-trait)' });
});

test('légende : seules les couches présentes, dans l\'ordre stratégie → technologie', () => {
  assert.deepEqual(layerLegend(['Node', 'Capability', 'ValueStream', 'Capability']).map((e) => e.label),
    ['Stratégie (capacité, chaîne de valeur)', 'Technologie (hôte, serveur)']);
  assert.deepEqual(layerLegend(['Capability'])[0], { label: 'Stratégie (capacité, chaîne de valeur)', fill: 'var(--poste-fond)', stroke: 'var(--poste-trait)' });
  assert.deepEqual(layerLegend([]), []);
});
