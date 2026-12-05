// Ouvre le site en file:// à 1440 et suit les mêmes pages : erreurs de console, requêtes refusées, texte de la page.
// Les pages sont celles que l'enregistrement a suivies (routes.txt). Usage : node recetter.mjs <site> <captures>
import { chromium } from 'playwright-core';
import { resolve } from 'node:path';
import { readFileSync } from 'node:fs';
const [site, out] = process.argv.slice(2);
const routes = readFileSync(site + '/routes.txt', 'utf8').split('\n').filter(Boolean);
const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
const errors = [];
page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
page.on('pageerror', (e) => errors.push('page : ' + e.message));
page.on('requestfailed', (q) => errors.push('refus : ' + q.url().replace(/^.*\/data\//, 'data/')));
await page.goto('file://' + resolve(site, 'index.html') + '#/', { waitUntil: 'load' });
await page.waitForTimeout(1500);
for (const [i, target] of routes.entries()) {
  await page.evaluate((t) => { location.hash = '#' + t; }, target);
  await page.waitForTimeout(1200);
  const text = (await page.locator('main').first().innerText()).replace(/\s+/g, ' ').slice(0, 160);
  console.log(`${i + 1}. ${target} : ${text}`);
  await page.screenshot({ path: `${out}/maquette-${i + 1}-1440.png` });
}
console.log(errors.length ? 'Erreurs :\n' + [...new Set(errors)].join('\n') : 'Aucune erreur de console.');
await browser.close();
