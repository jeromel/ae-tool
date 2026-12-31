import { test } from 'node:test';
import assert from 'node:assert/strict';
import { differences, needsReview, tokens } from '../src/app/features/qualification/drawing-reconciliation.ts';

const link = {token:'a',page:'P',label:'Vérifier → Classer',kind:'Passage'};
test('Les retraits sont individuels, explicites et limités aux liens encore autorisés', () => {
  const blocked = {...link,token:'b',blocked:'À retirer dans Archi'};
  assert.deepEqual(tokens([link,blocked], new Set()), []);
  assert.deepEqual(tokens([link,blocked], new Set(['a','b','ancien'])), ['a']);
  assert.deepEqual(tokens([{...link,blocked:'Protégé'}], new Set(['a'])), []);
  assert.deepEqual(tokens(undefined, new Set(['a'])), []);
});

test('Les écarts distinguent suppressions graphiques et archivages', () => {
  assert.deepEqual(differences([{change:'nouveau'},{change:'inchangé'},{change:'modifié'},{}],
    [{pageId:'p',viewName:'Vue',shapes:['A','B'],links:3}]), {added:1,changed:1,kept:1,removed:5});
  assert.equal(needsReview({change:'inchangé',proposal:'lier'}), false);
  assert.equal(needsReview({change:'modifié',proposal:'créer'}), true);
  assert.equal(needsReview({proposal:'créer'}), true);
  assert.equal(needsReview({proposal:'dessin'}), false);
});
