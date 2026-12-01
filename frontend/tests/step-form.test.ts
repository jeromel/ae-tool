// Tests de step-form.ts (formulaire « Ajouter ou modifier une étape », lot 3 tranche 1a), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { afterOptions, afterValue, autoChoices, candidateLabel, emptyForm, lineFor, phaseFor, planInput, prefill, ruptureAt, stateMark, summary, type PlanResult } from '../src/app/step-form.ts';
import { laneLayout, type LaneColumn } from '../src/app/lanes-reading.ts';

const item = (id: string, via: string | null = null, viaKind: string | null = null, viaId: string | null = null) =>
  ({ id, name: id, typeLabel: '', via, viaKind, viaId, capability: null });

test('formulaire : prérempli depuis une étape ; l\'outil servi par un service se dit par le service', () => {
  const c: LaneColumn = {
    id: 's1', name: 'Instruire', kind: 'etape', tasks: ['Lire', 'Décider'], automatic: false,
    layers: {
      qui: [item('Agent')],
      applications: [item('GESTDEM', 'Gestion des dossiers', 'service', 'svc1'), item('GESTDEM2', 'Gestion des dossiers', 'service', 'svc1'), item('SIG')],
      donnees: [item('Dossier', 'lu et écrit'), item('Plan', 'lu'), item('Avis', 'écrit')],
    },
  };
  const { form, known } = prefill(c);
  assert.equal(form.stepId, 's1');
  assert.deepEqual(form.roles, ['Agent']);
  assert.deepEqual(form.tools, ['Gestion des dossiers', 'SIG'], 'un service une fois, puis l\'application directe');
  assert.deepEqual(form.reads, ['Dossier', 'Plan']);
  assert.deepEqual(form.writes, ['Dossier', 'Avis']);
  assert.equal(form.tasks, 'Lire\nDécider');
  assert.deepEqual(known.outil, ['svc1', 'svc1', 'SIG'], 'l\'objet relié est le service');
});

test('formulaire : l\'entrée du plan ; une étape modifiée ne porte ni phase ni position', () => {
  const f = { ...emptyForm('a', 'Réception'), name: ' Contrôler ', roles: ['Agent', ' '], tasks: 'Un\n\n Deux ', automaticLabel: 'ignoré' };
  const added = planInput({ processId: 'p' }, f, {});
  assert.deepEqual(added.step, { stepId: null, name: 'Contrôler', phase: 'Réception', afterStepId: 'a', roles: ['Agent'], tools: [], reads: [], writes: [],
    tasks: ['Un', 'Deux'], automatic: false, automaticLabel: null, ruptureGoes: null });
  const edited = planInput({ processId: 'p' }, { ...f, stepId: 's' }, { 'role:x': 'id' });
  assert.equal(edited.step!.phase, null);
  assert.equal(edited.step!.afterStepId, null);
  assert.deepEqual(edited.choices, { 'role:x': 'id' });
  const created = planInput({ newProcessName: 'P', capability: 'C' }, null, {});
  assert.deepEqual(created, { newProcessName: 'P', capability: 'C', step: null, choices: {} });
});

const result = (lines: PlanResult['lines']): PlanResult => ({
  lines, problems: [], applied: false, processId: null, stepId: null,
  recognized: lines.filter((l) => l.state === 'reconnu').length, new: lines.filter((l) => l.state === 'nouveau').length,
  toChoose: lines.filter((l) => l.state === 'a-choisir').length,
});
const line = (field: string, typed: string, state: string, candidates: string[] = []) =>
  ({ key: `${field}:${typed.toLowerCase()}`, field, typed, state, objectId: null, typeKey: null, candidates: candidates.map((id) => ({ id, name: typed, typeKey: 't' })) });

test('formulaire : marque de chaque valeur, bilan, homonyme résolu par l\'objet déjà relié', () => {
  const r = result([line('role', 'Agent', 'reconnu'), line('outil', 'GESTDEM', 'nouveau'), line('ecrit', 'Avis', 'nouveau'), line('lu', 'Dossier', 'a-choisir', ['d1', 'd2'])]);
  assert.equal(stateMark(lineFor(r, 'role', ' agent ')).word, 'reconnu', 'casse et espaces ignorés');
  assert.equal(stateMark(lineFor(r, 'lu', 'Dossier')).tone, 'choose');
  assert.equal(stateMark(lineFor(r, 'lu', 'Autre')).word, '', 'pas encore simulé');
  assert.equal(summary(r), '1 reconnu, 2 nouveaux, 1 à choisir');
  assert.deepEqual(autoChoices(r, { lu: ['d2'] }, {}), { 'lu:dossier': 'd2' });
  assert.deepEqual(autoChoices(r, {}, {}), {}, 'sinon, l\'utilisateur choisit');
  assert.deepEqual(autoChoices(r, { lu: ['d2'] }, { 'lu:dossier': 'nouveau' }), { 'lu:dossier': 'nouveau' }, 'un choix fait n\'est pas repris');
});

test('formulaire : positions, phase proposée, rupture sur le passage d\'insertion', () => {
  const step = (id: string, rupture: string | null = null): LaneColumn =>
    ({ id, name: id.toUpperCase(), kind: 'etape', layers: {}, next: { relationId: 'r' + id, to: '', rupture, reason: null, number: rupture ? 1 : null } });
  const { phases, steps } = laneLayout([
    { id: 'P1', name: 'Réception', kind: 'phase', layers: {}, steps: [step('a'), step('b', 'B → C')] },
    { id: 'P2', name: 'Instruction', kind: 'phase', layers: {}, steps: [step('c')] },
  ]);
  assert.deepEqual(afterOptions(steps).map((o) => o.label), ['En tête', 'Après 1. A', 'Après 2. B', 'Après 3. C']);
  assert.deepEqual([0, 1, 3].map((i) => afterValue(steps, i)), ['debut', 'a', 'c']);
  assert.equal(phaseFor(steps, phases, 'b'), 'Réception');
  assert.equal(phaseFor(steps, phases, 'c'), 'Instruction');
  assert.equal(phaseFor(steps, phases, 'debut'), 'Réception', 'en tête : la phase de la première');
  assert.equal(phaseFor(steps, [], 'a'), '', 'sans phases');
  assert.equal(ruptureAt(steps, 'b'), 'B → C');
  assert.equal(ruptureAt(steps, 'a'), null);
  assert.equal(ruptureAt(steps, 'c'), null, 'à la fin : pas de passage');
});

test('formulaire, R1 et R5 : la marque nomme l\'objet reconnu par un mot de case ; un homonyme dit où il sert, sans identifiant', () => {
  const l = { key: 'role:gestionnaire', field: 'role', typed: 'Gestionnaire', state: 'reconnu', objectId: 'g1', typeKey: 't', by: 'mot',
    candidates: [{ id: 'g1', name: 'Gestionnaire des déclarations', typeKey: 't', where: 'Rôle · sert à Contrôle administratif' }] };
  assert.equal(stateMark(l).word, 'reconnu : Gestionnaire des déclarations (affiché « Gestionnaire »)');
  assert.equal(stateMark({ ...l, by: 'autre-nom', typed: 'GD' }).word, 'reconnu : Gestionnaire des déclarations (autre nom)');
  assert.equal(stateMark({ ...l, by: 'nom' }).word, 'reconnu');
  assert.equal(candidateLabel(l.candidates[0]), 'Gestionnaire des déclarations — Rôle · sert à Contrôle administratif');
  assert.ok(!candidateLabel(l.candidates[0]).includes('g1'), 'jamais d\'identifiant');
});
