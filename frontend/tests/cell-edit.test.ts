// Tests de cell-edit.ts (saisie dans la case, EV-18 E1), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { CELL_ORDER, anchorRight, arrowCell, cellForm, cellValues, nextCell, typingKey } from '../src/app/step-form.ts';
import type { LaneColumn } from '../src/app/lanes-reading.ts';

const item = (id: string, via: string | null = null, viaKind: string | null = null, viaId: string | null = null) =>
  ({ id, name: id, typeLabel: '', via, viaKind, viaId, capability: null });
const col: LaneColumn = {
  id: 's1', name: 'Instruire', kind: 'etape', tasks: ['Lire', 'Décider'], automatic: false,
  layers: { qui: [item('Agent')], applications: [item('GESTDEM', 'Gestion des dossiers', 'service', 'svc1')], donnees: [item('Dossier', 'lu et écrit'), item('Plan', 'lu')] },
};

test('saisie dans la case : Tab parcourt la colonne puis passe au nom de la suivante ; Maj+Tab remonte ; rien au bout', () => {
  assert.deepEqual(CELL_ORDER, ['name', 'roles', 'tools', 'reads', 'writes', 'tasks']);
  assert.deepEqual(nextCell(3, { index: 0, field: 'name' }, 1), { index: 0, field: 'roles' });
  assert.deepEqual(nextCell(3, { index: 0, field: 'tasks' }, 1), { index: 1, field: 'name' });
  assert.deepEqual(nextCell(3, { index: 1, field: 'name' }, -1), { index: 0, field: 'tasks' });
  assert.equal(nextCell(3, { index: 2, field: 'tasks' }, 1), null);
  assert.equal(nextCell(3, { index: 0, field: 'name' }, -1), null);
});

test('saisie dans la case : les flèches changent de colonne ou de case, sans sortir de la grille', () => {
  assert.deepEqual(arrowCell(3, { index: 1, field: 'tools' }, 'ArrowLeft'), { index: 0, field: 'tools' });
  assert.deepEqual(arrowCell(3, { index: 1, field: 'tools' }, 'ArrowDown'), { index: 1, field: 'reads' });
  assert.equal(arrowCell(3, { index: 2, field: 'tools' }, 'ArrowRight'), null);
  assert.equal(arrowCell(3, { index: 0, field: 'name' }, 'ArrowUp'), null);
  assert.equal(arrowCell(3, { index: 0, field: 'name' }, 'Enter'), null);
});

test('saisie dans la case : les valeurs montrées, l\'outil par son service', () => {
  assert.deepEqual(cellValues(col, 'name'), ['Instruire']);
  assert.deepEqual(cellValues(col, 'tools'), ['Gestion des dossiers']);
  assert.deepEqual(cellValues(col, 'reads'), ['Dossier', 'Plan']);
  assert.deepEqual(cellValues(col, 'writes'), ['Dossier']);
  assert.deepEqual(cellValues(col, 'tasks'), ['Lire', 'Décider']);
});

test('saisie dans la case : seule la case change ; le reste de l\'étape est celui du préremplissage', () => {
  const { form, known } = cellForm(col, 'tools', [' Téléphonie ', 'téléphonie', '']);
  assert.deepEqual(form.tools, ['Téléphonie'], 'nettoyé, sans doublon');
  assert.deepEqual(form.roles, ['Agent']);
  assert.deepEqual(form.reads, ['Dossier', 'Plan']);
  assert.equal(form.tasks, 'Lire\nDécider');
  assert.equal(form.stepId, 's1');
  assert.deepEqual(known.outil, ['svc1']);
  assert.equal(cellForm(col, 'tasks', ['Un', ' ', 'Deux']).form.tasks, 'Un\nDeux');
  assert.equal(cellForm(col, 'name', [' Instruire la demande ']).form.name, 'Instruire la demande');
});

test('saisie dans la case : une étape nouvelle n\'a que son nom, sa position, sa phase et la place de la rupture', () => {
  const { form } = cellForm(null, 'name', [' Pré-qualifier '], { after: 'a', phase: 'Réception', ruptureGoes: 'apres' });
  assert.equal(form.stepId, null);
  assert.equal(form.name, 'Pré-qualifier');
  assert.equal(form.after, 'a');
  assert.equal(form.phase, 'Réception');
  assert.equal(form.ruptureGoes, 'apres');
});

test('saisie dans la case : ancrage à droite pour les trois dernières colonnes ; frappe directe', () => {
  assert.deepEqual([0, 9, 10, 12].map((i) => anchorRight(i, 13)), [false, false, true, true]);
  assert.equal(anchorRight(2, 3), false, 'un processus court part toujours de la gauche');
  assert.equal(typingKey({ key: 'G' }), true);
  assert.equal(typingKey({ key: 'z', ctrlKey: true }), false);
  assert.equal(typingKey({ key: 'Enter' }), false);
});
