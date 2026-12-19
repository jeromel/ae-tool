import { test } from 'node:test';
import assert from 'node:assert/strict';
import { preview, type BpmnItem } from '../src/app/features/qualification/bpmn-reading.ts';

const node = (key: string, label: string, bpmnKind: string): BpmnItem => ({ key, label, bpmnKind, page:'Facturation' });
const edge = (key: string, sourceKey: string, targetKey: string, kind = 'Sequence', condition = '') =>
  ({ ...node(key, '', kind), sourceKey, targetKey, condition });

test('Les branches gardent leurs conditions, y compris les boucles et les cibles inconnues', () => {
  const [page] = preview([
    edge('a','g','t','Sequence','Oui'), edge('b','t','g'), edge('c','g','absent','Sequence','Non'),
    {...node('g','Complet ?', 'Gateway'), gateway:'exclusive'}, node('t','Contrôler','Task'),
  ]);
  assert.equal(page.sequences.length, 2);
  assert.match(page.sequences[0].from, /exclusive/);
  assert.deepEqual(page.sequences[0].branches.map(b => [b.condition,b.to]), [['Oui','Contrôler'],['Non','Cible inconnue']]);
  assert.equal(page.sequences[1].branches[0].condition, '');
  assert.equal(page.counts.Sequence, 3);
});

test('Les messages et accès aux données ne deviennent pas des séquences', () => {
  const [page] = preview([node('d','Facture','Data'), node('t','Vérifier','Task'), node('p','Client','Pool'),
    edge('a','d','t','Read'), edge('b','t','d','Write'), {...edge('m','p','t','Message'),label:'Pièce jointe'}]);
  assert.equal(page.sequences.length, 0);
  assert.deepEqual(page.accesses.map(a => [a.task,a.action,a.data]), [['Vérifier','lit','Facture'],['Vérifier','écrit','Facture']]);
  assert.equal(page.messages[0].from, 'Client');
  assert.equal(page.messages[0].label, 'Pièce jointe');
  assert.deepEqual(preview([node('x','Hors BPMN','None')]), []);
});
