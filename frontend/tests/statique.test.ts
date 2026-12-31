import { test } from 'node:test';
import assert from 'node:assert/strict';
import { copyFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

test('export statique : le regroupement accepte les espaces et les accents du chemin', async (t) => {
  // Sous frontend pour que le script copié retrouve esbuild sans seconde installation.
  const root = mkdtempSync(fileURLToPath(new URL('../.test été-', import.meta.url)));
  t.after(() => rmSync(root, { recursive: true, force: true }));
  const script = join(root, 'statique.mjs');
  copyFileSync(new URL('../statique.mjs', import.meta.url), script);
  const browser = join(root, 'dist', 'frontend', 'browser');
  mkdirSync(join(browser, 'media'), { recursive: true });
  writeFileSync(join(browser, 'main-test.js'), 'console.log("regroupement");');
  writeFileSync(join(browser, 'styles-test.css'), 'body {}');
  writeFileSync(join(browser, 'media', 'test.txt'), 'media');
  writeFileSync(join(browser, 'favicon.ico'), 'icone');

  await import(pathToFileURL(script).href);
  const output = (file: string) => readFileSync(join(browser, 'statique', file), 'utf8');
  assert.match(output('app.js'), /regroupement/);
  assert.equal(output('styles.css'), 'body {}');
  assert.equal(output('media/test.txt'), 'media');
  assert.equal(output('favicon.ico'), 'icone');
});
