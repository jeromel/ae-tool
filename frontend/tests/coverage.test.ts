import { test } from 'node:test';
import assert from 'node:assert/strict';
import { groupCoverage, rate, type CoverageItem } from '../src/app/features/quality/coverage-model.ts';

const row: CoverageItem = {
  id: '1', name: 'Test', typeKey: 'type', typeLabel: 'Test', documented: true,
  owner: 'A', freshness: 'recent', complete: true,
};

test('qualité : les personnes sans affectation et les dates manquantes restent visibles', () => {
  const items: CoverageItem[] = [row, { ...row, id: '2', freshness: 'missing', complete: null },
    { ...row, id: '3', freshness: 'future', owner: null }, { ...row, id: '4', freshness: 'old', owner: 'B' }];
  const groups = groupCoverage(items, 'owner');
  assert.equal(groups.length, 3);
  assert.equal(groups[0].applicable, 1);
  assert.equal(groups[0].missing, 1);
  const missing = groups.find(g => g.key === null)!;
  assert.equal(missing.future, 1);
  assert.equal(rate(missing.recent, missing.recent + missing.old), '—');
  const old = groups.find(g => g.key === 'B')!;
  assert.equal(rate(old.recent, old.recent + old.old), '0 %');
  assert.equal(groupCoverage(items, 'typeLabel')[0].rows.length, 4);
});

test('qualité : deux organisations homonymes gardent des groupes distincts', () => {
  const items = ['org:1', 'org:2'].map(businessKey => ({ ...row, businessKey, businessOwner: 'Direction' }));
  assert.equal(groupCoverage(items, 'businessOwner').length, 2);
  assert.deepEqual(groupCoverage([], 'owner'), []);
});
