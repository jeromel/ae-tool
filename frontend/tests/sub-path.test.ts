// Publication sous un sous-chemin (« /outil-AE/ » derrière nginx, 08/12) : la page est construite avec ce chemin pour
// base, et chaque appel au serveur doit s'y résoudre. Un « /api » absolu partirait à la racine du site, chez un autre.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';

function sources(dir: URL): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((e) =>
    e.isDirectory() ? sources(new URL(e.name + '/', dir)) : /\.(ts|css)$/.test(e.name) && !e.name.endsWith('.spec.ts') ? [new URL(e.name, dir).pathname] : []);
}

test('sous-chemin : aucun appel au serveur ni aucune ressource en chemin absolu', () => {
  const absolute = sources(new URL('../src/', import.meta.url)).filter((f) => {
    const text = readFileSync(f, 'utf8');
    return /['"`]\/api\b/.test(text) || (f.endsWith('.css') && /url\(\s*['"]?\//.test(text));
  });
  assert.deepEqual(absolute.map((f) => f.replace(/.*\/src\//, 'src/')), []);
});
