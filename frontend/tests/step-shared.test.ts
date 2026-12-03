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
