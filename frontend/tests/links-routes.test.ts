// Revue de navigation du 28/11 (porte F3) : chaque lien écrit dans un gabarit mène à une route déclarée. Un lien vers une
// route renommée ou supprimée retombait en silence sur l'accueil ; ce test le fait échouer au build.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';

const app = join(import.meta.dirname, '../src/app');
const routesSource = readFileSync(join(app, 'app.routes.ts'), 'utf8');
/** Routes déclarées, en formes : « objets/:id », « parcours/:id »… (les enfants de l'administration sont à la racine). */
const routes = new Set([...routesSource.matchAll(/path: '([^']*)'/g)].map((m) => m[1]).filter((p) => p !== '**'));

function sources(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((e) =>
    e.isDirectory() ? sources(join(dir, e.name)) : e.name.endsWith('.ts') ? [join(dir, e.name)] : []);
}

/** Liens écrits : routerLink="/a/b", [routerLink]="['/a', x]" et router.navigate(['/a', x]). */
function links(file: string): { file: string; shape: string }[] {
  const src = readFileSync(file, 'utf8'), out: { file: string; shape: string }[] = [];
  for (const m of src.matchAll(/\brouterLink="(\/[^"]*)"/g)) out.push({ file, shape: m[1].slice(1).split('?')[0] });
  for (const m of src.matchAll(/(?:\[routerLink\]="|navigate\()\[\s*'(\/[^']*)'((?:\s*,\s*[^\]]+?)?)\s*\]/g)) {
    // Un segment écrit en dur ('couloirs') reste fixe ; une expression est un paramètre.
    const extra = m[2].trim() ? m[2].split(',').map((x) => x.trim()).filter(Boolean).map((x) => /^'[^']*'$/.test(x) ? x.slice(1, -1) : ':param') : [];
    out.push({ file, shape: [m[1].slice(1), ...extra].filter(Boolean).join('/') });
  }
  return out;
}

/** Une forme de lien correspond à une route : segments fixes égaux, et un paramètre là où la route en attend un. */
function matches(shape: string): boolean {
  const s = shape.split('/').filter(Boolean);
  return [...routes].some((r) => {
    const p = r.split('/').filter(Boolean);
    return p.length === s.length && p.every((seg, i) => seg.startsWith(':') ? true : s[i] === seg);
  });
}

test('F3 : chaque lien des gabarits mène à une route déclarée', () => {
  const all = sources(app).flatMap(links);
  assert.ok(all.length > 40, `liens relevés : ${all.length}`);
  const broken = all.filter((l) => !matches(l.shape)).map((l) => `${l.file.slice(app.length + 1)} → /${l.shape}`);
  assert.deepEqual(broken, []);
});

test('F3 : la forme d\'un lien se lit comme l\'interface', () => {
  assert.ok(matches('objets/:param'));
  assert.ok(matches('parcours/:param'));
  assert.ok(matches(''));
  assert.ok(!matches('objet/:param'), 'une route mal orthographiée échoue');
  assert.ok(!matches('processus'), 'il manque l\'identifiant');
});
