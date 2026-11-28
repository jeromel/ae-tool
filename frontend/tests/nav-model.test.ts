import { test } from 'node:test';
import assert from 'node:assert/strict';
import { NavModel, type NarrowQuery } from '../src/app/nav-model.ts';

function query(matches: boolean) {
  let listener: ((e: { matches: boolean }) => void) | null = null;
  const mq: NarrowQuery = { matches, addEventListener: (_t, fn) => { listener = fn; } };
  return { mq, change: (m: boolean) => listener?.({ matches: m }) };
}

test('grand écran : le choix de l\'utilisateur est mémorisé', () => {
  const saved: boolean[] = [];
  const nav = new NavModel(query(false).mq, false, (f) => saved.push(f));
  assert.equal(nav.closed(), false);
  nav.toggle();
  assert.equal(nav.closed(), true);
  assert.deepEqual(saved, [true]);
});

test('E4 : sous 640 px, replié d\'office, rouvert à la main sans toucher au choix mémorisé, replié à la navigation', () => {
  const saved: boolean[] = [];
  const nav = new NavModel(query(true).mq, false, (f) => saved.push(f));
  assert.equal(nav.closed(), true, 'replié d\'office, même si le grand écran le veut déplié');
  nav.toggle();
  assert.equal(nav.closed(), false, '« » » le rouvre');
  assert.deepEqual(saved, [], 'le choix du grand écran n\'est pas touché');
  nav.navigated();
  assert.equal(nav.closed(), true, 'replié à la navigation suivante');
});

test('passage d\'un format à l\'autre : le grand écran retrouve le choix mémorisé', () => {
  const q = query(false);
  const nav = new NavModel(q.mq, false, () => {});
  q.change(true);
  assert.equal(nav.closed(), true, 'devenu étroit : replié');
  q.change(false);
  assert.equal(nav.closed(), false, 'redevenu large : le choix mémorisé (déplié)');
});

test('une page qui force le rail ne touche pas au choix ; un clic rend la main', () => {
  const saved: boolean[] = [];
  const nav = new NavModel(query(false).mq, false, (f) => saved.push(f));
  nav.force(true);
  assert.equal(nav.closed(), true);
  nav.force(false);
  assert.equal(nav.closed(), false);
  assert.deepEqual(saved, []);
});

test('sans requête média (hors navigateur) : le choix mémorisé seul', () => {
  assert.equal(new NavModel(null, true, () => {}).closed(), true);
});
