import { test } from 'node:test';
import assert from 'node:assert/strict';
import { authorityRequest, effectText, sources, type Field } from '../src/app/features/origins/model.ts';

const observation = {source:'a',sourceLabel:'A',externalId:'1',column:'Équipe',value:'Service',category:null,version:'v2',at:'2026-01-01',active:true};
const field: Field = {key:'owner',label:'Responsable',current:'Équipe',authority:null,conflict:true,token:'révision',
  values:[{...observation,source:'ancienne',active:false},observation,{...observation,source:'b',value:null}]};

test('Seules les sources actives peuvent être adoptées. La requête porte le jeton du champ.', () => {
  assert.deepEqual(sources(field).map(v => v.source), ['a','b']);
  assert.equal(authorityRequest(field,'ancienne'), null);
  assert.equal(authorityRequest(field,'inconnue'), null);
  for (const authority of [null,'@local','a','b'])
    assert.deepEqual(authorityRequest(field,authority), {key:field.key,token:'révision',authority});
});
test('Les effets distinguent désaccord, gel local, adoption et effacement', () => {
  assert.match(effectText(field,null),/conserv/i);
  assert.match(effectText(field,'@local'),/synchronisation/i);
  assert.match(effectText(field,'a'),/Service/);
  assert.match(effectText(field,'b'),/effac/i);
  assert.match(effectText({...field, conflict:false,values:[field.values[2]]},null),/effac/i);
});

test('Le retour au mode automatique agit aux synchronisations et le nom ne peut être effacé', () => {
  assert.match(effectText({...field,conflict:false,values:[observation]},null),/prochaine synchronisation/);
  assert.match(effectText({...field,key:'@name'},'b'),/nom.*conserv/i);
});
