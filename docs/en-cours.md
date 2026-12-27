# Travail en cours sur cette branche

État provisoire, réécrit à chaque livraison. La méthode pour le lire et le vérifier est dans [le guide de reprise](reprise.md). Le [suivi](avancement.md) reste la seule référence des jalons et des compteurs.

## Jalon en cours · 2d

Constaté en simulation sur données fictives. Aucun raccordement réel. Le jalon reste « À vérifier ».

| Sujet | État |
|---|---|
| Import, rejeu, modification et conflit entre sources par API | Fonctionne |
| Projets par le client générique, avec le type `projet` | [Recette automatisée](../outils/recette-2d-projets.py) sur API fictive, y compris après redémarrage |
| Lecture incomplète signalée, disparus dits non fiables | Livré, répétitions entre pages comprises. Page plafonnée traitée en bfc9a7a. Sans total ni lien reconnu, une page courte ne prouve plus la fin. Une ligne supprimée chez la source entre deux pages reste un faux disparu sans trace |
| « Tout importer » signale une source à vérifier | Livré |
| Réponse interrompue ou total mal formé, message clair | Livré |
| Application liée au rapport affiché, sinon 409 | Livré |
| Connexion directe aux sources, sans proxy (019, précision) | Livré, proxy Windows non essayé |
| Avis d'architecture, EF-24, et comparaison planifiée | Conçus, [décision 039](decisions/039-avis-d-architecture-et-comparaison-planifiee.md) acceptée. Construction annoncée sur la branche Claude, absente des commits repris jusqu’à 48639c2 |

Dernière vérification sur Linux au commit 8045a68. Compilation Release .NET 10, 103/103 tests ciblés (RestSourceClient, SourcesApi, Storage, ComparisonSchedule) et recette projets par API avec redémarrage. La suite complète reste à rejouer après intégration.

Planification éteinte par défaut. Première échéance à J+1 ou J+7 après activation, un seul rattrapage, reprise des erreurs passagères le lendemain et suspension après trois échecs. Refus ou configuration invalide suspendent immédiatement le compte. L’état séparé suit le transfert et la rotation des clés. Aucun service ne lance encore les comparaisons.

Vérification antérieure sur Linux, code de Claude repris à `48639c2` et recette Codex `aa6bf02`. Suite serveur .NET 10 réussie (780/780), interface (269/269), compilation Angular et regroupement statique réussis. Contre-vérification indépendante du parcours projet avant ajout du redémarrage, puis vérification du redémarrage par la coordination.

## Preuve reproductible des projets par API

Depuis la racine, avec le SDK .NET 10 et Python 3.11 ou supérieur, exécuter sur un poste de test :

```sh
dotnet build backend/src/AeTool.Api -c Release
python3 outils/recette-2d-projets.py
```

La recette lance une API AE Tool temporaire et un service de projets fictif en boucle locale. Elle vérifie la comparaison sans écriture, la création, le rejeu sans doublon et le refus HTTP 409 d’un rapport remplacé. La liste et le dossier affichent le même identifiant et le statut attendu. Après redémarrage de l’API, le projet est conservé et la comparaison ne montre aucun écart. Aucun compte de production requis. Ce test ne couvre ni Planner ni Gouti.

## Prochaine action

1. Sources, décision 039, P2 : brancher le service de comparaison sans application automatique. Dériver une clé opaque par origine et compte sans persister de secret. Garder le rapport valable si la lecture est vide ou incomplète. Préserver son identifiant si son contenu ne change pas.
2. Registre et avis : import des décisions, puis lots L1 et L2.
3. Ensuite, écrans L3 et P3, décision du comité L4, contre-vérification et suite complète.

## Fichiers réservés

Relais du 2026-12-27 sur `codex/architecture-pilote` après interruption de Claude. Dernier commit repris de `claude/funny-hopper-bqy9qr` : `48639c2`. Les fichiers de cette livraison sont libérés. Vérifier les deux branches et les éventuels travaux locaux avant de reprendre P2 ou les avis.

Intégrateur : à désigner par le propriétaire.

## Arbitrages attendus du propriétaire

1. Raccordement réel de l'outil de projet, après 2d : accès et authentification.
2. Registre des décisions sans écran : le noter ou non comme écart de 4b.
