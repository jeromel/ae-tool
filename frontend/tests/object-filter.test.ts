import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFilter, maxFilterBytes } from '../src/app/object-filter.ts';

const criteria = { layer: '', type: 'application', status: 'Proposé', q: 'Été & + = 2026' };
const file = { version: 1, ...criteria };

test('filtre portable : relire uniquement les quatre critères', () => {
  assert.deepEqual(readFilter(JSON.stringify(file)), criteria);
});

test('filtre portable : refuser les critères incomplets, vides, surdimensionnés et les directives étrangères', () => {
  for (const patch of [{ version: 2 }, { q: null }, { type: undefined }, { q: 'a\nb' },
    { url: '/export' }, { q: 'é'.repeat(maxFilterBytes / 2) }, { type: '', status: '', q: ' ' }])
    assert.throws(() => readFilter(JSON.stringify({ ...file, ...patch })));
});
