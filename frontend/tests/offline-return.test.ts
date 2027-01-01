import assert from 'node:assert/strict';
import { test } from 'node:test';
import { balance, choosable, OFFLINE_EXPORT_HELP, OFFLINE_EXPORT_LABEL, OFFLINE_RETURN_LABEL, type ReturnRow, shown, sorted } from '../src/app/features/trajectories/offline-return.ts';

const row = (key: string, state: ReturnRow['state']): ReturnRow => ({ key, owner: 'Étape', label: 'Date', state, start: null, current: null, returned: null });

test('retour hors ligne : les conflits se lisent en premier et seules les lignes possibles se choisissent', () => {
  const rows = [row('a', 'déjà fait'), row('b', 'applicable'), row('c', 'impossible'), row('d', 'conflit'), row('f', 'non valide')];
  assert.deepEqual(sorted(rows).map((r) => r.key), ['d', 'b', 'f', 'c', 'a']);
  assert.deepEqual(rows.filter(choosable).map((r) => r.key), ['b', 'd']);
  assert.equal(balance([...rows, row('e', 'conflit')]), '2 conflits · 1 applicable · 1 non valide · 1 impossible · 1 déjà fait');
  assert.equal(balance([]), 'Ce fichier ne contient aucune modification.');
});

test('retour hors ligne : une date se lit en français et un champ effacé se dit', () => {
  assert.equal(shown(row('etape:e:date', 'applicable'), '2027-03-01'), '01/03/2027');
  assert.equal(shown(row('etape:e:description', 'applicable'), null), 'Vide');
});

test('dossier de terrain : un export unique et un périmètre explicite', () => {
  assert.equal(OFFLINE_EXPORT_LABEL, 'Emporter le dossier de terrain');
  assert.equal(OFFLINE_RETURN_LABEL, 'Rapporter un dossier de terrain');
  assert.match(OFFLINE_EXPORT_HELP, /objets, propriétés, flux, vues et positions/);
  assert.match(OFFLINE_EXPORT_HELP, /voisins directs/);
  assert.match(OFFLINE_EXPORT_HELP, /Auteur et date d’intervention obligatoires/);
});
