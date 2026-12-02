// Tests du retrait d'une étape (EV-18 E3, maquette de Camille §4.5), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { removalReady, removalTitle } from '../src/app/step-form.ts';

test('E3 : le titre nomme l’étape par son numéro et son nom', () => {
  assert.equal(removalTitle({ number: 7, stepName: 'Prise de contact' }), "Retirer l'étape 7 « Prise de contact » de ce processus ?");
});

test('E3 : sans question, on peut retirer ; avec une question, seulement après une réponse proposée, aucune d’avance', () => {
  const none = { question: null, options: [], problems: [] };
  assert.equal(removalReady(none, null), true);
  const q = { question: 'La rupture n°2 « Intégration → dossier » …', options: [{ value: 'garder', label: 'Sur le nouvel enchaînement 2 → 4' }, { value: 'retirer', label: 'Elle est retirée' }], problems: [] };
  assert.equal(removalReady(q, null), false, 'aucune réponse cochée d’avance');
  assert.equal(removalReady(q, 'sortie'), false, 'une réponse hors de la question ne compte pas');
  assert.equal(removalReady(q, 'garder'), true);
  assert.equal(removalReady({ ...none, problems: ['Étape introuvable dans ce processus.'] }, null), false, 'un problème bloque');
});
