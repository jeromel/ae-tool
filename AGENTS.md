# Point d'entrée pour les agents

Cette branche peut être en retard sur le travail en cours. Avant de répondre sur l'état du projet ou de modifier un fichier, trouver la branche la plus avancée. Le propriétaire n'a pas à l'indiquer.

```sh
# Si git rev-parse --is-shallow-repository répond true : git fetch --unshallow
git fetch origin --prune '+refs/heads/*:refs/remotes/origin/*'
git for-each-ref --sort=-committerdate --format='%(refname:short)' refs/remotes/origin |
while read -r b; do
  case "$b" in origin|origin/HEAD) continue ;; esac
  git merge-base origin/main "$b" >/dev/null || continue
  git cat-file -e "$b:docs/avancement.md" 2>/dev/null || continue
  echo "$b | $(git log -1 --format=%cs "$b") | retard/avance $(git rev-list --left-right --count "origin/main...$b" | tr '\t' '/')"
done
```

1. Parmi les branches listées, retenir celle qui contient les autres (`git merge-base --is-ancestor AUTRE RETENUE` renvoie 0). Si deux branches ont divergé, comparer leurs commits et demander au propriétaire si le choix change le travail.
2. Y lire `AGENTS.md`, puis suivre `docs/reprise.md` s'il existe, par exemple avec `git show BRANCHE:docs/reprise.md`. Les règles de cette branche remplacent cette page.
3. Créer sa propre branche à partir d'elle, sauf consigne contraire.
4. Annoncer l'état trouvé, ce qui est vérifié et la suite proposée avant toute modification.

Si aucune branche n'est listée, `main` est à jour : partir de `README.md` et de `docs/`.

Le dépôt est public : aucun secret, aucune donnée réelle, aucun détail de faille non corrigée.
