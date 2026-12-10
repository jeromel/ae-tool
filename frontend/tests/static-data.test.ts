// 029 §1 (reprise de 76e496f) : en file://, chaque lecture de l'API est un fichier data/<jalon>/<clé>.js. La clé doit
// être sûre sur tout système de fichiers (ni « / », ni « % », ni « . » qui ferait « .. »), et deux routes distinctes
// ne doivent jamais donner le même fichier.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { dataKey } from '../src/app/static-data.ts';

test('file:// : la clé d\'une route est un nom de fichier sûr, propre à la route', () => {
  const routes = ['/objects?limit=5000', '/objects/a.b', '/objects/a%2Eb', '/../etc', '/chaines/x y', "/x/(a)!*'"];
  const keys = routes.map(dataKey);
  for (const k of keys) assert.match(k, /^[A-Za-z0-9_~-]+$/, k);
  assert.equal(new Set(keys).size, routes.length);
  assert.equal(dataKey('/objects'), 'objects');
});
