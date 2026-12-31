import { test } from 'node:test';
import assert from 'node:assert/strict';
import { toDraft, toPayload, simulationInput } from '../src/app/pages/source/mapping-data.ts';

const mapping = {
  idField:'identifiant',nameField:'nom',typeField:'catégorie',defaultTypeKey:null,
  types:[{sourceValue:'A/B',typeKey:'type',descendants:true}],
  fields:[{sourceField:'état',propertyKey:'etat',label:null,transform:'leaf',translations:[{from:'actif',to:'En service'}]}],
};
test('La copie garde les correspondances sans reprendre les paramètres du profil ni partager les traductions', () => {
  const draft = toDraft({...mapping, id:'profil', secret:'mot', connection:{url:'url'}});
  assert.deepEqual(toPayload(draft), mapping);
  draft.fields[0].translations![0].to = 'Autre';
  assert.equal(mapping.fields[0].translations[0].to, 'En service');
  assert.deepEqual(toDraft(toPayload(draft)), draft);
});
test('Les anciens profils restent utilisables et la simulation est limitée à cinq lignes', () => {
  const draft = toDraft({types:[{sourceValue:'A',typeKey:'type'}],fields:[{sourceField:'a',propertyKey:'b'}]});
  assert.deepEqual(toPayload(draft).fields[0].translations, []);
  assert.equal(toPayload(draft).types[0].descendants,false);
  const rows = Array.from({length:7},(_,i) => ({nom:String(i)}));
  assert.deepEqual(simulationInput(draft, rows), {mapping:toPayload(draft),rows:rows.slice(0,5)});
});
