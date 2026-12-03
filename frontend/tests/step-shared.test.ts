// Garde décidée par Haussman (03/12) : modifier une étape partagée entre processus le dit avant la saisie, hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { sharedNote } from '../src/app/step-form.ts';

test('une étape partagée dit les autres processus, jamais celui où l’on est', () => {
  const column = { inProcesses: [{ id: 'p1', name: 'Instruire un permis' }, { id: 'p2', name: 'Instruire un certificat' }, { id: 'p3', name: 'Contrôler' }] };
  assert.equal(sharedNote(column, 'p1'), 'Cette étape sert aussi à « Instruire un certificat », « Contrôler » : la modifier la change aussi là-bas.');
});

test('une étape qui ne sert qu’ici ne dit rien', () => {
  assert.equal(sharedNote({ inProcesses: [{ id: 'p1', name: 'Instruire un permis' }] }, 'p1'), null);
  assert.equal(sharedNote({}, 'p1'), null);
  assert.equal(sharedNote(null, 'p1'), null);
});

// Y1 de Camille : la forme courte de la mise en garde d'homonyme (M9), les noms complets dans l'infobulle.
import { homonymLine } from '../src/app/step-form.ts';

test('homonyme : un processus au nom court est nommé ; sinon leur nombre ; les noms dans l’infobulle', () => {
  assert.equal(homonymLine(['Instruire un permis'])?.text, 'même nom dans « Instruire un permis » · ce sera une étape à part');
  assert.equal(homonymLine(['Traitement d\'une déclaration de travaux'])?.text, 'même nom dans 1 autre processus · ce sera une étape à part');
  const two = homonymLine(['Instruire un permis', 'Rappeler']);
  assert.equal(two?.text, 'même nom dans 2 autres processus · ce sera une étape à part');
  assert.equal(two?.title, 'Une étape de ce nom existe dans « Instruire un permis », « Rappeler »');
  assert.equal(homonymLine([]), null);
  assert.equal(homonymLine(undefined), null);
});
