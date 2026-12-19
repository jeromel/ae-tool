import { test } from 'node:test';
import assert from 'node:assert/strict';
import { integrationEntries, selection } from '../src/app/features/qualification/archi-session.ts';

const choice = { key: 'id-1', typeKey: 'service', value: 'service' };
const types = [{ key: 'service' }];
test('La reprise refuse les sélections orphelines, répétées ou illisibles', () => {
  const keys = new Set(['id-1']);
  assert.deepEqual(selection([choice], keys).get(choice.key), { typeKey: 'service', value: 'service' });
  assert.throws(() => selection([choice, choice], keys));
  assert.throws(() => selection([choice], new Set()));
  assert.throws(() => selection([{ ...choice, value: null }], keys));
});

test('Le lot entier exige le marqueur configuré, la clé exacte et un type actif', () => {
  assert.deepEqual(integrationEntries([choice], 'type', 'type', types), [{ key: 'id-1', typeKey: 'service' }]);
  assert.deepEqual(integrationEntries([choice], 'autre', 'type', types), []);
  assert.deepEqual(integrationEntries([choice], 'type', 'type', []), []);
  assert.deepEqual(integrationEntries([choice, { ...choice, key: 'id-2', value: 'autre' }], 'type', 'type', types), []);
});
