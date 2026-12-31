import { test } from 'node:test';
import assert from 'node:assert/strict';
import { compareFlows } from '../src/app/features/trajectories/server-reading.ts';

const direct = { id: 'net', sourceName: 'Pair', targetName: 'Origine', destinationPort: 'TCP 8020' };
const app = { id: 'app', sourceName: 'App A', targetName: 'App B', destinationPort: null };

test('comparaison par identité de flux malgré un changement de cible ou d’ordre', () => {
  const moved = { ...direct, targetName: 'Remplaçant' };
  const rows = compareFlows([app, direct], [moved, app]);
  assert.deepEqual(rows[0], { id: 'net', before: direct, after: moved });
  assert.deepEqual(rows[1], { id: 'app', before: app, after: app });
});

test('un port inconnu reste distinct d’un flux retiré ou ajouté', () => {
  assert.deepEqual(compareFlows([app], [direct]), [
    { id: 'net', before: null, after: direct },
    { id: 'app', before: app, after: null },
  ]);
  assert.deepEqual(compareFlows([], []), []);
});
