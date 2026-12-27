# Travail en cours sur cette branche

État provisoire, réécrit à chaque livraison. La méthode pour le lire et le vérifier est dans [le guide de reprise](reprise.md). Le [suivi](avancement.md) reste la seule référence des jalons et des compteurs.

## Jalon en cours · 2d

Constaté en simulation sur données fictives. Aucun raccordement réel. Le jalon reste « À vérifier ».

| Sujet | État |
|---|---|
| Import, rejeu, modification et conflit entre sources par API | Fonctionne |
| Projets par le client générique, avec le type `projet` | Fonctionne, test automatisé à ajouter |
| Lecture incomplète signalée, disparus dits non fiables | Livré, répétitions entre pages comprises. Page plafonnée en cours. Une ligne supprimée chez la source entre deux pages reste un faux disparu sans trace |
| « Tout importer » signale une source à vérifier | Livré |
| Réponse interrompue ou total mal formé, message clair | Livré |
| Application liée au rapport affiché, sinon 409 | Livré |
| Connexion directe aux sources, sans proxy (019, précision) | Livré, proxy Windows non essayé |
| Avis d'architecture, EF-24, et comparaison planifiée | Conçus, [décision 039](decisions/039-avis-d-architecture-et-comparaison-planifiee.md) acceptée, construction commencée |

Derniers tests, Linux et .NET 10, au commit ed442ff : 780/780 serveur, 269/269 interface. Contre-vérification par un agent qualite distinct du dev, livraison acceptée.

## Prochaine action

1. Sources : page plafonnée, puis lots P1 et P2 de la décision 039.
2. Registre et avis : import des décisions, puis lots L1 et L2.
3. Ensuite, écrans L3 et P3, décision du comité L4, test automatisé des projets par API, contre-vérification et suite complète.

## Fichiers réservés

Équipe Claude, sur la branche qui porte cette note, le 2026-12-27.

- Sources : `RestSourceClient.cs`, `backend/src/AeTool.Api/Sources/`, `backend/src/AeTool.Application/Sources/`, `StorageTransfer.cs`, `frontend/src/app/pages/source/`.
- Avis : `Decisions.cs`, `DecisionImporter.cs`, `Model.cs`, `Upgrade.cs`, `IdentityMerge.cs`, `Workspace.cs`, `AccessRules.cs`, `ScopeContext.cs`, `AppHost.cs`, `DecisionEndpoints.cs`, les nouveaux fichiers `Opinion*`, `project-header.ts`, `app.routes.ts`.
- Les tests associés. Les autres fichiers sont libres.

Intégrateur : à désigner par le propriétaire.

## Arbitrages attendus du propriétaire

1. Raccordement réel de l'outil de projet, après 2d : accès et authentification.
2. Registre des décisions sans écran : le noter ou non comme écart de 4b.
