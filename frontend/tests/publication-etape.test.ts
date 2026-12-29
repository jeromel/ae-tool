import assert from 'node:assert/strict';
import { test } from 'node:test';
import { asText, balance, body, type Field, type Line, type Plan, remaining, toCarry } from '../src/app/features/trajectories/publication.ts';

const field = (key: string, planned: string | null, current: string | null = null): Field => ({ key, label: key, planned: planned !== null, plannedValue: planned, current, options: null });
const rows = [{ changeId: 'a', canDiffer: true, fields: [field('@name', 'Prévu'), field('ip', null, '10.0.0.1')] }, { changeId: 'b', canDiffer: false, fields: [] }];

test('constat : seules les valeurs corrigées partent, une ligne sans réponse ne part pas', () => {
  const lines: Record<string, Line> = { a: { verdict: 'différent', values: { '@name': 'Réel', ip: '10.0.0.1 ' }, reason: 'Renommé' } };
  assert.equal(remaining(rows, lines), 1);
  const sent = body('2027-05-01', rows, lines, [], 'flux', 'proto', {}, null);
  assert.deepEqual(sent.lines, [{ changeId: 'a', verdict: 'différent', reason: 'Renommé', values: [{ key: '@name', value: 'Réel' }] }]);
  lines['a'].verdict = 'conforme';
  assert.equal(body('', rows, lines, [], 'flux', 'proto', {}, null).lines[0].values, null, 'une correction abandonnée ne part pas');
  const flow = { source: { id: 'x', name: 'X' }, target: null, name: '', protocol: 'HTTPS', note: 'vu' };
  assert.deepEqual(body('', [], {}, [flow], 'flux', 'proto', {}, 'j').flows, [{ typeKey: 'flux', sourceId: 'x', targetId: null, note: 'vu', values: [{ key: 'proto', value: 'HTTPS' }] }]);
});

test('constat : le bilan et la liste à reporter se lisent sans l’écran', () => {
  const plan: Plan = { effects: [], requests: [], problems: [], identities: [], warnings: [], notes: [], cancelled: false, token: '' };
  assert.equal(balance(plan), '0 écriture dans l’existant · 0 correction à faire dans l’outil d’origine');
  assert.match(balance({ ...plan, cancelled: true }), /annulée/);
  assert.match(balance({ ...plan, cancelled: true, problems: [{ changeId: null, message: 'x' }] }), /^1 point à corriger/);
  const requests = [
    { elementId: '1', label: 'Centre', master: 'Archi', field: 'Éditeur', wanted: 'Novadesk', done: false },
    { elementId: '2', label: 'SRV', master: 'Archi', field: null, wanted: null, done: true },
  ];
  assert.equal(asText(requests), 'Archi\n- Centre · Éditeur : Novadesk\n- SRV : à retirer');
  assert.equal(toCarry(requests).length, 1);
});
