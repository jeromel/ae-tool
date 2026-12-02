// Tests d'EV-18 E4 (remplacer pour cette étape ou renommer partout, maquette §4.3), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { autoChoices, renameQuestion, renameReach, renameTargets, renamings, type PlanResult } from '../src/app/step-form.ts';

const line = {
  key: 'renommage:outil:gestion des dossiers dict', field: 'renommage', typed: 'Gestion des dossiers DICT', state: 'a-choisir', objectId: null, typeKey: null, by: 'outil',
  candidates: [{ id: 'app-1', name: 'Gestion des dossiers', typeKey: 'application', where: 'sert aussi à 5 autres étapes dans 3 processus : A, B, C' }],
};

test('E4 : la question dit l’ancien et le nouveau nom ; remplacer d’abord, renommer ensuite, avec où l’objet sert', () => {
  const q = renameQuestion(line);
  assert.equal(q.legend, '« Gestion des dossiers » devient « Gestion des dossiers DICT »');
  assert.deepEqual(q.options.map((o) => o.value), ['remplacer', 'app-1']);
  assert.equal(q.options[0].label, 'Remplacer pour cette étape seulement');
  assert.equal(q.options[0].hint, 'une application nouvelle « Gestion des dossiers DICT » ; l’ancienne reste pour les autres étapes');
  assert.equal(q.options[1].label, 'Renommer l’application partout');
  assert.equal(q.options[1].hint, 'elle sert aussi à 5 autres étapes dans 3 processus : A, B, C');
  assert.equal(renameQuestion({ ...line, by: 'role' }).options[1].label, 'Renommer l’acteur partout');
});

test('E4 : jamais de réponse d’avance, même si le candidat est l’objet déjà relié à l’étape', () => {
  const r = { lines: [line], problems: [], applied: false, processId: 'p', stepId: 's', recognized: 0, new: 1, toChoose: 1 } as PlanResult;
  assert.deepEqual(autoChoices(r, { outil: ['app-1'] }, {}), {});
  assert.equal(renamings(r).length, 1);
});

test('E4 : renommer depuis le menu dit avant les étapes et les processus touchés', () => {
  assert.equal(renameReach({ steps: 3, processes: ['P', 'Q'] }), 'Sert à 3 étapes dans 2 processus : P, Q. Toutes verront le nouveau nom.');
  assert.equal(renameReach({ steps: 1, processes: ['P'] }), 'Sert à 1 étape dans 1 processus : P. Elle verra le nouveau nom.');
  assert.equal(renameReach({ steps: 0, processes: [] }), 'Ne sert à aucune étape.');
});

test('E4 : le menu propose l’acteur, l’outil par son service, et les données, sans doublon', () => {
  const item = (id: string, name: string, extra: object = {}) => ({ id, name, typeLabel: '', via: null, viaKind: null, viaId: null, capability: null, ...extra });
  const c = { id: 's', name: 'Étape', kind: 'etape', layers: {
    qui: [item('r1', 'Agent')],
    applications: [item('a1', 'ATLAS', { viaKind: 'service', via: 'Service cartographique', viaId: 'sv1' })],
    donnees: [item('d1', 'Dossier', { via: 'lu' }), item('d1', 'Dossier', { via: 'écrit' })],
  } } as never;
  assert.deepEqual(renameTargets(c).map((o) => `${o.id}:${o.name}`), ['r1:Agent', 'sv1:Service cartographique', 'd1:Dossier']);
});
