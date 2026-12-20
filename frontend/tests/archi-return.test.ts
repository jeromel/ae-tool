import { test } from 'node:test';
import assert from 'node:assert/strict';
import { fieldName, indexes, nonConflicting, utf8, type Difference } from '../src/app/features/qualification/archi-differences.ts';

const row: Difference = {id:'a',name:'A',key:'@name',before:'Avant',current:'Avant',incoming:'Après',conflict:false,locked:false};
const rows = [row,{...row,locked:true},{...row,conflict:true},{...row,incoming:null}];

test('La sélection conserve les indices de comparaison et exige un choix individuel pour les conflits et suppressions', () => {
  assert.deepEqual(indexes(rows,new Set()),[]);
  assert.deepEqual([...nonConflicting(rows)], [0]);
  assert.deepEqual(indexes(rows,new Set([3,2,1,-1,0,9])),[0,2,3]);
  assert.deepEqual(indexes(rows,new Set([1])),[]);
});
test('Le nom et les propriétés échappées restent distincts', () => {
  const labels = new Map([['@name','Propriété spéciale']]);
  assert.equal(fieldName('@name',labels),'Nom');
  assert.equal(fieldName('@@name',labels),'Propriété spéciale');
  assert.equal(fieldName('@@champ',labels),'@champ');
});
test('Le XML est décodé strictement en UTF-8 sans remplacer une séquence incorrecte', () => {
  assert.equal(utf8(new TextEncoder().encode('<nom>été</nom>')), '<nom>été</nom>');
  assert.throws(() => utf8(new Uint8Array([0xff])));
  assert.throws(() => utf8(new Uint8Array()));
});
