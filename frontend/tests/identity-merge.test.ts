import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mergeRequest } from '../src/app/features/quality/identity-merge.ts';

const review = { token: 't', differentNames: true, keep: { id: 'a' }, retire: { id: 'b' },
  impactConflicts: [{ projectId: 'p' }, { projectId: 'q' }] };

test('Accord sur les noms et un arbitrage explicite par projet', () => {
  const choices = new Map([['p', 'a'], ['q', 'b']]);
  assert.equal(mergeRequest(review, false, choices), null);
  assert.equal(mergeRequest(review, true, new Map([['p', 'a']])), null);
  assert.equal(mergeRequest(review, true, new Map([['p', 'a'], ['q', 'c']])), null);
  assert.equal(mergeRequest(review, true, new Map([...choices, ['autre', 'b']])), null);
  assert.equal(mergeRequest({ ...review, token: '' }, true, choices), null);
  assert.deepEqual(mergeRequest(review, true, choices), {
    token: 't', keep: 'a', retire: 'b', confirmDifferentNames: true, impactChoices: { p: 'a', q: 'b' },
  });
});

test('Fusion simple sans conflit et refus d’un ancien choix', () => {
  const simple = { ...review, differentNames: false, impactConflicts: [] };
  assert.ok(mergeRequest(simple, false, new Map()));
  assert.equal(mergeRequest(simple, false, new Map([['p', 'a']])), null);
  assert.equal(mergeRequest(null, false, new Map()), null);
});
