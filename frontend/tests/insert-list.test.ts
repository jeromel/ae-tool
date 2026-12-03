// Tests d'EV-18 E5 (coller plusieurs étapes dans un processus existant), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { insertTitle, pastedList } from '../src/app/step-form.ts';

test('E5 : deux lignes non vides ou plus font une liste ; une seule reste un nom', () => {
  assert.equal(pastedList('Recevoir\r\n\r\n- Instruire\n'), 'Recevoir\n- Instruire');
  assert.equal(pastedList('Recevoir\n\n'), null);
  assert.equal(pastedList(''), null);
});

test('E5 : le titre de l’aperçu compte les étapes et dit où', () => {
  assert.equal(insertTitle(3, 'entre 4 et 5'), '3 étapes à insérer entre 4 et 5');
  assert.equal(insertTitle(1, ''), '1 étape à insérer');
});
