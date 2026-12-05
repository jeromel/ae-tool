import { test } from 'node:test';
import assert from 'node:assert/strict';
import { copyRole, masterCandidates, masterQuestion } from '../src/app/data-master-rules.ts';

const card = {
  masters: [{ appId: 'crm', appName: 'CRM Usagers' }],
  copies: [{ appId: 'mee', appName: 'Mon Espace Eau', role: 'Relais' }, { appId: 'fac', appName: 'Facturation', role: null }, { appId: 'crm', appName: 'CRM Usagers', role: 'Consommateur' }],
};

test('EV-23 : le maître actuel puis les applications qui accèdent à la donnée, sans doublon', () => {
  assert.deepEqual(masterCandidates(card).map((c) => `${c.name} : ${c.note}`), ['CRM Usagers : maître actuel', 'Mon Espace Eau : y accède (relais)', 'Facturation : y accède']);
});

test('EV-23 : la question « remplacer ou ajouter » seulement quand un autre maître existe', () => {
  assert.equal(masterQuestion(card.masters, 'crm'), null);
  assert.equal(masterQuestion([], 'crm'), null);
  const q = masterQuestion(card.masters, 'mee');
  assert.equal(q?.text, 'La donnée a déjà pour maître CRM Usagers.');
  assert.equal(q?.replace, 'Remplacer : CRM Usagers devient une copie, en relais');
});

test('EV-23 : le rôle d\'une copie se dit, sauf consommateur', () => {
  assert.deepEqual([copyRole('Relais'), copyRole('Consommateur'), copyRole(null)], ['relais', null, null]);
});
