// Régression du 03/12 : « Noter » pour toute application dès qu'on peut modifier, notée ou non (revue de Camille).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { decisionHint, scoreAction, unratedLine } from '../src/app/notation.ts';

test('« Noter » suit le rôle, pas l\'existence d\'une notation', () => {
  assert.equal(scoreAction(true, false, true), 'Noter', 'application jamais notée, contributeur : la porte existe');
  assert.equal(scoreAction(true, true, true), 'Noter', 'application notée, contributeur');
  assert.equal(scoreAction(true, true, false), 'Voir la notation', 'lecteur, notation existante');
  assert.equal(scoreAction(true, false, false), null, 'lecteur, rien à voir');
  assert.equal(scoreAction(false, false, true), null, 'pas une application : rien à noter');
  assert.equal(unratedLine(1), '1 application pas encore notée');
  assert.equal(unratedLine(12), '12 applications pas encore notées');
});

test('ligne « Décision » sans décision calculée : pas encore notée, ou notation incomplète', () => {
  assert.equal(decisionHint(true, false), 'pas encore notée');
  assert.equal(decisionHint(true, true), 'notation incomplète', 'notée, calcul incomplet : ce n\'est pas « pas encore notée »');
  assert.equal(decisionHint(false, false), null, 'pas une application');
});
