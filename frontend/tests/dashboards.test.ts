// Tests de list-filters.ts et dashboard-model.ts (U21), hors navigateur.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { QUESTION_ALIASES, filterLabels, matchesParams } from '../src/app/list-filters.ts';
import { barLength, segments, share, tone } from '../src/app/dashboard-model.ts';

const row = { deadline: 'dans 12 mois', deadlineDate: '2027-02-10', time: 'Éliminer', exposure: 'internet', directory: ['LDAPS', 'autre'], referentLeaving: null };

test('filtres de l\'adresse : même règle que le serveur (DashboardTests.Matches)', () => {
  assert.equal(matchesParams({}, row), true);
  assert.equal(matchesParams({ echeance: 'dans 12 mois' }, row), true);
  assert.equal(matchesParams({ echeance: 'hors support' }, row), false);
  assert.equal(matchesParams({ du: '2027-01-01', au: '2027-03-31' }, row), true);
  assert.equal(matchesParams({ du: '2027-04-01' }, row), false);
  assert.equal(matchesParams({ du: '2027-01-01' }, { deadline: 'échéance inconnue', deadlineDate: null }), false, 'sans date : hors de toute période');
  assert.equal(matchesParams({ annuaire: 'LDAPS' }, row), true);
  assert.equal(matchesParams({ annuaire: 'Kerberos' }, row), false);
  assert.equal(matchesParams({ referent: 'non renseigné' }, row), true);
  assert.equal(matchesParams({ referent: 'déjà parti' }, { referentLeaving: '2026-01-31' }, '2026-12-11'), true);
  assert.equal(matchesParams({ referent: 'déjà parti' }, { referentLeaving: '2027-01-31' }, '2026-12-11'), false);
  assert.equal(matchesParams({ echeance: 'hors support' }, { endOfSupport: 'hors support' }), true, 'serveurs : la fin de support propre');
});

test('anciennes questions d\'EV-22 : la question unique et sa pastille', () => {
  assert.deepEqual(QUESTION_ALIASES['hors-support'], { question: 'fin-support', echeance: 'hors support' });
});

test('pastilles des filtres en mots, dates à la française', () => {
  assert.deepEqual(filterLabels({ du: '2027-01-01', au: '2027-03-31' }).map((f) => f.label), ['Échéance du 01/01/2027 au 31/03/2027']);
  assert.deepEqual(filterLabels({ exposition: 'internet' })[0].keys, ['exposition']);
});

test('barre empilée : les segments couvrent la largeur ; un segment étroit va à la légende ; un zéro n\'a pas de segment', () => {
  const bars = [{ label: 'hors support', count: 3, link: '', anomaly: true }, { label: 'dans 12 mois', count: 0, link: '' }, { label: 'échéance inconnue', count: 57, link: '', unknown: true }];
  const s = segments(bars, 560);
  assert.equal(s.length, 2);
  assert.equal(Math.round(s[s.length - 1].x + s[s.length - 1].w), 560);
  assert.equal(s[0].inside, false, '3 sur 60 : trop étroit pour son mot');
  assert.equal(tone(bars[0]), 'anomaly');
  assert.equal(tone(bars[2]), 'unknown', 'l\'inconnu en gris');
  assert.equal(share(3, 60), '5 %');
});

test('une valeur non nulle se voit toujours', () => {
  assert.equal(barLength(1, 400, 96), 2);
  assert.equal(barLength(0, 400, 96), 0);
});

test('étiquettes des périodes : l\'année seulement quand elle change', async () => {
  const { tickLines } = await import('../src/app/dashboard-model.ts');
  assert.deepEqual(tickLines('T4 2026', 'hors support'), ['T4', '2026']);
  assert.deepEqual(tickLines('T1 2027', 'T4 2026'), ['T1', '2027']);
  assert.deepEqual(tickLines('T2 2027', 'T1 2027'), ['T2']);
  assert.deepEqual(tickLines('échéance inconnue', 'plus tard'), ['inconnue']);
  assert.deepEqual(tickLines('hors support', null), ['hors', 'support']);
});

test('I3 en une teinte : la plus exposée la plus foncée ; un graphique d\'états garde ses couleurs (Camille R2)', async () => {
  const { graded, shade } = await import('../src/app/dashboard-model.ts');
  assert.equal(shade(0, 4), '#2f3566');
  assert.equal(shade(3, 4), '#c3c7e6');
  assert.equal(graded([{ label: 'internet', count: 3, link: '' }, { label: 'non renseigné', count: 5, link: '', unknown: true }]), true);
  assert.equal(graded([{ label: 'hors support', count: 3, link: '', anomaly: true }]), false);
});
