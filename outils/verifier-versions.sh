#!/usr/bin/env bash
# Décision 021 : la publication ne part que des outils figés dans outils/versions-publication.
# Usage : verifier-versions.sh [version-sdk version-node]  (sans argument : celles du poste, lues dans le dépôt).
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
fichier="$root/outils/versions-publication"
valeur() { sed -n "s/^$1=\(.*\)$/\1/p" "$fichier" | tr -d '[:space:]'; }
bande="$(valeur sdk)"; majeur_node="$(valeur node)"
if [[ -z "$bande" || -z "$majeur_node" ]]; then echo "outils/versions-publication illisible : il faut une ligne sdk= et une ligne node=." >&2; exit 2; fi

if [[ $# -ge 2 ]]; then sdk="$1"; node="$2"
else
  sdk="$(cd "$root" && dotnet --version 2>/dev/null || true)"
  node="$(node --version 2>/dev/null || true)"
fi
node="${node#v}"

# « 10.0.4xx » : tout SDK 10.0.400 à 10.0.499.
motif="^${bande//./\\.}$"; motif="${motif//xx/[0-9][0-9]}"
erreurs=0
if ! [[ "$sdk" =~ $motif ]]; then
  echo "Publication arrêtée : SDK .NET ${sdk:-absent}, attendu ${bande} (outils/versions-publication). Installez un SDK ${bande}." >&2; erreurs=1
fi
if [[ "${node%%.*}" != "$majeur_node" ]]; then
  echo "Publication arrêtée : Node ${node:-absent}, attendu ${majeur_node}.x (outils/versions-publication). Installez Node ${majeur_node}." >&2; erreurs=1
fi
[[ $erreurs -eq 0 ]] && echo "Outils de publication : SDK $sdk (bande $bande), Node $node (version $majeur_node)."
exit $erreurs
