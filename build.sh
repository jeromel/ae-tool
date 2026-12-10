#!/usr/bin/env bash
# Construit l'interface, la place dans l'API, compile et lance les tests. Aucun accès réseau requis côté .NET.
set -euo pipefail
cd "$(dirname "$0")"

# Empreinte des sources de l'interface (seule formule, lancer.sh l'appelle par « build.sh --empreinte ») : sources,
# fichiers publics, dépendances et réglages de construction. Un chemin absent est ignoré, jamais une erreur sous pipefail
# (revue ET-13 de Colbert, 29/11).
empreinte() {
  local chemins=() p
  for p in src public package.json package-lock.json angular.json tsconfig.json tsconfig.app.json; do
    [ -e "frontend/$p" ] && chemins+=("$p")
  done
  (cd frontend && find "${chemins[@]}" -type f -print0 | sort -z | xargs -0 sha1sum) | sha1sum | cut -c1-12
}
if [ "${1:-}" = "--empreinte" ]; then empreinte; exit 0; fi

export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
# Tests des modules de calcul du dessin (tracé, disposition, noms), hors navigateur.
(cd frontend && npm ci --no-audit --no-fund && npm run --silent test:unit && npx ng build && node statique.mjs)
rm -rf backend/src/AeTool.Api/wwwroot
mkdir -p backend/src/AeTool.Api/wwwroot
cp -r frontend/dist/frontend/browser/. backend/src/AeTool.Api/wwwroot/
# Le cadre cible suit le SDK retenu (voir backend/Cadre.props) : SDK 8 donne net8.0, SDK 10 donne net10.0, etc.
sdk="$(dotnet --version)"
echo "SDK .NET utilisé : $sdk"
case "$sdk" in 8.*|10.*) ;; *) echo "Ce SDK n'a pas été validé avec l'outil : les tests qui suivent font foi. Pour revenir au SDK 8 : dans global.json, remplacer latestMajor par latestFeature." ;; esac
dotnet build backend/src/AeTool.Api -c Release
dotnet run --project backend/tests/AeTool.Tests -c Release
# Témoin : version et empreinte des sources de l'interface, écrit seulement quand tout est passé. lancer.sh reconstruit
# l'interface quand il ne correspond plus au code (captures de la 0.15.49 prises sur un build périmé), ou après un échec.
version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' backend/Directory.Build.props)"
printf '%s %s\n' "$version" "$(empreinte)" > backend/src/AeTool.Api/wwwroot/version.txt
echo "Lancer : dotnet run --project backend/src/AeTool.Api -c Release --urls http://localhost:5080"
