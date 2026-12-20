import { test } from 'node:test';
import assert from 'node:assert/strict';
import { applyLayout, layoutPath, safePositions, type LayoutPreview } from '../src/app/features/qualification/drawing-layout.ts';

const row = {id:'x',name:'Contrôle',before:'0,0',current:'10,1',incoming:'12,1',conflict:true};
const comparison:LayoutPreview = {token:'version',warnings:[],rows:[row,{...row,id:'y',conflict:false}]};
test('Seules les positions sans conflit sont cochées en bloc, sans renuméroter les lignes', () => {
  const safe = safePositions(comparison.rows);
  assert.deepEqual([...safe],[1]);
  assert.deepEqual(applyLayout('<xml/>',comparison,safe),{content:'<xml/>',token:'version',indexes:[1]});
  assert.deepEqual(applyLayout('<xml/>',comparison,new Set([1,0]))?.indexes,[0,1]);
});
test('La mise en page exige une comparaison et des indices valides pour cette vue', () => {
  assert.equal(layoutPath('abc/1 ?'),'/import/qualification/drawing/abc%2F1%20%3F');
  assert.equal(applyLayout('xml',comparison,new Set()),null);
  assert.equal(applyLayout('xml',comparison,new Set([1,3])),null);
  assert.equal(applyLayout('xml',{...comparison,token:''},new Set([1])),null);
  assert.equal(applyLayout('',comparison,new Set([0])),null);
});
