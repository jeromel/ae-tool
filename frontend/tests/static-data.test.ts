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

// Les mêmes attendus que ViewsTests (C#, ViewExport.DataKey) : l'export écrit le fichier que l'interface cherchera.
test('file:// : la clé est la même que celle de l\'export C#', () => {
  assert.equal(dataKey('/objects/id-1?x=1&y=é'), 'objects~2Fid-1~3Fx~3D1~26y~3D~C3~A9');
  assert.equal(dataKey('/diagrams/a.b?visuel=metamodele'), 'diagrams~2Fa~2Eb~3Fvisuel~3Dmetamodele');
  assert.equal(dataKey("/x/(a)!*'~"), 'x~2F~28a~29~21~2A~27~');
});
