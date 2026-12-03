// Tests d'EV-18 E5 (coller plusieurs étapes dans un processus existant), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { insertTitle, pastedList, phaseChoice, ruptureSides } from '../src/app/step-form.ts';

test('E5 : deux lignes non vides ou plus font une liste ; une seule reste un nom', () => {
  assert.equal(pastedList('Recevoir\r\n\r\n- Instruire\n'), 'Recevoir\n- Instruire');
  assert.equal(pastedList('Recevoir\n\n'), null);
  assert.equal(pastedList(''), null);
});

test('E5, M10 : le titre de l’aperçu compte les étapes et les tâches', () => {
  assert.equal(insertTitle(3), '3 étapes à insérer');
  assert.equal(insertTitle(3, 2), '3 étapes et 2 tâches à insérer');
  assert.equal(insertTitle(1, 1, 'à créer'), '1 étape et 1 tâche à créer');
});

test('W1 : plusieurs étapes collées, la question de rupture nomme la première et la dernière', () => {
  assert.deepEqual(ruptureSides(['A', 'B', 'C']), { before: 'avant « A », la première collée', after: 'après « C », la dernière collée' });
  assert.deepEqual(ruptureSides(['A']), { before: 'avant la nouvelle étape', after: 'après la nouvelle étape' });
});

test('W2 : un « + » entre deux phases demande laquelle ; au milieu d’une phase, en tête ou à la fin, non', () => {
  const step = (phase: number) => ({ column: {} as never, number: 0, phase, rupture: null });
  const steps = [step(1), step(1), step(2)];
  const phases = [{ name: 'Réception', index: 1 }, { name: 'Traitement', index: 2 }];
  assert.deepEqual(phaseChoice(steps, phases, 2), ['Réception', 'Traitement']);
  assert.equal(phaseChoice(steps, phases, 1), null);
  assert.equal(phaseChoice(steps, phases, 0), null);
  assert.equal(phaseChoice(steps, phases, 3), null);
});
