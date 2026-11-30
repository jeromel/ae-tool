// Tests de chains-reading.ts (écran « Chaînes et processus », EV-06), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { OFF_CHAIN, carriesImpact, chainDomains, dataRow, noPlaceText, triggerText, cellLine, chainQuery, choosableLayers, domainQuery, emptyText, hueOf, layerQuery, moreDirectText, objectQuery, offMark, offTouchText, openChain, stepsByChain, tabMark, touchedSummary, viaText, mergedItems, impactTileText, phaseApps, phaseHosts, firstHosts } from '../src/app/chains-reading.ts';

const I = (id: string, capability: string | null, via: string | null = null, viaKind: string | null = null) =>
  ({ id, name: id.toUpperCase(), typeLabel: 'Application', via, viaKind, viaId: null, capability });

test('« via » nomme la nature du maillon, sauf l\'application sous un serveur', () => {
  assert.equal(viaText({ via: 'Relever les compteurs', viaKind: 'capacite' }), 'via la capacité Relever les compteurs');
  assert.equal(viaText({ via: 'Souscrire un abonnement', viaKind: 'processus' }), 'via le processus Souscrire un abonnement');
  assert.equal(viaText({ via: 'ONDINE', viaKind: 'application' }), 'via ONDINE');
  assert.equal(viaText({ via: 'écrit', viaKind: 'acces' }), 'écrit');
  assert.equal(viaText({ via: null, viaKind: null }), null);
});

test('teinte du domaine par son rang, neutre au-delà de 9', () => {
  assert.equal(hueOf(0), '1');
  assert.equal(hueOf(8), '9');
  assert.equal(hueOf(9), null);
  assert.equal(hueOf(-1), null);
});

test('cellule vide : « Renseigner » sauf pour les projets, qui ne sont pas un trou', () => {
  assert.deepEqual(emptyText('applications'), { text: 'Aucune application', link: true });
  assert.deepEqual(emptyText('projets'), { text: 'Aucun projet', link: false });
});

test('résumé de l\'impact : il compte les étapes et les chaînes, accordés', () => {
  assert.equal(touchedSummary('VM-FACT-01', 'Serveur', 3, 1), 'VM-FACT-01 · Serveur — touche 3 étapes dans 1 chaîne.');
  assert.match(touchedSummary('VM-X', 'Serveur', 0, 0), /ne touche aucune étape/);
  assert.equal(touchedSummary('VM-SIG-01', 'Serveur', 0, 0, 2), 'VM-SIG-01 · Serveur — ne touche aucune chaîne ; touche 2 processus hors chaîne.', 'E9');
  assert.equal(touchedSummary('X', 'Serveur', 1, 1, 1), 'X · Serveur — touche 1 étape dans 1 chaîne et 1 processus hors chaîne.');
  assert.equal(offTouchText({ stepName: 'Localiser les réseaux concernés', via: [{ name: 'ATLAS SIG' }] }), 'Localiser les réseaux concernés, via ATLAS SIG');
  assert.equal(offTouchText({ stepName: null, via: [] }), 'le processus entier');
  assert.equal(moreDirectText(8), '+ 2 autres');
  assert.equal(moreDirectText(7), '+ 1 autre');
  assert.equal(moreDirectText(6), null);
});

test('C10 : chaque réglage ne touche que sa clé de l\'adresse ; changer de couche garde l\'objet désigné', () => {
  const merge = (q: Record<string, string | null>, change: Record<string, string | null>) => ({ ...q, ...change });
  let q: Record<string, string | null> = { chaine: 'ch-eau', couche: null, objet: null, domaine: null };
  q = merge(q, objectQuery('vm-fact-01'));
  assert.equal(q['chaine'], null, 'désigner un objet rouvre sur la première chaîne touchée (revue §4.1)');
  q = merge(q, chainQuery('ch-incident'));
  q = merge(q, layerQuery('serveurs'));
  assert.deepEqual(q, { chaine: 'ch-incident', couche: 'serveurs', objet: 'vm-fact-01', domaine: null });
  q = merge(q, domainQuery(null, 'dom-1'));
  q = merge(q, layerQuery('aucune'));
  assert.deepEqual(q, { chaine: 'ch-incident', couche: null, objet: 'vm-fact-01', domaine: 'dom-1' });
  assert.deepEqual(objectQuery(null), { objet: null }, 'effacer l\'objet garde la chaîne ouverte');
  assert.deepEqual(domainQuery('dom-1', 'dom-1'), { domaine: null }, 'second clic : annule le filtre');
});

test('ligne d\'une couche : noms dédoublonnés, directs d\'abord, indirects regroupés par nature', () => {
  const items = [I('ondine', 'c1'), I('ondine', 'c2'), I('mee', 'c1', 'Souscrire', 'processus'), I('capta', 'c3', 'Relever', 'capacite'), I('mee', 'c2', 'Autre', 'processus')];
  const line = cellLine(items, 'applications');
  assert.deepEqual(line.direct.map((i) => i.id), ['ondine', 'capta'], 'ONDINE une seule fois, CAPTA directe (E10)');
  assert.deepEqual(line.indirect.map((g) => [g.label, g.items.map((i) => i.id).join(',')]), [['par processus', 'mee']]);
});

test('E10 : les applications d\'une sous-capacité ou d\'un service sont directes ; seul « par processus » se replie', () => {
  const line = cellLine([I('capta', 'c3', 'Relever les compteurs', 'capacite'), I('atlas', 'c4', 'Consultation', 'service'), I('mee', 'c1', 'Souscrire', 'processus')], 'applications');
  assert.deepEqual(line.direct.map((i) => i.id), ['capta', 'atlas'], 'CAPTA sous Relever (C3)');
  assert.deepEqual(line.indirect.map((g) => g.kind), ['processus']);
});

test('serveurs et projets : le « via » est leur chemin normal, tous directs', () => {
  const line = cellLine([I('vm1', 'c1', 'ONDINE', 'application'), I('vm1', 'c1', 'RECOUVR', 'application')], 'serveurs');
  assert.deepEqual([line.direct.map((i) => i.id), line.indirect.length], [['vm1'], 0]);
});

test('onglet touché : « ● N étapes », rien sinon', () => {
  assert.equal(tabMark(3), '● 3 étapes');
  assert.equal(tabMark(1), '● 1 étape');
  assert.equal(tabMark(0), null);
});

test('couches au choix : plus de bouton « Capacités », « Aucune » en dernier (arbitrage PO 27/11)', () => {
  assert.deepEqual(choosableLayers(['capacites', 'processus', 'applications', 'serveurs', 'projets']), ['processus', 'applications', 'serveurs', 'projets', 'aucune']);
  assert.deepEqual(layerQuery('aucune'), { couche: null }, '« Aucune » est la couche par défaut : rien dans l\'adresse');
});

test('onglet ouvert : celui de l\'adresse, sinon la première chaîne touchée, sinon la première chaîne', () => {
  const ids = ['ch-facture', 'ch-incident', 'ch-eau'];
  const none = new Map<string, number>();
  const touched = stepsByChain([{ chainId: 'ch-incident' }, { chainId: 'ch-eau' }, { chainId: 'ch-incident' }]);
  assert.equal(touched.get('ch-incident'), 2);
  assert.equal(openChain(ids, null, none, true), 'ch-facture');
  assert.equal(openChain(ids, null, touched, true), 'ch-incident');
  assert.equal(openChain(ids, 'ch-facture', touched, true), 'ch-facture', 'un onglet non touché reste ouvrable');
  assert.equal(openChain(ids, 'inconnue', none, true), 'ch-facture');
  assert.equal(openChain(ids, OFF_CHAIN, none, true), OFF_CHAIN);
  assert.equal(openChain(ids, OFF_CHAIN, none, false), 'ch-facture', 'pas d\'onglet Hors chaîne sans processus hors chaîne');
  assert.equal(openChain([], null, none, true), OFF_CHAIN);
  assert.equal(openChain(ids, null, none, true, true), OFF_CHAIN, 'E9 : seuls des processus hors chaîne touchés');
  assert.equal(openChain(ids, null, touched, true, true), 'ch-incident', 'une chaîne touchée passe avant');
  assert.equal(offMark(2), '● 2 touchés');
  assert.equal(offMark(0), null);
});

test('§6 de la revue : une application arrivée par deux capacités de la même étape est une seule entrée', () => {
  const line = cellLine([I('ondine', 'c1'), I('ondine', 'c2', 'Souscrire', 'processus'), I('mee', 'c1')], 'applications');
  assert.deepEqual(line.direct.map((i) => i.id), ['ondine', 'mee']);
  assert.equal(line.indirect.length, 0, 'déjà directe : pas répétée dans les indirects');
});

test('§4.3 : le porteur de l\'impact est l\'objet désigné ou un maillon de son chemin', () => {
  const via = [{ id: 'ondine' }];
  assert.equal(carriesImpact('ondine', 'vm-fact-01', via), true, 'ONDINE, hébergée par VM-FACT-01');
  assert.equal(carriesImpact('laboqual', 'laboqual', []), true, 'l\'application désignée elle-même');
  assert.equal(carriesImpact('secto', 'laboqual', []), false);
});

test('§4.5 : processus sans place, support ou à rattacher', () => {
  assert.deepEqual(noPlaceText(null), { text: 'Ne fait partie d\'aucune chaîne de valeur', attach: true });
  assert.deepEqual(noPlaceText('cœur'), { text: 'Ne fait partie d\'aucune chaîne de valeur', attach: true }, 'E7 : un constat, pas « aucune chaîne · Rattacher »');
  assert.deepEqual(noPlaceText('support'), { text: 'Processus de support : ne fait partie d\'aucune chaîne', attach: false });
});

test('§4.4 : la légende ne montre que les domaines de la chaîne affichée, dans l\'ordre de la carte', () => {
  const domains = [{ id: 'd1', name: 'Relation' }, { id: 'd2', name: 'Eau potable' }, { id: 'd3', name: 'Patrimoine' }, { id: 'd4', name: 'Ressources' }];
  const domainOf = { c1: 'd3', c2: 'd1', c3: 'd2', c4: 'd4' };
  const cols = [
    { id: 's1', kind: 'etape', capabilities: [{ id: 'c1' }], layers: { applications: [{ capability: 'c2' }] } },
    { id: 'c3', kind: 'capacite', capabilities: [], layers: {} },
  ];
  assert.deepEqual(chainDomains(cols, domainOf, domains).map((d) => d.id), ['d1', 'd2', 'd3'], 'd4 n\'est pas dans la chaîne');
});

test('E12 : les données d\'une étape en deux lignes, « Lit » et « Écrit » ; lue et écrite, dans les deux', () => {
  const d = [{ name: 'Tronçon', via: 'lu' }, { name: 'Réponse', via: 'écrit' }, { name: 'Dossier', via: 'lu et écrit' }, { name: 'Plan', via: 'utilisé' }];
  assert.deepEqual(dataRow(d, 'lit').map((i) => i.name), ['Tronçon', 'Dossier']);
  assert.deepEqual(dataRow(d, 'ecrit').map((i) => i.name), ['Réponse', 'Dossier']);
  assert.deepEqual(dataRow(d, 'utilise').map((i) => i.name), ['Plan']);
});

test('E11 : « Déclenché par » nomme l\'étape seulement si ce n\'est pas la première', () => {
  assert.equal(triggerText({ name: 'Réception d\'une DICT', via: 'Recevoir' }, 'Recevoir'), 'Réception d\'une DICT');
  assert.equal(triggerText({ name: 'Relance', via: 'Envoyer' }, 'Recevoir'), 'Relance, à l\'étape Envoyer');
  assert.equal(triggerText({ name: 'Fuite signalée', via: null }, null), 'Fuite signalée');
});



test('E2 : une ligne par objet, chemins regroupés (« via A, B »)', () => {
  const I = (id: string, via: string | null, viaKind: string | null = 'application') => ({ id, name: id, typeLabel: '', via, viaKind, viaId: null, capability: null });
  const m = mergedItems([I('vm', 'ONDINE'), I('grappe', 'Ancienne facturation'), I('vm', 'Ancienne facturation'), I('grappe', 'ONDINE')]);
  assert.deepEqual(m.map((x) => [x.item.id, x.via]), [['vm', 'via ONDINE, Ancienne facturation'], ['grappe', 'via Ancienne facturation, ONDINE']]);
  assert.equal(mergedItems([I('p', 'A', 'capacite'), I('p', 'B', 'capacite')])[0].via, 'via les capacités A, B');
  assert.equal(mergedItems([I('x', null)])[0].via, null);
  assert.equal(mergedItems([I('x', 'A', 'capacite')])[0].via, 'via la capacité A');
});

test('tuile d\'impact : la phrase dit ce qu\'elle compte (Haussman, 30/11)', () => {
  assert.equal(impactTileText('VM-FACT-01', 3, 4, 'serveurs'), "VM-FACT-01 touche 3 étapes sur 4, par les applications qu'il héberge");
  assert.equal(impactTileText('Tronçon de canalisation', 2, 4, 'donnees'), 'Tronçon de canalisation touche 2 étapes sur 4, par les applications qui en dépendent');
  assert.equal(impactTileText('ONDINE', 2, 4, 'applications'), 'ONDINE touche 2 étapes sur 4');
  assert.equal(impactTileText('ONDINE', 1, 4, 'applications'), 'ONDINE touche 1 étape sur 4');
  assert.equal(impactTileText('2027-Facturation en SaaS', 2, 4, 'projets'), "2027-Facturation en SaaS touche 2 étapes sur 4, par les capacités qu'il concerne");
});

test('carte de phase : chaque application une fois, sans « via le service » (EV-13, R2)', () => {
  const apps = [I('dict', null, 'Gestion des dossiers', 'service'), I('atlas', null), I('dict', null, 'Envoi', 'service')];
  assert.deepEqual(phaseApps(apps).map((a) => [a.id, a.via]), [['dict', null], ['atlas', null]]);
});

test('carte de phase : chaque serveur une fois avec ses applications, éditeur puis inconnu en dernier (R2)', () => {
  const h = (id: string, via: string, viaKind: string) => ({ id, name: id, typeLabel: '', via, viaKind, viaId: via, capability: null });
  const hosts = phaseHosts([h('', 'MODHYD', 'inconnu'), h('ed', 'DICT Express', 'editeur'), h('vm-ech', 'Bus', 'application'),
    h('vm-ech', 'Plateforme', 'application'), h('vm-sig', 'ATLAS SIG', 'application'), h('', 'Autre', 'inconnu')]);
  assert.deepEqual(hosts.map((g) => [g.host.id, g.host.viaKind, g.apps.join('+')]),
    [['vm-ech', 'application', 'Bus+Plateforme'], ['vm-sig', 'application', 'ATLAS SIG'], ['ed', 'editeur', 'DICT Express'], ['', 'inconnu', 'MODHYD+Autre']]);
});

test('« Tourne sur » : deux hébergements, puis le nombre des autres ; trois restent montrés (P7)', () => {
  assert.deepEqual(firstHosts([1, 2, 3]), { shown: [1, 2, 3], more: 0 }, 'trois : pas de « et 1 autre »');
  assert.deepEqual(firstHosts([1, 2, 3, 4, 5]), { shown: [1, 2], more: 3 });
  assert.deepEqual(firstHosts([]), { shown: [], more: 0 });
});
