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

test('Les parcours catalogue, projet, métier, impact et terrain restent indépendants des adaptateurs', () => {
  const sources = ['Analysis', 'DataLineage', 'HostedApplications', 'LineageView', 'ProjectPage',
    'Spaces', 'StepGrid', 'Trajectories', 'TrajectoryChangePolicy', 'PlanningRules', 'Decisions', 'IDecisionBook'].map(name => 'Core/' + name + '.cs');
  for (const dir of ['Core/Catalogue', 'Application/Catalogue', 'Application/Projects', 'Application/Trajectories', 'Application/Groups', 'Application/Origins', 'Application/Sources']) {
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

test('Le registre consulte et modifie les décisions sans manipuler le modèle de stockage', () => {
  for (const source of ['Application/Decisions/ChangeDecision', 'Application/Decisions/GetDecision', 'Application/Decisions/ListDecisions', 'Application/Decisions/ActDecision', 'Application/Decisions/IDecisionTransaction', 'Core/DecisionEnactment']) {
    const code = readFileSync(resolve('../backend/src/AeTool.' + source + '.cs'), 'utf8');
    assert.doesNotMatch(code, /\b(Repository|ArchDecision|JsonFileStore|Workspace)\b|AeTool\.(Api|Connectors)\b|Microsoft\.AspNetCore|System\.Text\.Json/, source);
  }
});

test('Acter une décision reste une commande applicative sous transaction', () => {
  const workspace = readFileSync(resolve('../backend/src/AeTool.Api/Workspace.cs'), 'utf8');
  assert.doesNotMatch(workspace, /DecisionRegister\.(Find|Act)\s*\(/);
});

test('Les règles des commandes restent hors des routes HTTP et des adaptateurs JSON', () => {
  for (const [endpoint, forbidden] of Object.entries({
    Decision: /DecisionRegister\.(Correct|Create|Maintain|Flag|Close|Cancel|Replace|Act|Find)\b|\bArchDecision\b/,
    Group: /DynamicGroups\.(Validate|Evaluate)|repo\.DynamicGroups/,
    Portfolio: /ChangeSet\.Between|ScoringEngine\.Complete|input\.Evidences/,
    Project: /repo\.Impacts\.Add|ImpactNature\.All\.Contains/,
    Trajectory: /BuildChange\(|repo\.Log\(|\.Changes\.(Add|RemoveAll)\(/,
    CmdbExport: /repo\.Log\(|CsvCell\.File\(|batch\.Token\s*(!=|==)/,
  })) {
    const file = resolve('../backend/src/AeTool.Api/Endpoints/' + endpoint + 'Endpoints.cs');
    assert.doesNotMatch(readFileSync(file, 'utf8'), forbidden, endpoint);
  }
  for (const path of ['Core/Trajectories', 'Core/TrajectoryChangePolicy', 'Core/PlanningRules',
    'Application/Projects/FieldReturns', 'Application/Projects/PlanningCommands', 'Application/Trajectories/ScenarioEdits']) {
    assert.doesNotMatch(readFileSync(resolve('../backend/src/AeTool.' + path + '.cs'), 'utf8'), /JsonSerializer\b/, path);
  }
});

test('Le rapprochement des identités Archi reste indépendant des formats et du stockage', () => {
  const rules = readFileSync(resolve('../backend/src/AeTool.Core/ArchiMatching.cs'), 'utf8');
  assert.doesNotMatch(rules, /System\.(Xml|Text\.Json)|\b(XElement|XDocument|JsonSerializer|File|Directory|ImportReport)\b/);
  const adapter = readFileSync(resolve('../backend/src/AeTool.Connectors/ArchiIdentity.cs'), 'utf8');
  assert.match(adapter, /ArchiMatching\.Evaluate\(/);
  assert.doesNotMatch(adapter, /CreationPlan\.Aliases|\.Candidates\.Any\(/);
});
