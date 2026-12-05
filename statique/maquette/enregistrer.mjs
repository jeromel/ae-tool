// Maquette file:// (refonte, décision 026) : parcourt l'interface servie par le banc et enregistre chaque réponse GET de
// l'API en script classique, data/existant/<clé>.js. Usage : node enregistrer.mjs <banc> <code> <modèle> <site> <routes…>
import { chromium } from 'playwright-core';
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
const [base, code, model, site, ...routes] = process.argv.slice(2);
const key = (p) => encodeURIComponent(p.replace(/^\//, '')).replace(/[!'()*.]/g, (c) => '%' + c.charCodeAt(0).toString(16).toUpperCase()).replace(/%/g, '~');
const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
const r = page.request;
let s = await (await r.get(base + '/api/auth/session')).json();
await r.post(base + '/api/auth/setup', { data: { code, login: 'banc', name: 'Banc', password: 'Banc-de-recette-2026!' }, headers: { 'X-CSRF-TOKEN': s.csrfToken } });
s = await (await r.get(base + '/api/auth/session')).json();
if (!s.authenticated) await r.post(base + '/api/auth/login', { data: { login: 'banc', password: 'Banc-de-recette-2026!' }, headers: { 'X-CSRF-TOKEN': s.csrfToken } });
s = await (await r.get(base + '/api/auth/session')).json();
await r.post(base + '/api/import/archimate', { data: readFileSync(model, 'utf8'), headers: { 'X-CSRF-TOKEN': s.csrfToken, 'Content-Type': 'application/xml' } });
const items = (await (await r.get(base + '/api/objects?limit=5000')).json()).items;
const id = (n) => items.find((o) => o.name === n)?.id;
mkdirSync(site + '/data/existant', { recursive: true });
let n = 0;
const resolved = [];
page.on('response', async (res) => {
  const u = new URL(res.url());
  if (res.request().method() !== 'GET' || !u.pathname.startsWith('/api/') || !res.ok()) return;
  const path = u.pathname.slice(4) + u.search;
  writeFileSync(`${site}/data/existant/${key(path)}.js`, `__aeData(${JSON.stringify(key(path))}, ${await res.text()});\n`);
  n++;
});
for (const route of routes) {
  const target = route.replace(/\{([^}]+)\}/g, (_, name) => id(name));
  resolved.push(target);
  await page.goto(base + target, { waitUntil: 'networkidle' });
}
await page.waitForTimeout(500);
writeFileSync(site + '/routes.txt', resolved.join('\n') + '\n');
console.log(`${n} réponses enregistrées pour ${routes.length} pages`);
await browser.close();
