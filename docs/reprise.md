# Reprendre le travail avec un autre moteur

Cette fiche décrit le travail en cours sur la branche `claude/funny-hopper-bqy9qr`. Le [suivi](avancement.md) reste la seule référence des jalons et des compteurs. Les règles communes sont dans [AGENTS.md](../AGENTS.md) et [la coordination interéquipes](equipes.md).

## Démarrer

```sh
git fetch origin claude/funny-hopper-bqy9qr
git switch -c <equipe>/<sujet> FETCH_HEAD
python3 outils/verifier-sofia.py
python3 outils/mission.py 2d --mode realisation
```

Codex lit `AGENTS.md` et les profils de `.codex/agents/`. Claude Code lit `CLAUDE.md` et `.claude/agents/`. Les deux jeux renvoient aux mêmes contrats de `sofia/`. Pour un autre moteur, transmettre `AGENTS.md`, cette fiche et `sofia/<rôle>/AGENTS.md`.

## Jalon en cours · 2d

Constaté en simulation sur données fictives, révision de départ accda42. Aucun raccordement réel.

| Sujet | État |
|---|---|
| Import, rejeu, modification et conflit entre sources par API | Fonctionne |
| Projets par le client générique, avec le type `projet` | Fonctionne, test automatisé à ajouter |
| Lecture incomplète présentée comme complète | Correction en cours |
| Réponse interrompue ou total mal formé, erreur 500 | Correction en cours |
| « Tout accepter » lié au rapport réellement affiché | Correction en cours |
| Synchronisation planifiée | Absente, décision d'architecture requise (urbaniste puis securite) |
| Avis d'architecture, EF-24 | Absent, décision d'architecture requise |

Un point de sécurité est instruit à part et transmis au propriétaire hors du dépôt public.

## Fichiers réservés

Pendant les corrections : `backend/src/AeTool.Api/Sources/`, `SourceEndpoints.cs`, `RestSourceClient.cs`, `Reconciliation.cs`, `frontend/src/app/pages/source/` et leurs tests.

## Arbitrages attendus du propriétaire

1. Synchronisation planifiée : comparer seulement (recommandé, conforme à la [décision 005](decisions/005-sources-externes.md)) ou aussi appliquer.
2. Outil de gestion de projet à raccorder, pagination et authentification.
3. Qui rend l'avis d'architecture : nouvelle nature dans le [registre](decisions/033-registre-des-decisions.md) (recommandé) ou circuit séparé.
4. Registre des décisions sans écran : le noter ou non comme écart de 4b.

## Tenir cette fiche

La mettre à jour dans le même commit que le travail, et pousser à chaque étape. Ce qui n'est pas poussé n'est pas transmis : les échanges de `sofia/shared/` et les conversations restent locaux.
