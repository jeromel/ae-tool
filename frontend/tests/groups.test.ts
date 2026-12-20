import { test } from 'node:test';
import assert from 'node:assert/strict';
import { blank, canSave, exception, valid } from '../src/app/features/groups/model.ts';

test('La simulation doit correspondre à la règle complète avec au moins un critère', () => {
  const r = blank();
  assert.ok(!valid(r));
  r.typeKey = 'type';
  r.criteria[0].value = '  ';
  assert.ok(!valid(r));
  r.criteria[0].value = 'abc';
  const snapshot = JSON.stringify(r);
  assert.ok(canSave(r, snapshot));
  assert.ok(!canSave({...r, matchAny:true}, snapshot));
  assert.ok(!canSave({...r, criteria:[]}, snapshot));
  assert.ok(!canSave(exception(r,'a','include'), snapshot));
});

test('Les exceptions sont exclusives, sans doublons et réversibles', () => {
  const r = exception(blank(), 'a', 'include');
  assert.deepEqual(exception(r,'a','include').include, ['a']);
  const excluded = exception(r,'a','exclude');
  assert.deepEqual(excluded.include, []);
  assert.deepEqual(excluded.exclude, ['a']);
  assert.deepEqual(exception(excluded,'a',null), blank());
  assert.deepEqual(r.include,['a']);
});
