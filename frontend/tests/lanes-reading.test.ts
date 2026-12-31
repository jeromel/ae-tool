// Tests de lanes-reading.ts (vue d'un processus en couloirs, EV-13), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { nonLinear, AUTOMATIC_LABEL, automaticText, LANE_BANDS, cellLabel, lanesSubtitle, tools, actorsText, laneLayout, phaseHue, whoCell, producedData, readData, proposedCount, anyProposed, ruptureLabel, toolNames, cutRanks, type LaneColumn } from '../src/app/lanes-reading.ts';

const item = (name: string, via: string | null = null, viaKind: string | null = null) =>
  ({ id: name, name, typeLabel: '', via, viaKind, viaId: null, capability: null });
const step = (id: string, rupture: string | null = null, number: number | null = null): LaneColumn => ({
  id, name: id, kind: 'etape', layers: {}, tasks: [],
  next: { relationId: 'r-' + id, to: '', rupture, reason: rupture ? 'ressaisie' : null, number },
});

test('couloirs : les étapes des phases à la suite, numérotées ; une phase couvre ses étapes', () => {
  const phase = (id: string, steps: LaneColumn[]): LaneColumn => ({ id, name: id, kind: 'phase', layers: {}, steps });
  const { phases, steps } = laneLayout([phase('P1', [step('a'), step('b', 'B → C', 1)]), phase('P2', [step('c')]), phase('P3', [step('d'), step('e')])]);
  assert.deepEqual(phases.map((p) => [p.name, p.start, p.span]), [['P1', 1, 2], ['P2', 3, 1], ['P3', 4, 2]]);
  assert.deepEqual(steps.map((s) => `${s.number}${s.column.id}:${s.phase}`), ['1a:0', '2b:0', '3c:1', '4d:2', '5e:2']);
  assert.equal(steps[1].rupture?.rupture, 'B → C', 'la rupture part de l\'étape b');
  assert.equal(steps[0].rupture, null, 'un passage sans rupture n\'en est pas une');
  assert.deepEqual(phases.map((p) => p.index), [0, 1, 2], 'le rang donne la teinte');
});

test('couloirs : un processus sans phases donne ses étapes seules, sans bande de phases (P2)', () => {
  const { phases, steps } = laneLayout([step('a'), step('b')]);
  assert.equal(phases.length, 0);
  assert.deepEqual(steps.map((s) => [s.number, s.phase]), [[1, null], [2, null]]);
});

test('couloirs : l\'outil par sa fonction (service applicatif) ou par son nom, sans doublon', () => {
  const apps = [item('DICT Express', 'Gestion des dossiers', 'service'), item('ATLAS SIG'), item('DICT Express', 'Gestion des dossiers', 'service')];
  assert.deepEqual(toolNames(apps, 'fonction'), ['Gestion des dossiers', 'ATLAS SIG']);
  assert.deepEqual(toolNames(apps, 'nom'), ['DICT Express', 'ATLAS SIG']);
});

test('couloirs : la donnée qui passe est ce que l\'étape écrit ; les acteurs se lisent « A + B »', () => {
  const data = [item('Dossier enrichi', 'lu'), item('Dossier validé', 'écrit'), item('Pièce', 'lu et écrit'), item('Tronçon', 'utilisé')];
  assert.deepEqual(producedData(data).map((d) => d.name), ['Dossier validé', 'Pièce']);
  assert.equal(actorsText([item('Agent réseau'), item('Entreprise de travaux')]), 'Agent réseau + Entreprise de travaux');
  assert.equal(actorsText([]), '');
});

test('couloirs : une rupture se lit « Rupture n°k » puis « de → vers »', () => {
  assert.deepEqual(ruptureLabel({ relationId: 'r', to: 'x', rupture: 'Collecte → intégration', reason: 'r', number: 1 }),
    { title: 'Rupture potentielle n°1', name: 'Collecte → intégration' });
});

test('couloirs : cinq teintes de phase sans le rouge des ruptures, qui reviennent au-delà', () => {
  assert.deepEqual([0, 1, 2, 3, 4, 5].map(phaseHue), ['9', '1', '6', '7', '2', '9']);
  assert.ok(![0, 1, 2, 3, 4].map(phaseHue).includes('3'), 'jamais le rouge (domaine 3)');
  assert.equal(phaseHue(null), null);
});

test('R1 : « Système (exécution automatique) » se distingue d\'un acteur non renseigné ; une phase mixte a les deux', () => {
  assert.equal(AUTOMATIC_LABEL, 'Système (exécution automatique)', 'les mots de l\'image du PO');
  assert.equal(automaticText('Traitements automatiques'), 'Traitements automatiques', 'le mot propre de l\'étape');
  assert.equal(automaticText(null), AUTOMATIC_LABEL, 'sans mot : le défaut');
  assert.equal(automaticText('  '), AUTOMATIC_LABEL, 'un mot vide vaut absence');
  assert.deepEqual(whoCell([], true), { actors: [], automatic: true, empty: false });
  assert.deepEqual(whoCell([], false), { actors: [], automatic: false, empty: true });
  const mixte = whoCell([item('Guichet unique')], true);
  assert.equal(mixte.actors.length, 1, 'l\'acteur reste seul compté');
  assert.ok(mixte.automatic && !mixte.empty);
});

test('fidélité : la case dit le nom de la relation, sinon celui de l\'objet ; outils avec leur famille', () => {
  const agent = { ...item('Agent réseau'), label: 'Agent de ligne' };
  assert.equal(cellLabel(agent), 'Agent de ligne');
  assert.equal(cellLabel(item('Guichet unique')), 'Guichet unique');
  assert.equal(actorsText([{ ...item('Agent réseau'), label: 'Agent' }, { ...item('Entreprise de travaux'), label: 'Tiers' }]), 'Agent + Tiers');
  const carto = { ...item('ATLAS SIG', 'Consultation de la cartographie', 'service'), label: 'Service cartographique' };
  const mobile = { ...item('TERRAIN+', 'Outil mobile terrain', 'service'), family: 'mobile' };
  assert.deepEqual(tools([carto, mobile], 'fonction'), [{ name: 'Service cartographique', family: 'bureau' }, { name: 'Outil mobile terrain', family: 'mobile' }]);
  assert.deepEqual(tools([carto, mobile], 'nom').map((t) => t.name), ['ATLAS SIG', 'TERRAIN+'], 'par le nom : l\'application, jamais le libellé');
  assert.equal(LANE_BANDS.tools, 'Outils / systèmes');
  assert.match(lanesSubtitle('fonction'), /volontairement désignés par leur fonction/);
});

test('couloirs, donnée lue (lot 3) : « lu : » seulement si elle n\'arrive pas déjà par la flèche entrante', () => {
  const prev = [item('Demande', 'écrit'), item('Plan', 'lu')];
  const cur = [item('Demande', 'lu'), item('Référentiel', 'lu'), item('Avis', 'écrit'), item('Dossier', 'lu et écrit'), item('Référentiel', 'lu')];
  assert.deepEqual(readData(cur, prev).map((d) => d.name), ['Référentiel'], 'la demande arrive par la flèche ; le dossier passe sur la sienne ; sans doublon');
  assert.deepEqual(readData([item('Demande', 'lu')], null).map((d) => d.name), ['Demande'], 'première étape : rien n\'entre');
  assert.deepEqual(readData([item('Demande', 'lu')], [item('Demande', 'lu et écrit')]).map((d) => d.name), [], 'lu et écrit avant : elle arrive');
});

test('couloirs, R4 : les éléments « Proposé » comptés une fois, phases, étapes et objets des cases', () => {
  const p = (name: string) => ({ ...item(name), proposed: true });
  const st = (id: string, proposed: boolean, layers: LaneColumn['layers']): LaneColumn => ({ id, name: id, kind: 'etape', layers, proposed });
  const cols: LaneColumn[] = [{ id: 'P1', name: 'P1', kind: 'phase', layers: {}, proposed: true, steps: [
    st('a', true, { qui: [p('Agent')], applications: [item('GRC')], donnees: [p('Avis')] }),
    st('b', false, { qui: [p('Agent')], donnees: [item('Demande')] }),
  ] }];
  assert.equal(proposedCount(cols), 4, 'la phase, l\'étape a, l\'agent (une fois), l\'avis');
  assert.equal(anyProposed([item('GRC'), p('X')]), true);
  assert.equal(anyProposed([item('GRC')]), false);
});

test('T1 : deux ruptures sur des passages voisins, la seconde descend d’une ligne ; trois de suite alternent ; isolées, toutes en haut', () => {
  const r = (x: boolean) => ({ rupture: x ? {} : null });
  assert.deepEqual(cutRanks([r(true), r(false), r(true), r(false)]), [0, 0, 0, 0]);
  assert.deepEqual(cutRanks([r(false), r(true), r(true), r(false)]), [0, 0, 1, 0]);
  assert.deepEqual(cutRanks([r(true), r(true), r(true), r(false), r(true)]), [0, 1, 0, 0, 0]);
});

test('Les rangs parallèles ne remplacent pas les positions physiques des couloirs', () => {
  const phase = { ...step('phase'), steps: [
    { ...step('test'), gateway: 'exclusive', rank: 1, branched: true },
    { ...step('a'), rank: 2, branched: true },
    { ...step('b'), rank: 2, branched: true },
  ] };
  assert.ok(nonLinear([phase]));
  assert.deepEqual(laneLayout([phase]).steps.map(s => [s.number, s.column.rank]), [[1,1],[2,2],[3,2]]);
  assert.equal(nonLinear([step('ancien')]), false);
});

test('Les sorties multiples et les retours excluent la saisie linéaire', () => {
  const p = { relationId: 'r', targetId: 'b', targetName: 'B', isReturn: false };
  assert.equal(nonLinear([{ ...step('a'), passages: [p] }]), false);
  assert.ok(nonLinear([{ ...step('a'), passages: [{ ...p, isReturn: true }] }]));
  assert.ok(nonLinear([{ ...step('a'), passages: [p, { ...p, relationId:'r2', targetId:'c' }] }]));
});
