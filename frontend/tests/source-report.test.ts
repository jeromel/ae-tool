import { test } from 'node:test';
import assert from 'node:assert/strict';
import { applyRequest, decisionsOutdated, reportAlert, reportChanged } from '../src/app/pages/source/report-data.ts';

const decision = { externalId: '1', name: 'SRV', action: 'lier' as const, objectId: 'id-srv', objectName: 'SRV', status: 'ambigu' };

test('L’application porte l’identifiant du rapport affiché et les seules décisions utiles au serveur', () => {
  assert.deepEqual(applyRequest('rapport-1', [decision], true, false), {
    reportToken: 'rapport-1', decisions: [{ externalId: '1', action: 'lier', objectId: 'id-srv' }], acceptProposals: true, syncLinked: false,
  });
});

test('Un conflit demande de relire le rapport, une autre erreur non', () => {
  assert.equal(reportChanged(Object.assign(new Error('changé'), { status: 409 })), true);
  for (const e of [Object.assign(new Error('refus'), { status: 400 }), new Error('réseau'), null]) assert.equal(reportChanged(e), false);
});

test('Les décisions prises sur un autre rapport ne passent pas au nouveau', () => {
  assert.equal(decisionsOutdated('a', 'b', [decision], false), true);
  assert.equal(decisionsOutdated('a', 'b', [], true), true);
  assert.equal(decisionsOutdated('a', 'b', [], false), false);
  assert.equal(decisionsOutdated('a', 'a', [decision], true), false);
});

test('Après un refus, « Relire le rapport » reste proposé même si le message est effacé, par exemple en choisissant un fichier', () => {
  assert.deepEqual(reportAlert('Le rapprochement a changé.', true), { text: 'Le rapprochement a changé.', reread: true });
  const kept = reportAlert('', true);
  assert.equal(kept?.reread, true);
  assert.ok(kept?.text);
  assert.deepEqual(reportAlert('Source injoignable.', false), { text: 'Source injoignable.', reread: false });
  assert.equal(reportAlert('', false), null);
});
