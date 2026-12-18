import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { resolve, relative, dirname } from 'node:path';

test('Les références directes des projets internes restent orientées vers le domaine', () => {
  for (const [name, allowed] of Object.entries({Core: [], Application: ['Core'], Connectors: ['Core']})) {
    const file = new URL(`../../backend/src/AeTool.${name}/AeTool.${name}.csproj`, import.meta.url);
    const refs = [...readFileSync(file, 'utf8').matchAll(/<ProjectReference\s+Include="([^"]+)"/g)];
    assert.deepEqual(refs.map(m => m[1].replaceAll('\\', '/')), allowed.map(n => `../AeTool.${n}/AeTool.${n}.csproj`));
  }
});

test('Les imports relatifs du design system restent internes', () => {
  const root = resolve('src/app/design-system');
  for (const file of readdirSync(root, {recursive: true}).filter(f => f.endsWith('.ts'))) {
    const path = resolve(root, file);
    for (const [, ref] of readFileSync(path, 'utf8').matchAll(/(?:from\s*|import\s*\(?\s*)['"](\.[^'"]+)['"]/g)) {
      assert.ok(!relative(root, resolve(dirname(path), ref)).startsWith('..'), file + ' → ' + ref);
    }
  }
});
