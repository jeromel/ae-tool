# Reprendre le travail sans indication

Ce guide s'adresse à tout agent, quel que soit son moteur. Il permet de retrouver seul où en est le projet. Il ne cite volontairement aucune branche ni aucun état : ces informations se lisent dans Git au moment de la reprise.

Principe : **Git dit ce qui existe, le suivi dit ce qui est prouvé, la note d'état dit ce qui est commencé.** En cas de contradiction, croire le code et les tests, puis signaler l'écart.

## 1. Trouver la branche la plus avancée

La branche par défaut peut être en retard. Lister toutes les branches avant de lire quoi que ce soit (sous Windows, utiliser Git Bash).

```sh
git fetch --all --prune
base=$(git symbolic-ref -q --short refs/remotes/origin/HEAD || echo origin/main)
git for-each-ref --sort=-committerdate --format='%(refname:short)' refs/remotes/origin |
while read -r b; do
  case "$b" in origin|origin/HEAD) continue ;; esac
  git merge-base "$base" "$b" >/dev/null || { echo "$b | historique séparé"; continue; }
  suivi=non; git cat-file -e "$b:docs/avancement.md" 2>/dev/null && suivi=oui
  echo "$b | $(git log -1 --format=%cs "$b") | retard/avance $(git rev-list --left-right --count "$base...$b" | tr '\t' '/') | suivi $suivi"
done
```

Sur un clone superficiel (`git rev-parse --is-shallow-repository` répond `true`), lancer d'abord `git fetch --unshallow`.

Choisir ainsi :

1. Écarter les branches à l'historique séparé : ce sont des essais ou d'anciennes versions, même si leur date est récente.
2. Parmi les autres, garder celles qui ont un suivi, `docs/avancement.md`.
3. Si l'une contient toutes les autres, la prendre. Le vérifier avec `git merge-base --is-ancestor ANCIENNE RECENTE`, qui renvoie 0 si c'est le cas.
4. Si deux branches ont divergé, lire ce que chacune apporte avec `git log --oneline A..B` et `git log --oneline B..A`. Souvent, l'une intègre et l'autre porte une tâche. Si le choix change le travail à faire, poser la question au propriétaire.
5. Si aucune n'a de suivi, partir de la branche par défaut, lire `README.md` et `docs/`, et le signaler.

Ne pas travailler directement sur la branche trouvée : elle peut appartenir à une autre équipe. Créer la sienne à partir d'elle, sauf consigne contraire du propriétaire ou de la session.

## 2. Lire l'état, dans cet ordre

| Source | Ce qu'elle apprend |
|---|---|
| `AGENTS.md` | Les règles de travail |
| `docs/avancement.md` | Les jalons vérifiés, partiels ou à vérifier, et le prochain |
| `docs/en-cours.md` | Ce qui est commencé, les fichiers réservés et les arbitrages attendus |
| `git log -20 --stat` | Ce qui a réellement changé en dernier |
| `docs/decisions/` | Les règles déjà tranchées sur le sujet |
| Demandes de fusion ouvertes, si accessibles | Les travaux d'autres équipes |

`python3 outils/mission.py` liste les jalons ouverts et `python3 outils/mission.py IDENTIFIANT` prépare la mission.

## 3. Vérifier avant de croire

- Comparer la note d'état aux commits postérieurs : `git log -1 --format=%h -- docs/en-cours.md`, puis `git log --oneline HASH..HEAD`. Si du travail a suivi, la note est peut-être périmée.
- Une correction dite « en cours » est peut-être déjà faite, ou jamais poussée. Chercher dans le code et les tests.
- Lancer les contrôles et les tests indiqués dans `AGENTS.md` pour connaître l'état de départ. Un échec déjà présent se signale avant toute modification. Lancer d'abord `npm ci` dans `frontend`, sinon des tests échouent faute de dépendances. Côté serveur, adapter `--domaine` au jalon : ce sont les noms des classes de `backend/tests/AeTool.Tests`, sans « Tests ».
- Ce qui n'est pas poussé est invisible : conversations, échanges locaux de `sofia/shared/`, commits restés sur un poste. Demander au propriétaire seulement ce qui manque vraiment.

## 4. Choisir la suite

1. Terminer ce qui est commencé et n'est réservé par personne.
2. Sinon, prendre le prochain jalon du suivi.
3. Si un arbitrage du propriétaire bloque, avancer sur ce qui n'en dépend pas et poser la question avec une recommandation.
4. Une réservation vaut si elle nomme une équipe, une branche et une date. Sans commit sur cette branche depuis deux jours, la considérer comme probablement abandonnée et demander au propriétaire de la libérer. En attendant, travailler hors de ces fichiers ou en lecture seule.

Avant la première modification, annoncer en quelques lignes : branche retenue et pourquoi, jalon en cours, ce qui est vérifié ou seulement déclaré, prochaine action et fichiers concernés, questions ouvertes.

## 5. Travailler avec les rôles

Les contrats sont dans `sofia/<rôle>/AGENTS.md` et le routage dans [sofia/sofia.md](../sofia/sofia.md). Ils valent pour tous les moteurs. Choisir les modèles selon la capacité demandée : fort pour l'architecture, la sécurité et le code délicat, moyen pour les tests et les parcours. Si le moteur ne sait pas lancer d'agents, tenir les rôles l'un après l'autre et préciser que la revue n'est pas indépendante.

## 6. Laisser la place au suivant

Avant de s'arrêter, même au milieu d'une tâche :

1. Réécrire `docs/en-cours.md` : fait, commencé, prochaine action, fichiers réservés (équipe, branche, date) ou libérés, arbitrages attendus, derniers résultats de tests.
2. Laisser `docs/avancement.md` à l'intégrateur nommé dans `docs/en-cours.md`, qui ne change un jalon que sur preuve. Si personne n'est nommé, demander au propriétaire.
3. Pousser. Un travail non terminé se pousse aussi, avec un message de commit qui le dit.
4. Le dépôt est public : aucun secret, aucune donnée réelle, aucun détail de faille non corrigée. Transmettre ces éléments au propriétaire directement.

Test simple : un agent qui ne connaît que ce dépôt doit pouvoir répondre à « où en est-on et que fait-on ensuite ? ».

## Demande type à donner à un agent

> Reprends le travail sur ce dépôt. Je ne te donne ni la branche ni l'état : trouve-les. Récupère toutes les branches distantes, repère la plus avancée qui partage l'historique de la branche par défaut et contient `docs/avancement.md`, puis lis-y `AGENTS.md` et `docs/reprise.md` et suis ce guide. Avant de modifier quoi que ce soit, dis-moi où on en est, ce que tu as vérifié et ce que tu proposes.
