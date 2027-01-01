// Tests de project-sheet-model.ts (031b, la page d'un projet), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  bandOffsets, byDate, calculatedPointGroups, layerCount, zoneColumns, zoneLabel, changeRows, changesTsv, flowSummary, groupedBands, layout, linkingObjects, look,
  pointGroups, position, scene, sheetNotices, shortCode, STATIC_EXPORT_HELP, STATIC_EXPORT_LABEL, timeline, verdict, GROUP_ABOVE,
  type SheetAnalysis, type SheetItem, type SheetMilestone, type SheetState, type SheetScenario,
} from '../src/app/project-sheet-model.ts';

const obj = (id: string, band: string, extra: Partial<SheetItem> = {}): SheetItem =>
  ({ id, kind: 'objet', name: id, typeKey: 'application', layer: 'applicative', mark: null, touched: false, band, ...extra });
const rel = (id: string, s: string, t: string, extra: Partial<SheetItem> = {}): SheetItem =>
  ({ id, kind: 'relation', name: id, typeKey: 'flux', layer: '', mark: null, touched: false, sourceId: s, targetId: t, ...extra });

const J1: SheetMilestone = { scenarioId: 's2', scenarioName: 'S2 · SMTPS', stepId: 'j1', stepName: 'J1 · mise en service', date: '2027-03-01', afterLabel: null };
const J2: SheetMilestone = { scenarioId: 's3', scenarioName: 'S3 · en ligne', stepId: 'j2', stepName: 'J2 · bascule', date: '2027-09-30', afterLabel: 'après « fin »' };

const st = (stepId: string, stepName: string, items: SheetItem[]): SheetState => ({ stepId, stepName, items, changesByLayer: {}, issues: [] });
const analysis = (status: string, milestones: SheetMilestone[] = [], changes: SheetAnalysis['changes'] = [], attention: SheetAnalysis['attention'] = []): SheetAnalysis =>
  ({ scenarios: [{ id: 's', name: 'S · option', status, touchedNames: [] }], milestones, changes, attention });

test('les jalons se rangent par date, un jalon sans date après les datés', () => {
  const sans = { ...J1, stepId: 'x', date: null };
  assert.deepEqual(byDate([J2, sans, J1]).map((m) => m.stepId), ['j1', 'j2', 'x']);
  assert.equal(shortCode('J1 · mise en service'), 'J1');
});

test("les positions sont calculées sur l'union des jalons : un objet ajouté à J2 a sa place dès J1", () => {
  const s1 = st('j1', 'J1', [obj('a', 'applications', { zone: 'notre SI', touched: true })]);
  const s2 = st('j2', 'J2', [obj('a', 'applications', { zone: 'notre SI', touched: true }), obj('b', 'applications', { zone: 'hébergement de Novadesk', mark: 'ajouté', touched: true })]);
  const lay = layout([s1, s2]);
  assert.ok(lay.boxes.has('b'));
  // La frontière : « notre SI » à gauche, l'éditeur à droite.
  assert.ok(lay.boxes.get('a')!.x < lay.boxes.get('b')!.x);
  assert.deepEqual(lay.zones.map((z) => z.label), ['Notre SI', 'Hébergement de Novadesk']);
  // À J1, la zone de Novadesk est vide : sa place reste, son nom ne se dit pas.
  assert.deepEqual(scene([s1, s2], 0, new Set(['applications']), new Set(['flux']), lay, new Map()).zones.map((z) => z.label), ['Notre SI']);
});

test('cocher une couche fait glisser les bandes sans déplacer les objets dans leur bande', () => {
  const s = st('j1', 'J1', [obj('m', 'metier'), obj('a', 'applications', { zone: 'notre SI' }), obj('v', 'infrastructure', { typeKey: 'chemin' })]);
  const lay = layout([s]);
  const seule = bandOffsets(new Set(['applications']), lay.heights);
  const trois = bandOffsets(new Set(['metier', 'applications', 'infrastructure']), lay.heights);
  assert.equal(seule.applications, 0);
  assert.equal(trois.applications, lay.heights.metier);
  assert.equal(seule.metier, undefined);
  const p1 = position('a', lay, seule, new Set())!, p3 = position('a', lay, trois, new Set())!;
  assert.equal(p1.x, p3.x);
  assert.equal(p3.y - p1.y, lay.heights.metier);
  assert.equal(position('m', lay, seule, new Set()), null);
});

test("un objet de liaison d'une couche non cochée se dessine en pointillé ; un objet non relié, non", () => {
  const items = [
    obj('a', 'applications', { zone: 'notre SI' }), obj('c', 'applications', { zone: 'hébergement de Novadesk' }),
    obj('vpn', 'infrastructure', { typeKey: 'chemin', mark: 'ajouté' }), obj('srv', 'infrastructure', { typeKey: 'noeud' }),
    rel('f', 'a', 'c'), rel('p', 'f', 'vpn', { typeKey: 'association', mark: 'ajouté' }),
  ];
  const s = st('j1', 'J1', items);
  const apps = new Set(['applications']);
  const linking = linkingObjects(s, apps);
  assert.deepEqual([...linking], ['vpn']);
  const lay = layout([s]);
  const p = position('vpn', lay, bandOffsets(apps, lay.heights), linking)!;
  assert.ok(p.ghost);
  assert.equal(position('srv', lay, bandOffsets(apps, lay.heights), linking), null);
  // Infrastructure cochée : le chemin est à sa place, sans pointillé.
  const all = new Set(['applications', 'infrastructure']);
  assert.equal(position('vpn', lay, bandOffsets(all, lay.heights), linkingObjects(s, all))!.ghost, false);
});

test('signes : la marque du jalon vient du serveur ; « (J1) » pour une marque posée plus tôt ; gris pour un voisin', () => {
  const s1 = st('j1', 'J1 · mise en service', [obj('b', 'applications', { mark: 'ajouté', touched: true }), obj('n', 'applications')]);
  const s2 = st('j2', 'J2 · bascule', [obj('b', 'applications', { touched: true, since: 'J1 · mise en service' }), obj('n', 'applications')]);
  assert.deepEqual(look([s1, s2], 0, 'b'), { tone: 'added', sign: '+', since: null });
  assert.deepEqual(look([s1, s2], 1, 'b'), { tone: 'earlier', sign: '', since: 'J1' });
  assert.equal(look([s1, s2], 1, 'n').tone, 'neighbour');
  // Modifié de nouveau à J2 : le serveur remet la marque, l'interface la montre telle quelle.
  const s3 = st('j2', 'J2', [obj('b', 'applications', { mark: 'modifié', touched: true })]);
  assert.deepEqual(look([s1, s3], 1, 'b'), { tone: 'modified', sign: '~', since: null });
  assert.equal(layerCount({ ...s1, changesByLayer: { applications: 3 } }, 'applications'), 3);
});

test('zones : notre SI, l’origine inconnue s’il y en a, puis un hébergeur par colonne', () => {
  assert.deepEqual(zoneColumns(['hébergement de Novadesk', 'notre SI', 'SaaS, éditeur non renseigné : B', 'notre SI']),
    ['notre SI', 'hébergement de Novadesk', 'SaaS, éditeur non renseigné : B']);
  assert.deepEqual(zoneColumns(['', 'notre SI']), ['notre SI', '']);
  assert.equal(zoneLabel(''), 'Origine inconnue');
});

test(`au-delà de ${GROUP_ABOVE} objets touchés, une bande se regroupe ; les flux changés se comptent par application`, () => {
  const many = Array.from({ length: GROUP_ABOVE + 1 }, (_, i) => obj(`o${i}`, 'applications', { touched: true }));
  assert.deepEqual([...groupedBands(st('j', 'J', many))], ['applications']);
  assert.equal(groupedBands(st('j', 'J', many.slice(0, GROUP_ABOVE))).size, 0);
  const s = st('j', 'J', [obj('csit', 'applications', { touched: true }), obj('x', 'applications'), obj('y', 'applications', { mark: 'ajouté' }),
    rel('f1', 'x', 'csit', { mark: 'ajouté' }), rel('f2', 'y', 'csit', { mark: 'ajouté' }), rel('f3', 'x', 'csit')]);
  const sum = flowSummary(s, new Set(['flux']));
  assert.deepEqual(sum.get('csit'), { changed: 2, sign: '~' });
  assert.equal(sum.get('y')!.sign, '+');
});

test('P5 : tri par jalon (dates), puis créer, modifier, retirer ; « Copier » donne un texte tabulé', () => {
  const ch = (id: string, action: string, stepId: string, stepName: string) =>
    ({ changeId: id, sign: '', action, element: `objet ${id}\tavec tab`, stepId, stepName, scenarioName: 'S2 · SMTPS' });
  const rows = changeRows([ch('r', 'retrait', 'j2', 'J2 · bascule'), ch('a', 'ajout', 'j2', 'J2 · bascule'), ch('m', 'modification', 'j1', 'J1 · mise en service')], [J2, J1]);
  assert.deepEqual(rows.map((r) => r.changeId), ['m', 'a', 'r']);
  assert.deepEqual(rows.map((r) => r.milestone), ['J1 · mise en service', 'J2 · bascule', 'J2']);
  assert.equal(rows[0].word, 'modifier');
  const tsv = changesTsv(rows).split('\n');
  assert.equal(tsv[0], 'Jalon\tAction\tType\tÉlément\tScénario');
  assert.equal(tsv[1].split('\t').length, 5);
  assert.equal(tsv[1].split('\t')[4], 'S2');
  // « commun » (S2, calculé au serveur) remplace le code du scénario.
  assert.equal(changeRows([{ ...ch('c', 'ajout', 'j1', 'J1 · x'), common: true }], [J1])[0].scenario, 'commun');
});

test('P6 : anomalies en tête, A1 en une ligne par chemin avec ses nombres par jalon, E2 en une seule ligne', () => {
  const g = pointGroups([
    { code: 'A1', stepId: 'j2', message: 'VPN : 3 flux', ids: [], subject: 'VPN', count: 3 },
    { code: 'A1', stepId: 'j1', message: 'VPN : 4 flux', ids: [], subject: 'VPN', count: 4 },
    { code: 'E2', stepId: 'j1', message: 'PAIE RH …', ids: [], subject: 'PAIE RH', count: 1 },
    { code: 'E2', stepId: 'j2', message: 'Annuaire …', ids: [], subject: 'Annuaire', count: 1 },
    { code: 'E2', stepId: 'j2', message: 'PAIE RH …', ids: [], subject: 'PAIE RH', count: 1 },
    { code: 'A4', stepId: 'j1', message: '2 flux portent des données personnelles.', ids: [] },
    { code: 'A4', stepId: 'j2', message: '2 flux portent des données personnelles.', ids: [] },
  ], [J2, J1]);
  assert.deepEqual(g.borders.map((l) => l.text), ['VPN : 4 flux à J1, 3 flux à J2.']);
  assert.equal(g.anomalies.length, 1);
  assert.equal(g.anomalies[0].text, '2 applications sans échéance de socle connue : Annuaire, PAIE RH.');
  assert.equal(g.anomalies[0].steps, 'J1, J2');
  assert.deepEqual(g.personal.map((l) => l.steps), ['J1, J2']);
  assert.ok(g.checked.some((c) => c.startsWith('aucun objet retiré')));
  assert.ok(!g.checked.some((c) => c.startsWith('aucun flux ne passe')));
});

test('la frise : un losange par jalon dans l’ordre des dates, une barre bornée pour le provisoire, une flèche pour la cible', () => {
  const sc = (id: string, role: string | null, until: SheetScenario['until'] = null, status = 'Retenu'): SheetScenario =>
    ({ id, name: `${id.toUpperCase()} · x`, status, role, until, touchedNames: [] });
  const t = timeline([J2, J1], [sc('s2', 'provisoire', { scenarioName: 'S3', date: '2027-09-30' }), sc('s3', 'cible'), sc('s1', null, null, 'Écarté')], 600)!;
  assert.deepEqual(t.milestones.map((m) => m.code), ['J1', 'J2']);
  assert.ok(t.milestones[0].x < t.milestones[1].x);
  assert.equal(t.bars.length, 2);
  const [s2, s3] = t.bars;
  assert.equal(s2.arrow, false);
  assert.equal(Math.round(s2.to), Math.round(t.milestones[1].x));
  assert.equal(s3.arrow, true);
  assert.equal(s3.verdict, 'retenu, cible déduite, à confirmer');
  assert.equal(verdict(sc('s1', null, null, 'Écarté')), 'écarté');
  assert.equal(timeline([{ ...J1, date: null }], [], 600), null);
});

test('R2-A : sans scénario retenu, P3 à P6 disent non calculé et P6 ne déclare aucun contrôle vérifié', () => {
  const page = analysis('Proposé');
  const notices = sheetNotices(page);
  for (const message of [notices.timeline, notices.impacts, notices.changes, notices.attention]) assert.match(message!, /non calcul/);
  assert.match(notices.attention!, /pour ce scénario/);
  assert.equal(calculatedPointGroups(page), null);
});

test('R2-A : un scénario retenu sans étape projetée ne fait pas passer des zéros pour des contrôles calculés', () => {
  const page = analysis('Retenu');
  const notices = sheetNotices(page);
  for (const message of [notices.timeline, notices.impacts, notices.changes, notices.attention]) assert.match(message!, /aucune étape projetée/);
  assert.equal(calculatedPointGroups(page), null);
});

test('R2-A : jalon non daté et zéro changement se distinguent des analyses non calculées', () => {
  const page = analysis('Retenu', [{ ...J1, date: null }]);
  const notices = sheetNotices(page);
  assert.match(notices.timeline!, /Aucun jalon daté/);
  assert.equal(notices.impacts, null);
  assert.match(notices.changes!, /Aucun changement saisi/);
  assert.equal(notices.attention, null);
  assert.ok(calculatedPointGroups(page));
  const withChange = analysis('Retenu', [J1], [{ changeId: 'c', sign: '+', action: 'ajout', element: 'VM', stepId: 'j1', stepName: 'J1', scenarioName: 'S' }]);
  assert.deepEqual(sheetNotices(withChange), { timeline: null, impacts: null, changes: null, attention: null });
});

test('R2-A : export statique, son libellé dit la lecture seule et son contenu', () => {
  assert.equal(STATIC_EXPORT_LABEL, 'Exporter en lecture seule (ZIP)');
  assert.match(STATIC_EXPORT_HELP, /consultation statique du projet et du périmètre calculé/);
  assert.match(STATIC_EXPORT_HELP, /sans modification hors ligne ni retour terrain/);
});
