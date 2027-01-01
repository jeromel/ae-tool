// 029 lot 3, sortie B : l'interface d'un export ouvert par double-clic (file://). Un navigateur n'y charge ni module ES ni
// chargement différé : l'interface construite (main et ses morceaux, y compris ceux des routes chargées à la demande) est
// regroupée en un seul script classique. Fait à la construction, sur ce poste ; l'exe l'incorpore avec le reste de
// wwwroot, et l'export le recopie tel quel. Le poste du PO n'a besoin ni de Node ni d'esbuild.
// esbuild est celui qu'installe déjà la construction d'Angular : aucune dépendance nouvelle.
import { build } from 'esbuild';
import { cpSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const browser = fileURLToPath(new URL('./dist/frontend/browser/', import.meta.url));
const out = join(browser, 'statique');
mkdirSync(out, { recursive: true });
const main = readdirSync(browser).find((f) => /^main-.*\.js$/.test(f));
if (!main) throw new Error('main-*.js introuvable : lancer « ng build » d\'abord.');

// Les import() des routes paresseuses sont résolus et inclus : un seul paquet, aucun fichier chargé après coup.
await build({ entryPoints: [join(browser, main)], bundle: true, format: 'iife', minify: true, logLevel: 'warning', outfile: join(out, 'app.js') });
const css = readdirSync(browser).find((f) => /^styles-.*\.css$/.test(f));
// La police est appelée par « ./media/… » : relatif, il marche aussi en file://.
writeFileSync(join(out, 'styles.css'), readFileSync(join(browser, css)));
cpSync(join(browser, 'media'), join(out, 'media'), { recursive: true, filter: () => true });
cpSync(join(browser, 'favicon.ico'), join(out, 'favicon.ico'));
console.log(`statique/app.js : ${readFileSync(join(out, 'app.js')).length} octets`);
