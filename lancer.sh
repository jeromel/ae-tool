#!/usr/bin/env bash
# Lance l'outil sur ce poste. Les données sont rangées dans le dossier « donnees », à côté du code,
# et non dans le dossier de compilation : un nettoyage ou une recompilation ne les efface pas.
# Usage : ./lancer.sh [port]        CONSTRUIRE=1 ./lancer.sh pour forcer une construction complète.
set -euo pipefail
root="$(cd "$(dirname "$0")" && pwd)"
port="${1:-5080}"
donnees="$root/donnees"
fichier="$donnees/referentiel.json"
mkdir -p "$donnees"

# Reprise des données d'une version antérieure, qui les rangeait dans le dossier de compilation. Sur une copie neuve, ce
# dossier n'existe pas : sans ce test, « find » échouait sous pipefail et le script s'arrêtait sans un mot (depuis deab227).
if [ ! -f "$fichier" ] && [ -d "$root/backend/src/AeTool.Api/bin" ]; then
  ancien="$(find "$root/backend/src/AeTool.Api/bin" -name referentiel.json -printf '%T@ %p\n' 2>/dev/null | sort -rn | head -1 | cut -d' ' -f2- || true)"
  if [ -n "$ancien" ]; then cp "$ancien" "$fichier"; echo "Données reprises de $ancien"; fi
fi

# L'interface compilée porte un témoin (version et empreinte de ses sources) : absente, ou d'une autre version, ou
# construite sur d'autres sources que celles du dossier, elle est reconstruite.
version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/backend/Directory.Build.props")"
empreinte="$("$root/build.sh" --empreinte)"
temoin="$root/backend/src/AeTool.Api/wwwroot/version.txt"
if [ "${CONSTRUIRE:-0}" = "1" ] || [ ! -f "$temoin" ] || [ "$(cat "$temoin")" != "$version $empreinte" ]; then "$root/build.sh"; fi

# Décision 020 : hors développement, l'outil n'écoute en HTTP que sur autorisation explicite, et sur ce poste seulement.
echo "Données : $donnees"
echo "Adresse : http://localhost:$port  (Ctrl+C pour arrêter)"
exec dotnet run -c Release --project "$root/backend/src/AeTool.Api" -- --urls "http://localhost:$port" --DataPath "$fichier" --Http:Autoriser=true
