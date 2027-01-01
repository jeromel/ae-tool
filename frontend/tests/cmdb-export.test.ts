import { test } from 'node:test';
import assert from 'node:assert/strict';
import { initialColumns, request, type Draft } from '../src/app/features/cmdb-export/model.ts';

const draft: Draft = {mode:'selection',objectIds:['a','a','b'],projectId:'p',step:{scenarioId:'s',stepId:'j',label:'J'},columns:['nom']};

test('Un export de sélection ne reprend ni projet ni étape', () => {
  assert.deepEqual(request(draft), {mode:'selection',objectIds:['a','b'],projectId:null,columns:['nom']});
  assert.equal(request({...draft,objectIds:[]}),null);
  assert.equal(request({...draft,columns:[]}),null);
});
test('Existant sans étape, cible et écarts avec étape et projet obligatoires', () => {
  assert.deepEqual(request({...draft,mode:'current'}), {mode:'current',projectId:'p',objectIds:[],columns:['nom']});
  for (const mode of ['target','delta'] as const) {
    assert.equal(request({...draft,mode,step:null}), null);
    assert.equal(request({...draft,mode,projectId:null}), null);
    const q = request({...draft,mode})!;
    assert.equal(q.stepId,'j');
    assert.equal(q.scenarioId,'s');
    assert.deepEqual(q.columns,mode === 'delta' ? ['@change','nom'] : ['nom']);
  }
  assert.deepEqual(request({...draft,mode:'delta',columns:['@change']})?.columns,['@change']);
});

test('Le profil ne présélectionne que l’identifiant externe, sans repli sur les autres champs', () => {
  const fields = [{key:'@name',label:'Nom'}, {key:'ip',label:'Adresse IP'}];
  assert.deepEqual(initialColumns(fields), []);
  assert.deepEqual(initialColumns([...fields, {key:'@id',label:'Code'}]), ['@id']);
});
