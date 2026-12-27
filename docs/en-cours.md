# Travail en cours sur cette branche

État provisoire, réécrit à chaque livraison. La méthode pour le lire et le vérifier est dans [le guide de reprise](reprise.md). Le [suivi](avancement.md) reste la seule référence des jalons et des compteurs.

## Jalon en cours · 2d

Constaté en simulation sur données fictives. Aucun raccordement réel. Le jalon reste « À vérifier ».

| Sujet | État |
|---|---|
| Import, rejeu, modification et conflit entre sources par API | Fonctionne |
| Projets par le client générique, avec le type `projet` | [Recette automatisée](../outils/recette-2d-projets.py) sur API fictive, y compris après redémarrage |
| Lecture incomplète signalée, disparus dits non fiables | Livré, répétitions entre pages comprises. Page plafonnée à vérifier sur la branche Claude. Une ligne supprimée chez la source entre deux pages reste un faux disparu sans trace |
| « Tout importer » signale une source à vérifier | Livré |
| Réponse interrompue ou total mal formé, message clair | Livré |
| Application liée au rapport affiché, sinon 409 | Livré |
| Connexion directe aux sources, sans proxy (019, précision) | Livré, proxy Windows non essayé |
| Avis d'architecture, EF-24, et comparaison planifiée | Conçus, [décision 039](decisions/039-avis-d-architecture-et-comparaison-planifiee.md) acceptée. Construction annoncée sur la branche Claude, absente des commits repris jusqu’à 48639c2 |

Dernière vérification sur Linux, code de Claude repris à `48639c2` et recette Codex `aa6bf02`. Suite serveur .NET 10 réussie (780/780), interface (269/269), compilation Angular et regroupement statique réussis. Contre-vérification indépendante du parcours projet avant ajout du redémarrage, puis vérification du redémarrage par la coordination.

## Preuve reproductible des projets par API

Depuis la racine, avec le SDK .NET 10 et Python 3.11 ou supérieur, exécuter sur un poste de test :

```sh
dotnet build backend/src/AeTool.Api -c Release
python3 outils/recette-2d-projets.py
```

La recette lance une API AE Tool temporaire et un service de projets fictif en boucle locale. Elle vérifie la comparaison sans écriture, la création, le rejeu sans doublon et le refus HTTP 409 d’un rapport remplacé. La liste et le dossier affichent le même identifiant et le statut attendu. Après redémarrage de l’API, le projet est conservé et la comparaison ne montre aucun écart. Aucun compte de production requis. Ce test ne couvre ni Planner ni Gouti.

## Prochaine action

1. Sources : page plafonnée, puis lots P1 et P2 de la décision 039.
2. Registre et avis : import des décisions, puis lots L1 et L2.
3. Ensuite, écrans L3 et P3, décision du comité L4, contre-vérification et suite complète.

## Fichiers réservés

Équipe Claude, sur `claude/funny-hopper-bqy9qr`, le 2026-12-27.

- Sources : `RestSourceClient.cs`, `backend/src/AeTool.Api/Sources/`, `backend/src/AeTool.Application/Sources/`, `StorageTransfer.cs`, `frontend/src/app/pages/source/`.
- Avis : `Decisions.cs`, `DecisionImporter.cs`, `Model.cs`, `Upgrade.cs`, `IdentityMerge.cs`, `Workspace.cs`, `AccessRules.cs`, `ScopeContext.cs`, `AppHost.cs`, `DecisionEndpoints.cs`, les nouveaux fichiers `Opinion*`, `project-header.ts`, `app.routes.ts`.
- Les tests associés. Les autres fichiers sont libres.

Équipe Codex sur `codex/architecture-pilote` le 2026-12-27. Recette indépendante livrée et fichiers libérés. La branche inclut les commits de Claude jusqu’à `48639c2`. Vérifier les deux branches avant la prochaine reprise.

Intégrateur : à désigner par le propriétaire.

## Arbitrages attendus du propriétaire

1. Raccordement réel de l'outil de projet, après 2d : accès et authentification.
2. Registre des décisions sans écran : le noter ou non comme écart de 4b.
