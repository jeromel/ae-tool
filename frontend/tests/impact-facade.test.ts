import { test } from 'node:test';
import assert from 'node:assert/strict';
import { ImpactFacade } from '../src/app/features/impact/impact.facade.ts';

function create(impact: (path: string) => Promise<unknown>) {
  return new ImpactFacade({
    async get<T>(path: string): Promise<T> {
      if (path === '/metamodel') return { objectTypes: [], layers: [] } as T;
      if (path.startsWith('/objects/')) return { brief: { id: path.split('/').pop() } } as T;
      return await impact(path) as T;
    },
  });
}

test('Une erreur masque les résultats et une relance vide est un succès', async () => {
  let fail = true;
  const f = create(async () => { if (fail) throw Error(); return []; });
  await f.load('A', 3);
  assert.equal(f.state(), 'error');
  assert.equal(f.subject(), null);
  fail = false;
  await f.load('A', 3);
  assert.equal(f.state(), 'ready');
  assert.deepEqual(f.reached(), []);
});

test('Une réponse tardive ne remplace ni la fiche ni les impacts', async () => {
  let finish!: (value: unknown) => void;
  const f = create(async path => path.includes('/A?') ? new Promise(resolve => finish = resolve) : []);
  const first = f.load('A', 3);
  await f.load('B', 3);
  finish([{ id: 'ancien' }]);
  await first;
  assert.equal(f.subject()?.id, 'B');
  assert.deepEqual(f.reached(), []);
});

test('Changer de distance invalide aussi une erreur en retard', async () => {
  let fail!: () => void;
  const f = create(async path => path.includes('depth=3') ? new Promise((_, reject) => fail = reject) : []);
  const first = f.load('A', 3);
  await f.load('A', 5);
  fail();
  await first;
  assert.equal(f.state(), 'ready');
});
