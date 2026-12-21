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

test('La qualification reste indépendante des adaptateurs et du stockage concret', () => {
  for (const project of ['Core', 'Application']) {
    const dir = resolve('../backend/src/AeTool.' + project + '/Qualification');
    for (const name of readdirSync(dir, {recursive:true}).filter(n => n.endsWith('.cs'))) {
      const code = readFileSync(resolve(dir, name), 'utf8');
      assert.doesNotMatch(code, /AeTool\.(Api|Connectors)\b|Microsoft\.AspNetCore|\b(File|Directory|HttpClient|XDocument)\b/, name);
      if (project === 'Core') assert.doesNotMatch(code, /AeTool\.Application|System\.Text\.Json/, name);
    }
  }
});

test('Les parcours projet, métier, impact et terrain restent indépendants des adaptateurs', () => {
  const sources = ['Analysis', 'DataLineage', 'HostedApplications', 'LineageView', 'ProjectPage',
    'Spaces', 'StepGrid', 'Trajectories'].map(name => 'Core/' + name + '.cs');
  for (const dir of ['Application/Projects', 'Application/Trajectories']) {
    for (const file of readdirSync(resolve('../backend/src/AeTool.' + dir), {recursive: true})) {
      if (file.endsWith('.cs')) sources.push(dir + '/' + file);
    }
  }
  for (const source of sources) {
    const code = readFileSync(resolve('../backend/src/AeTool.' + source), 'utf8');
    assert.doesNotMatch(code, /AeTool\.(Api|Connectors)\b|Microsoft\.AspNetCore|\b(File|Directory|HttpClient)\s*\./, source);
    if (source.startsWith('Core/')) assert.doesNotMatch(code, /AeTool\.Application\b/, source);
  }
});

test('Le registre consulte et acte les décisions sans manipuler le modèle de stockage', () => {
  for (const source of ['Application/Decisions/GetDecision', 'Application/Decisions/ListDecisions', 'Application/Decisions/ActDecision', 'Core/DecisionEnactment']) {
    const code = readFileSync(resolve('../backend/src/AeTool.' + source + '.cs'), 'utf8');
    assert.doesNotMatch(code, /\b(Repository|ArchDecision|JsonFileStore|Workspace)\b|AeTool\.(Api|Connectors)\b|Microsoft\.AspNetCore|System\.Text\.Json/, source);
  }
});
