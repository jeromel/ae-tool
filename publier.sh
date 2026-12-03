#!/usr/bin/env bash
# Prépare le dossier à déposer sur un serveur : API compilée en Release, interface comprise.
# Le résultat (livraison/ae-tool et livraison/ae-tool-<version>.tar.gz) ne contient aucune donnée.
# Prérequis sur le serveur : le runtime ASP.NET Core de la version majeure du SDK utilisé ici. Voir docs/installation.md.
set -euo pipefail
root="$(cd "$(dirname "$0")" && pwd)"

# Décision 021 : outils figés (outils/versions-publication), vérifiés avant toute chose.
"$root/outils/verifier-versions.sh"

"$root/build.sh"

# Failles connues de tous les paquets npm, construction comprise : une faille élevée ou critique, ou un registre
# injoignable, arrête la livraison (exigence ET-23, décision 021).
(cd "$root/frontend" && npm audit --audit-level=high)

sortie="$root/livraison/ae-tool"
rm -rf "$sortie"
dotnet publish "$root/backend/src/AeTool.Api" -c Release -o "$sortie"

version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/backend/Directory.Build.props")"
tar -czf "$root/livraison/ae-tool-$version.tar.gz" -C "$root/livraison" ae-tool
echo "Livraison prête : $root/livraison/ae-tool-$version.tar.gz"

# EV-19, décision 022 : l'exe portable Windows, un seul fichier, après les mêmes contrôles (021). Runtime embarqué
# (--self-contained), sans compression ni extraction sur le disque. Le runtime Windows vient de nuget.org, seule source
# ouverte ici, pour ses trois seuls paquets, signature exigée (outils/nuget-portable.config).
# PathMap : aucun chemin de la machine de construction n'est inscrit dans les bibliothèques de l'exe.
# --packages : un dossier de paquets à lui, que seule cette restauration remplit, signature exigée. Le cache commun
# (~/.nuget/packages) n'est pas revérifié pour un paquet déjà présent : il ne sert pas ici.
portable="$root/livraison/portable"
rm -rf "$portable"
dotnet publish "$root/backend/src/AeTool.Api" -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=false -p:EnableSingleFileAnalyzer=false \
  -p:ModePortable=true -p:DebugType=none -p:PathMap="$root=ae-tool" -p:RestoreConfigFile="$root/outils/nuget-portable.config" \
  --packages "$root/.paquets-portable" -o "$portable"
# Rien d'autre que l'exe : une bibliothèque native laissée à côté reviendrait à Colbert avant tout choix (point 2).
autres="$(ls -A "$portable" | grep -vx 'AeTool.Api.exe' || true)"
if [ -n "$autres" ]; then echo "La publication portable a laissé d'autres fichiers que l'exe : $autres" >&2; exit 1; fi
exe="ae-tool-$version-win-x64.exe"
cp "$portable/AeTool.Api.exe" "$root/livraison/$exe"
(cd "$root/livraison" && sha256sum "$exe" > "$exe.sha256")
runtime="$(dotnet msbuild "$root/backend/src/AeTool.Api" -getProperty:BundledNETCoreAppPackageVersion -p:RuntimeIdentifier=win-x64 -p:SelfContained=true)"
echo "Exe portable prêt : $root/livraison/$exe ($(stat -c %s "$root/livraison/$exe") octets, runtime .NET $runtime embarqué)"
echo "SHA-256 : $(cut -d' ' -f1 "$root/livraison/$exe.sha256")"
