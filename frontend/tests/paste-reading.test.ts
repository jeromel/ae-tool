// Tests de M10 (lignes en retrait : tâches de l'étape au-dessus), hors navigateur. La lecture du HTML (DOMParser) est
// recettée dans le navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { indentLines, tabIndent } from '../src/app/paste-reading.ts';

test('M10 : niveau 1 sans retrait, niveaux 2 et plus en retrait d’une tabulation, espaces ramassés, lignes vides ôtées', () => {
  assert.equal(indentLines([{ depth: 1, text: ' Recevoir  la demande ' }, { depth: 2, text: 'Vérifier' }, { depth: 3, text: 'Horodater' }, { depth: 1, text: ' ' }, { depth: 1, text: 'Instruire' }]),
    'Recevoir la demande\n\tVérifier\n\tHorodater\nInstruire');
});

test('M10 : Tab en début de ligne met en retrait, Maj+Tab l’en sort ; ailleurs, Tab quitte le champ', () => {
  const v = 'Recevoir\nVérifier';
  assert.deepEqual(tabIndent(v, 9, 9, false), { value: 'Recevoir\n\tVérifier', start: 10, end: 10 });
  assert.deepEqual(tabIndent('Recevoir\n\tVérifier', 10, 10, true), { value: 'Recevoir\nVérifier', start: 9, end: 9 });
  assert.equal(tabIndent(v, 12, 12, false), null, 'au milieu de la ligne');
  assert.equal(tabIndent(v, 9, 12, false), null, 'avec une sélection');
  assert.equal(tabIndent(v, 0, 0, true), null, 'rien à ôter');
});
