import { test } from 'node:test';
import assert from 'node:assert/strict';
import { resolveChoices, type IdentityReview } from '../src/app/features/qualification/archi-identity.ts';

const candidate = {id:'fiche',name:'Même nom',source:'saisie',refs:['ABC']};
const review: IdentityReview = {token:'jeton',items:['a','b'].map(id => ({
  id, name:'Même nom', typeLabel:'Application', candidates:[candidate],
}))};

test('Un homonyme reste en attente jusqu’à un choix explicite par ligne', () => {
  assert.equal(resolveChoices(review,new Map()),null);
  assert.equal(resolveChoices(review,new Map([['a','fiche']])),null);
  assert.deepEqual(resolveChoices(review,new Map([['a','fiche'],['b',null]])),{a:'fiche',b:null});
  assert.deepEqual(resolveChoices(review,new Map([['a',null],['b',null]])),{a:null,b:null});
});
test('Refus des doublons, candidats inconnus, choix périmés et jeton absent', () => {
  assert.equal(resolveChoices(review,new Map([['a','fiche'],['b','fiche']])),null);
  assert.equal(resolveChoices(review,new Map([['a','absent'],['b',null]])),null);
  assert.equal(resolveChoices(review,new Map([['a','fiche'],['ancienne',null]])),null);
  assert.equal(resolveChoices({...review, token:''},new Map([['a','fiche'],['b',null]])),null);
});
