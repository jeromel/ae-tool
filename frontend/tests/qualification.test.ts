import { test } from 'node:test';
import assert from 'node:assert/strict';
import { suggest, valid, type Rule } from '../src/app/features/qualification/rules.ts';

const row = { key: 'id', label: 'Édition', shape: 'rectangle', concept: null, properties: { nature: 'BDD', env: 'PRD' } };
const rule: Rule = { all: true, typeKey: 'base', conditions: [
  { field:'Nom', op:'commence par', value:'edi' }, { field:'Toute propriété', op:'=', value:'bdd' },
  { field:'Propriété · env', op:'=', value:'prd' }, { field:'Forme', op:'=', value:'rectangle' }] };
test('Qualification combinée, sans mutation ni correspondance partielle', () => {
  assert.equal(suggest(row,[rule])[0].typeKey, 'base');
  assert.deepEqual(suggest({...row, properties:{}}, [rule]), []);
  assert.equal(suggest({...row, properties:{}}, [{...rule, all:false}]).length, 1);
  assert.deepEqual(suggest(row,[]), []);
});
test('Conflits visibles, règles vides rejetées, même cible regroupée', () => {
  assert.equal(suggest(row,[rule,rule,{...rule,typeKey:'autre'}]).length,2);
  assert.equal(valid({...rule, conditions:[]}),false);
  assert.equal(valid({...rule, conditions:[{field:'Nom',op:'contient',value:' '}]}),false);
});
