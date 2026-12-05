#!/usr/bin/env bash
# Maquette file:// : regroupe l'interface construite en un seul script classique (sans module ni chargement différé).
# Usage : assembler.sh <dossier de l'interface construite> <site>
set -euo pipefail
src="${1:?}"; site="${2:?}"; here="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$site"
main="$(ls "$src"/main-*.js)"
"$here/../../frontend/node_modules/.bin/esbuild" "$main" --bundle --format=iife --minify --log-level=warning --outfile="$site/app.js"
# Les polices sont appelées par un chemin absolu (/polices/…) : en file://, il désigne la racine du disque.
sed 's#url(/polices/#url(polices/#g' "$src"/styles-*.css > "$site/styles.css"
cp -r "$src/polices" "$site/" 2>/dev/null || true
cp "$src"/favicon.ico "$site/" 2>/dev/null || true
cat > "$site/index.html" <<'HTML'
<!doctype html>
<html lang="fr">
<head>
  <meta charset="utf-8">
  <title>Référentiel d'architecture</title>
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <link rel="stylesheet" href="styles.css">
</head>
<body>
  <app-root></app-root>
  <script>window.__AE_STATIQUE__ = true;</script>
  <script src="app.js"></script>
</body>
</html>
HTML
ls -la "$site/app.js" | awk '{print "app.js : " $5 " octets"}'
