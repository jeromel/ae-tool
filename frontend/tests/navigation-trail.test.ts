import { test } from 'node:test';
import assert from 'node:assert/strict';
import { visit, advance } from '../src/app/navigation-trail.ts';

test('La liste filtrée revient sans boucle après une fiche puis une analyse', () => {
  const list = visit('/referentiel', '/referentiel?type=projet&q=ITSM');
  const fiche = visit('/objets/P', '/objets/P');
  const impact = visit('/impact', '/impact?objet=P&distance=2', 'P');
  let trail = advance([], visit('/referentiel', '/referentiel'));
  for (const step of [list, fiche, impact]) trail = advance(trail, step);
  assert.deepEqual(trail, [list, fiche, impact]);
  assert.deepEqual(advance(trail, fiche), [list, fiche]);
  assert.deepEqual(advance(trail, visit('/connexion', '/connexion')), []);
});

test('Le retour conserve la sélection et nomme chaque page historique', () => {
  for (const [path, query, label] of [
    ['/journal', '', 'Journal'],
    ['/donnees-personnelles', '?question=sans-owner', 'Données personnelles et sensibles'],
    ['/infrastructure/acces-a-distance', '?groupe=frontiere', 'Accès à distance'],
    ['/portefeuille', '?tri=nom&criteres=1', 'Portefeuille'],
  ]) {
    const origin = visit(path, path + query);
    assert.equal(origin.label, label);
    assert.equal(origin.url, path + query);
  }
});
