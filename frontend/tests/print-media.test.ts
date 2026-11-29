// R10 (29/11) : à l'impression (Ctrl+P, format pris dans @page), Chrome évalue les largeurs sur la page par défaut, Letter
// portrait, environ 700 px utiles. Un bloc « écran étroit » qui n'est pas réservé à l'écran met alors la diapositive en
// une colonne, et le DICT sortait sur 4 pages. Garde : les blocs étroits des feuilles communes portent « screen ».
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

test('R10 : les blocs « écran étroit » des feuilles communes sont réservés à l\'écran', () => {
  for (const file of ['src/slides.css', 'src/styles.css']) {
    const css = readFileSync(new URL('../' + file, import.meta.url), 'utf8');
    const loose = [...css.matchAll(/@media\s*\(max-width:\s*(\d+)px\)/g)].map((m) => +m[1]).filter((w) => w < 1009);
    assert.deepEqual(loose, [], `${file} : bloc étroit sans « screen » (${loose.join(', ')} px)`);
  }
});
