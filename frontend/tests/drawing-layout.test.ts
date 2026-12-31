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

test('Le contenu et les positions protégées ne sont jamais sélectionnés en bloc', () => {
  const ordinary = {...row, conflict:false};
  const mixed:LayoutPreview = {...comparison,rows:[
    {...ordinary, kind:'layout'}, {...ordinary,kind:'field'}, {...ordinary,kind:'object'},
    {...ordinary,kind:'relation'}, {...ordinary,kind:'layout',locked:true}, {...ordinary,kind:'field',locked:true},
  ]};
  assert.deepEqual([...safePositions(mixed.rows)],[0]);
  assert.deepEqual(applyLayout('xml',mixed,new Set([3,1,2]))?.indexes,[1,2,3]);
  assert.equal(applyLayout('xml',mixed,new Set([0,4])),null);
  assert.equal(applyLayout('xml',mixed,new Set([5])),null);
});

test('Un refus de dépendance laisse les indices choisis disponibles pour une correction', () => {
  const preview:LayoutPreview = {...comparison,rows:[{...row,kind:'object'},{...row,kind:'relation'}]};
  const selected = new Set([1]);
  assert.deepEqual(applyLayout('xml',preview,selected)?.indexes,[1]);
  assert.deepEqual([...selected],[1]);
  selected.add(0);
  assert.deepEqual(applyLayout('xml',preview,selected)?.indexes,[0,1]);
});
