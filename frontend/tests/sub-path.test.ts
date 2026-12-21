// Publication sous un sous-chemin (« /outil-AE/ » derrière nginx, 08/12) : la page est construite avec ce chemin pour
// base, et chaque appel au serveur doit s'y résoudre. Un « /api » absolu partirait à la racine du site, chez un autre.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { appUrl } from '../src/app/app-url.ts';

const src = fileURLToPath(new URL('../src/', import.meta.url));

function sources(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((e) =>
    e.isDirectory() ? sources(join(dir, e.name)) : /\.(ts|css)$/.test(e.name) && !e.name.endsWith('.spec.ts') ? [join(dir, e.name)] : []);
}

test('sous-chemin : aucun appel au serveur ni aucune ressource en chemin absolu', () => {
  const absolute = sources(src).filter((f) => {
    const text = readFileSync(f, 'utf8');
    return /['"`]\/api\b/.test(text) || /\[href\]="'\/|\shref="\/(?!\/)/.test(text) || /location\.(assign|replace)\((?!appUrl)/.test(text) || (f.endsWith('.css') && /url\(\s*['"]?\//.test(text));
  });
  assert.deepEqual(absolute.map((f) => join('src', relative(src, f))), []);
});

test('sous-chemin : une navigation hors du routeur reste dans le sous-dossier', () => {
  const base = 'https://vps.example/outil-AE/';
  assert.equal(appUrl('/applications', base), 'https://vps.example/outil-AE/applications');
  assert.equal(appUrl('applications?x=1', base), 'https://vps.example/outil-AE/applications?x=1');
  assert.equal(appUrl('/applications', 'http://127.0.0.1:5080/'), 'http://127.0.0.1:5080/applications');
});
