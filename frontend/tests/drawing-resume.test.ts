import {test} from 'node:test';
import assert from 'node:assert/strict';
import {reconcile} from '../src/app/features/qualification/drawing-resume.ts';

const row = {key:'n',label:'Facturer',kind:'objet',proposal:'dessin',targetId:null,candidates:[]};
const flow = {...row, key:'f',kind:'relation',sourceKey:'n',targetKey:'b'};
const create = {action:'créer' as const,typeKey:'app',targetId:null};
const link = {action:'lier' as const,typeKey:'app',targetId:'x'};
const types = new Set(['app']);

test('La reprise suspend le lien archivé et les relations dépendantes',()=>{
  const result = reconcile([row,flow],[row,flow],{n:link,f:create},types,types);
  assert.equal(result.review.size,2);
  assert.equal(Object.keys(result.choices).length,0);
});
test('Une création reste proposée sauf si le type disparaît ou une cible est désormais possible',()=>{
  assert.equal(reconcile([row],[row],{n:create},types,types).choices['n'],create);
  assert.equal(reconcile([row],[row],{n:create},new Set(),types).review.size,1);
  assert.equal(reconcile([{...row,proposal:'lier'}],[row],{n:create},types,types).review.size,1);
});
test('Une affectation BPMN déduite après les choix est conservée',()=>{
  assert.equal(reconcile([row],[row,flow],{n:create,f:create},types,types).choices['f'],create);
});
