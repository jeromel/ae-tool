// EV-05 R2 (maquette de Camille, note-ecrans-ev05 §0) : la correction à la main dans l'import d'un dessin, hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { type DrawioChoice, type DrawioRow, aliasable, bucket, designatesTwo, looksLikeName, nameKey, incomplete, relinkedByHand, resultsFoot, summary, undecided } from '../src/app/drawio-choices.ts';

const shape = (o: Partial<DrawioRow> = {}): DrawioRow => ({ key: 'p/a', kind: 'objet', label: 'Portail', proposal: 'dessin', candidates: [], ...o });
const as = (action: DrawioChoice['action'], targetId: string | null = null): DrawioChoice => ({ action, targetId, typeKey: null });

test('« À décider » : une forme nommée laissée en dessin, tant que rien n\'est choisi pour elle', () => {
  assert.equal(undecided(shape(), as('dessin'), false), true, 'forme nommée, rien de choisi');
  assert.equal(undecided(shape(), as('dessin'), true), false, '« C\'est du dessin » : décidé');
  assert.equal(undecided(shape(), as('lier', 'id-x'), true), false, 'reliée à la main');
  assert.equal(undecided(shape({ label: '  ' }), as('dessin'), false), false, 'sans libellé : rien à relier');
  assert.equal(undecided(shape({ proposal: 'lier' }), as('lier', 'id-x'), false), false, 'liée par l\'analyse');
  assert.equal(undecided(shape({ kind: 'relation' }), as('dessin'), false), false, 'un trait n\'est pas à décider');
  assert.equal(undecided(shape(), as('lier'), true), true, '« Lier » sans objet reste à décider');
});

test('Z2 : les filtres font une partition, une forme à décider n\'est pas aussi dans « Dessin »', () => {
  const rows: [DrawioRow, DrawioChoice, boolean][] = [
    [shape(), as('dessin'), false], [shape(), as('dessin'), true], [shape({ proposal: 'lier' }), as('lier', 'x'), false],
    [shape(), as('lier'), true], [shape({ label: '' }), as('dessin'), false], [shape({ kind: 'relation' }), { ...as('créer'), typeKey: 'flux' }, false],
  ];
  assert.deepEqual(rows.map(([r, c, e]) => bucket(r, c, e)), ['decider', 'dessin', 'lier', 'decider', 'dessin', 'créer']);
});

test('ligne incomplète : lien sans objet, création sans type, homonymes non départagés', () => {
  assert.equal(incomplete(shape(), as('lier'), true), true);
  assert.equal(incomplete(shape(), as('créer'), true), true);
  assert.equal(incomplete(shape({ candidates: [{ id: 'a' }, { id: 'b' }] }), as('dessin'), false), true);
  assert.equal(incomplete(shape({ candidates: [{ id: 'a' }, { id: 'b' }] }), as('dessin'), true), false);
  assert.equal(incomplete(shape(), as('lier', 'id-x'), true), false);
});

test('« désigne aussi un autre objet » : cochée d\'office pour « + », « / » ou « et » entre deux noms', () => {
  for (const l of ['Bus + ETL', 'Bus+ETL', 'CRM / Portail', 'Paie et RH']) assert.equal(designatesTwo(l), true, l);
  for (const l of ['Portail', 'Recouvrement', 'Etude', 'Oracle factu', '+', 'Et']) assert.equal(designatesTwo(l), false, l);
});

test('flèche touchée par un lien fait à la main : la ligne dit qu\'elle sera reprise au réimport', () => {
  const arrow = shape({ key: 'p/e', kind: 'relation', label: '', sourceKey: 'p/a', targetKey: 'p/b' });
  const proposals: Record<string, DrawioChoice['action']> = { 'p/a': 'dessin', 'p/b': 'lier' };
  assert.equal(relinkedByHand(arrow, (k) => (k === 'p/a' ? as('lier', 'id-x') : undefined), (k) => proposals[k]), true);
  assert.equal(relinkedByHand(arrow, () => undefined, (k) => proposals[k]), false, 'rien de relié à la main');
  assert.equal(relinkedByHand(arrow, (k) => (k === 'p/b' ? as('lier', 'id-y') : undefined), (k) => proposals[k]), false, 'déjà lié par l\'analyse');
});

test('R4 : « Retenir comme autre nom » cochée d\'office quand le libellé ressemble à un nom (ratifié par le PO)', () => {
  for (const l of ['Portail', 'Paiement CB', 'Compta', 'Mon espace web abonnés']) assert.equal(looksLikeName(l), true, l);
  for (const l of ['Ondine (à décommissionner)', 'Bus + ETL', 'À confirmer : reprise', 'reprise a confirmer', 'un deux trois quatre cinq', '  '])
    assert.equal(looksLikeName(l), false, l);
  assert.equal(nameKey('  Mon  Espace-Eau '), 'mon espace eau');
  assert.equal(aliasable('Portail', 'Mon Espace Eau'), true);
  assert.equal(aliasable('capta', 'CAPTA'), false, 'déjà le nom : pas de case');
  assert.equal(aliasable('Portail', null), false, 'pas d\'objet choisi');
});

test('pied des résultats et bilan', () => {
  assert.equal(resultsFoot(8, 23), '8 premiers résultats sur 23 : précisez la recherche.');
  assert.equal(resultsFoot(3, 3), '');
  assert.equal(summary(9, 7, 0, 12, 1), '9 liens dont 7 choisis par vous, 0 création, 12 formes gardées comme dessin · 1 forme ne désigne qu\'à moitié');
  assert.equal(summary(1, 0, 2, 1, 0), '1 lien, 2 créations, 1 forme gardée comme dessin');
  assert.equal(summary(4, 3, 0, 10, 0, 7), '4 liens dont 3 choisis par vous, 0 création, 10 formes gardées comme dessin · 7 formes non décidées resteront du dessin');
  assert.equal(summary(2, 2, 0, 0, 0, 0, 2), '2 liens dont 2 choisis par vous, 0 création, 0 forme gardée comme dessin · 2 autres noms retenus, partiront vers Archi à l\'export');
  assert.equal(summary(4, 3, 0, 9, 0, 8, 2), '4 liens dont 3 choisis par vous, 0 création, 9 formes gardées comme dessin · 8 formes non décidées resteront du dessin · 2 autres noms retenus, partiront vers Archi à l\'export', 'les autres noms en dernier, avant « voir »');
  assert.equal(summary(1, 1, 0, 0, 0, 0, 1), '1 lien dont 1 choisi par vous, 0 création, 0 forme gardée comme dessin · 1 autre nom retenu, partira vers Archi à l\'export');
});
