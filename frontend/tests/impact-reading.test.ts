// Tests de impact-reading.ts (maquette « analyse d'impact selon l'objet, et qui sert qui »), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { type Nature, type ReachedItem, carriers, impactRange, cellRank, countersOf, natureOf, readingOf, servesTable, subjectOf } from '../src/app/impact-reading.ts';

/**
 * « Gestion des contrats », capacité, en amont : Contrats Web et GED Juridique la portent ; srv-bdd-03 sert les deux ;
 * srv-app-12 sert Contrats Web ; VLAN 140 est sous srv-app-12 ; Signature électronique n'a aucune infrastructure.
 * Un projet est aussi en amont (il n'est ni ligne ni cellule).
 */
const R = (id: string, depth: number, from: string[], typeKey: string, layer: string): ReachedItem =>
  ({ id, name: id, typeKey, layer, depth, via: 'sert', direction: 'amont', from });
const CAP = 'cap';
const reached: ReachedItem[] = [
  R('Contrats Web', 1, [CAP], 'application', 'applicative'),
  R('GED Juridique', 1, [CAP], 'application', 'applicative'),
  R('Signature électronique', 1, [CAP], 'application', 'applicative'),
  R('Projet X', 1, [CAP], 'projet', 'transformation'),
  R('srv-app-12', 2, ['Contrats Web'], 'noeud', 'technique'),
  R('srv-bdd-03', 2, ['Contrats Web', 'GED Juridique'], 'noeud', 'technique'),
  R('srv-ged-01', 2, ['GED Juridique'], 'noeud', 'technique'),
  R('VLAN 140', 3, ['srv-app-12'], 'reseau', 'technique'),
  { ...R('Processus aval', 1, [CAP], 'processus', 'metier'), direction: 'aval' },
];
const NATURES: Record<string, Nature> = { application: 'application', noeud: 'technique', reseau: 'technique', logiciel: 'technique',
  processus: 'metier', capacite: 'capacite', projet: 'autre' };
const types = { isApplication: (t: string) => t === 'application', isCapability: (t: string) => t === 'capacite',
  natureOf: (t: string) => NATURES[t] ?? 'autre' };

test('la nature décide du sens lu en premier et des titres (I1, I2)', () => {
  assert.equal(subjectOf(natureOf(['capacite'], 'Capability')), 'porte');
  assert.equal(subjectOf(natureOf([], 'BusinessProcess')), 'porte');
  assert.equal(subjectOf(natureOf(['application'], 'ApplicationComponent')), 'application');
  assert.equal(subjectOf(natureOf(['infrastructure'], 'Node')), 'technique');
  assert.equal(subjectOf(natureOf(['donnee'], 'DataObject')), 'donnee');
  assert.equal(readingOf('porte').first, 'amont');
  assert.equal(readingOf('porte').titles.amont, 'Ce qui la porte');
  assert.equal(readingOf('technique').first, 'aval');
  assert.equal(readingOf('donnee').titles.amont, 'Qui l\'utilise');
  assert.equal(readingOf('application').table, null);
});

// Revue de coût d'EV-06 de Colbert, §5 : la lecture ne dépend jamais de la clé d'une couche (décision 002).
test('nature : rôles d\'abord, puis concept transcodé ; aucune clé de couche', () => {
  assert.equal(natureOf([], 'ApplicationService'), 'application', 'service applicatif sans rôle');
  assert.equal(natureOf([], 'ApplicationFunction'), 'fonction', 'bloc fonctionnel : porte, et pont vers les applications');
  assert.equal(natureOf([], 'BusinessObject'), 'donnee', 'objet métier : une donnée, pas du métier');
  assert.equal(natureOf(['partage'], 'Node'), 'technique');
  assert.equal(natureOf(['processus'], null), 'metier', 'rôle sans concept');
  assert.equal(natureOf(['application'], 'Grouping'), 'application', 'le rôle l\'emporte sur le concept');
  assert.equal(natureOf([], 'Grouping'), 'regroupement', 'zone du plan d\'occupation des sols : ni porteuse ni pont');
  assert.equal(readingOf(subjectOf('regroupement')).titles.aval, 'Ce qu\'elle regroupe', 'une zone ne tombe pas (Camille §3)');
  assert.deepEqual(countersOf('regroupement', reached, types), [], 'aucun compteur de gravité');
  assert.equal(natureOf([], 'WorkPackage'), 'autre');
});

test('lignes : un métamodèle aux couches renommées garde la même lecture', () => {
  // Même données, mais la « couche » portée par chaque objet est un nom quelconque : seule la nature compte.
  const renamed = reached.map((r) => ({ ...r, layer: 'couche-' + r.layer.length }));
  assert.deepEqual([...carriers(CAP, 'porte', renamed, types)].sort(), [...carriers(CAP, 'porte', reached, types)].sort());
  assert.deepEqual(countersOf('porte', renamed, types).map((x) => x.value), countersOf('porte', reached, types).map((x) => x.value));
});

test('compteurs : pour une capacité, les applications qui la portent, pas « 0 application en aval » (I3)', () => {
  const c = countersOf('porte', reached, types);
  assert.deepEqual(c.map((x) => `${x.value} ${x.label}`), ['3 applications qui la portent', '4 objets techniques en dessous']);
});

test('qui sert qui : une ligne par application, l\'infrastructure partagée sous chacune avec « aussi » (I4)', () => {
  const rows = servesTable(reached, 'amont', (r) => types.isApplication(r.typeKey), (r) => r.layer === 'technique');
  assert.deepEqual(rows.map((r) => r.name), ['Contrats Web', 'GED Juridique', 'Signature électronique']);
  const web = rows[0];
  assert.deepEqual(web.direct.map((i) => i.name), ['srv-app-12', 'srv-bdd-03']);
  assert.deepEqual(web.direct.find((i) => i.name === 'srv-bdd-03')!.also, ['GED Juridique']);
  assert.deepEqual(web.below.map((i) => i.name), ['VLAN 140'], 'au-delà du premier niveau : replié');
  assert.deepEqual(rows[1].direct.map((i) => `${i.name}:${i.also.join('+')}`), ['srv-bdd-03:Contrats Web', 'srv-ged-01:']);
  assert.equal(rows[2].direct.length + rows[2].below.length, 0, 'Signature : aucune infrastructure connue');
});

test('qui sert qui : on ne traverse pas une autre ligne, et l\'autre sens n\'entre pas dans le tableau', () => {
  const chained: ReachedItem[] = [
    R('A', 1, [CAP], 'application', 'applicative'),
    R('B', 2, ['A'], 'application', 'applicative'), // B alimente A par un flux
    R('srv-b', 3, ['B'], 'noeud', 'technique'),
  ];
  const rows = servesTable(chained, 'amont', (r) => types.isApplication(r.typeKey), (r) => r.layer === 'technique');
  assert.deepEqual(rows.map((r) => `${r.name}:${[...r.direct, ...r.below].map((i) => i.name).join(',')}`), ['A:', 'B:srv-b']);
  assert.equal(servesTable(reached, 'aval', (r) => types.isApplication(r.typeKey), () => true).length, 0);
});

test('depuis un serveur : applications touchées, capacités qu\'elles portent', () => {
  const down: ReachedItem[] = [
    { ...R('ONDINE', 1, ['srv'], 'application', 'applicative'), direction: 'aval' },
    { ...R('Facturer', 2, ['ONDINE'], 'capacite', 'strategie'), direction: 'aval' },
  ];
  const rows = servesTable(down, 'aval', (r) => types.isApplication(r.typeKey), (r) => types.isCapability(r.typeKey));
  assert.deepEqual(rows.map((r) => `${r.name}:${r.direct.map((i) => i.name).join(',')}`), ['ONDINE:Facturer']);
  assert.deepEqual(countersOf('technique', down, types).map((x) => x.value), [1, 1]);
});

test('lignes : une application qui ne porte la capacité que par le flux d\'une autre, ou par la capacité parente, n\'est pas une ligne', () => {
  const list: ReachedItem[] = [
    R('A', 1, [CAP], 'application', 'applicative'),
    R('Proc', 1, [CAP], 'processus', 'metier'),
    R('Parent', 1, [CAP], 'capacite', 'strategie'),
    R('P', 2, ['Proc'], 'application', 'applicative'), // sert le processus qui réalise la capacité : la porte
    R('F', 2, ['A'], 'application', 'applicative'), // alimente A par un flux : ne la porte pas
    R('Q', 2, ['Parent'], 'application', 'applicative'), // porte la capacité parente : ne porte pas celle-ci
  ];
  const rows = carriers(CAP, 'porte', list, types);
  assert.deepEqual([...rows].sort(), ['A', 'P']);
  assert.equal(countersOf('porte', list, types, rows)[0].value, 2);
});

test('cellule : un composant partagé se montre, mais n\'élargit pas le périmètre', () => {
  const list: ReachedItem[] = [
    R('App', 1, [CAP], 'application', 'applicative'),
    R('Windows', 2, ['App'], 'logiciel', 'technique'),
    R('VM-1', 3, ['Windows'], 'noeud', 'technique'),
    R('VM-2', 3, ['Windows'], 'noeud', 'technique'),
    R('VM-A', 2, ['App'], 'noeud', 'technique'),
    R('Grappe', 3, ['VM-A'], 'noeud', 'technique'),
  ];
  const [row] = servesTable(list, 'amont', (r) => r.id === 'App', (r) => r.layer === 'technique');
  assert.deepEqual(row.direct.map((i) => i.name), ['VM-A', 'Windows']);
  assert.deepEqual(row.below.map((i) => i.name), ['Grappe'], 'la grappe de la VM, pas les VM du logiciel partagé');
});

test('compteurs : avec un tableau, le second compte les objets distincts de ses cellules', () => {
  const rows = new Set(['Contrats Web', 'GED Juridique', 'Signature électronique']);
  const c = countersOf('porte', reached, types, rows, new Set(['srv-app-12', 'srv-bdd-03']));
  assert.deepEqual(c.map((x) => x.value), [3, 2]);
});

// Revue de Camille (0.15.14), I5 à I7.
test('cellule infrastructure : la machine d\'abord, puis le logiciel, puis le poste ; type de chaque objet donné (I6)', () => {
  assert.equal(cellRank([], 'Node'), 0);
  assert.equal(cellRank([], 'CommunicationNetwork'), 0);
  assert.equal(cellRank([], 'SystemSoftware'), 1);
  assert.equal(cellRank(['poste', 'infrastructure'], 'Device'), 2, 'un poste est un équipement, mais vient en dernier');
  const list: ReachedItem[] = [
    R('App', 1, [CAP], 'application', 'applicative'),
    R('Windows', 2, ['App'], 'logiciel', 'technique'),
    R('PC', 2, ['App'], 'poste', 'technique'),
    R('VM-A', 2, ['App'], 'noeud', 'technique'),
  ];
  const rank = (k: string) => ({ noeud: 0, logiciel: 1, poste: 2 } as Record<string, number>)[k] ?? 1;
  const [row] = servesTable(list, 'amont', (r) => r.id === 'App', (r) => r.layer === 'technique', rank);
  assert.deepEqual(row.direct.map((i) => `${i.name}:${i.typeKey}`), ['VM-A:noeud', 'Windows:logiciel', 'PC:poste']);
});

test('libellés : le compteur dit ce qu\'il compte, le bloc replié dit ce qu\'il contient (I5, I7)', () => {
  assert.equal(countersOf('porte', reached, types)[1].label, 'objets techniques en dessous');
  assert.equal(readingOf('porte').table!.others, 'Reliés plus loin, sans la porter');
  assert.equal(readingOf('technique').table!.others, 'Reliés plus loin');
});

test('La limite de parcours est inclusive et accordée à la distance', () => {
  assert.equal(impactRange(1), 'jusqu’à 1 relation');
  assert.equal(impactRange(5), 'jusqu’à 5 relations');
});
