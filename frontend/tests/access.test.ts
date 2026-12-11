import { test } from 'node:test';
import assert from 'node:assert/strict';
import type { AccessPoint } from '../src/app/access-model.ts';
import { accessLine, deducedProtocol, isStale, remoteLine, shownValue } from '../src/app/access-model.ts';

const base: AccessPoint = {
  id: 'p', name: 'RH · agents', applicationId: 'rh', applicationName: 'RH', address: 'https://rh.intra.local', protocol: 'HTTPS',
  exposure: 'réseau interne', for: 'agents', verifiedOn: '2026-11-12', privateAccess: null, solution: null, distance: null,
};

test('accès : protocole déduit du préfixe collé ; rien pour un nom nu', () => {
  assert.equal(deducedProtocol(' HTTPS://dict.hydreane.com'), 'HTTPS');
  assert.equal(deducedProtocol('http://a.fr'), 'HTTP');
  assert.equal(deducedProtocol('dict.hydreane.com'), null);
});

test('accès : ligne grise en mots ; HTTP seul sur internet signalé (A5)', () => {
  assert.deepEqual(accessLine(base), { text: 'HTTPS · réseau interne seulement · agents', alert: null });
  assert.deepEqual(accessLine({ ...base, protocol: 'HTTP', exposure: 'internet', for: null }), { text: 'HTTP · internet', alert: 'HTTP sans HTTPS' });
});

test('accès à distance : état de travail au « tout » ; valeur réduite seule dans une vue ; rien sur internet', () => {
  // Décision 988234c : dans une vue, l'exposition peut manquer ; la valeur réduite suffit.
  assert.equal(remoteLine({ ...base, exposure: null, distance: 'non accessible à distance' })?.text, 'Non accessible à distance');
  assert.deepEqual(remoteLine({ ...base, privateAccess: 'à publier' }), { text: 'accès à distance : à publier', warn: true });
  assert.equal(remoteLine({ ...base, privateAccess: 'publié', solution: 'Passerelle' })?.text, 'accès à distance : publiée dans Passerelle, le 12/11/2026');
  assert.equal(remoteLine(base)?.text, 'accès à distance : non renseigné');
  assert.equal(remoteLine({ ...base, distance: 'non accessible à distance' })?.text, 'Non accessible à distance');
  assert.equal(remoteLine({ ...base, distance: "par l'accès privé" })?.text, "Depuis l'extérieur : par l'accès privé");
  assert.equal(remoteLine({ ...base, exposure: 'internet', privateAccess: 'publié' }), null);
});

test('vérification de plus d\'un an signalée', () => {
  assert.equal(isStale('2025-03-14', new Date('2026-12-11T12:00:00')), true);
  assert.equal(isStale('2026-11-12', new Date('2026-12-11T12:00:00')), false);
  assert.equal(isStale(null, new Date()), false);
});

test('valeur datée de la fiche : à la française ; un texte reste tel quel (revue de Camille, R2)', () => {
  assert.equal(shownValue('2027-05-31'), '31/05/2027');
  assert.equal(shownValue('Fonctionnelle'), 'Fonctionnelle');
  assert.equal(shownValue('2027-05-31 environ'), '2027-05-31 environ');
});

test('échéance en mots (EV-22) : hors support depuis, fin de support le, inconnue sans date', async () => {
  const { deadlineText } = await import('../src/app/deadline-text.ts');
  assert.equal(deadlineText('hors support', '2025-06-30'), 'Hors support depuis le 30/06/2025');
  assert.equal(deadlineText('dans 12 mois', '2027-06-30'), 'Fin de support le 30/06/2027');
  assert.equal(deadlineText('échéance inconnue', null), 'Échéance inconnue');
});
