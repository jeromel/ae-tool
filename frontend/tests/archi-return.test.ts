import { test } from 'node:test';
import assert from 'node:assert/strict';
import { describe, fieldName, indexes, nonConflicting, utf8, type Difference } from '../src/app/features/qualification/archi-differences.ts';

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

test('Une modification de structure exige toujours un choix individuel, même sans conflit', () => {
  const structures = (['object','relation','view'] as const).flatMap(kind =>
    (['create','update','archive'] as const).map(action => ({...row,kind,action,key:'Élément du modèle'})));
  const mixed: Difference[] = [row,...structures,{...row,kind:'field',action:'update'}, {...row,kind:'object',locked:true}];
  assert.deepEqual([...nonConflicting(mixed)], [0,10]);
  assert.deepEqual(indexes(mixed,new Set([1,5,9,11])),[1,5,9]);
});

test('Le libellé de structure vient du serveur, seules les clés de champ sont traduites', () => {
  const labels = new Map([['Flux','Autre']]);
  assert.deepEqual(describe({...row,key:'Flux',kind:'relation',action:'archive',incoming:null}, labels),
    {kind:'Relation',title:'Flux',action:'Archiver',empty:'(absent)'});
  assert.equal(describe({...row,incoming:null}, labels).action, 'Effacer la valeur');
  assert.equal(describe(row,labels).title,'Nom');
});
