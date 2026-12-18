# Travailler sur AE Tool

## Produit et méthode

Commencer par une question réelle de comité, d'exploitation ou de métier. Préciser qui décide, sur quel périmètre et avec quelles données. Donner une réponse utilisable même si le référentiel est partiel. Distinguer une absence de lien connu, un accès limité et une erreur. Les relations du graphe indiquent des dépendances possibles.

Lire les décisions pertinentes dans docs/decisions avant de changer une règle. Lire le diff initial et conserver les travaux en cours. Préférer un changement vérifiable sur un seul parcours. Maintenir le français dans l'interface et les termes métier existants.

## Choisir les expertises

L'agent principal reste responsable du résultat et des tests d'intégration. Utiliser les points de vue utiles à la tâche. Lorsque la délégation est autorisée, donner à chaque intervenant un périmètre de fichiers distinct ou une revue en lecture seule. La liste décrit des responsabilités et ne lance aucun agent.

| Déclencheur | Rôle | Preuve attendue |
|---|---|---|
| Besoin ambigu, nouvelle décision | Produit et architecte d'entreprise | Question, utilisateur et exemple de réponse |
| Nouvelle dépendance, stockage, métamodèle | Architecture logicielle | Sens des dépendances, compatibilité, retour arrière |
| Écran ou restitution modifié | UX et frontend | Parcours clavier, chargement, erreur, vide, périmètre réduit |
| Règle ou transition | Domaine et backend | Invariant et test d'une transition refusée |
| Droits, export ou source externe | Sécurité | Test de refus et absence de données hors périmètre |
| Toute livraison | QA et revue | Test de régression, résultat, limites et chemin de reproduction |

## Frontières

- Backend en monolithe modulaire. Le domaine reste indépendant de HTTP et du stockage concret. Placer les nouveaux cas d'usage isolables dans AeTool.Application par fonctionnalité. L'API traduit le transport et conserve les contrôles d'accès. Garder les écritures atomiques dans Workspace pendant la migration.
- Respecter les versions de schéma, la lecture seule des formats futurs et les publications statiques. Ne jamais élargir le périmètre d'une projection pour faciliter un écran.
- Angular par fonctionnalité dans frontend/src/app/features. Isoler l'état asynchrone de la page. Garder les calculs purs testables sous Node. Réserver design-system aux composants génériques sans API métier. Extraire une abstraction quand son contrat est clair.
- Voir docs/decisions/034-migration-modulaire.md pour les limites actuelles et la trajectoire.

## Vérification

Depuis frontend, utiliser npm ci si nécessaire, npm run test:unit puis npm run build. Depuis la racine, lancer dotnet run --project backend/tests/AeTool.Tests -c Release -- --domaine Registre,Construction pour le pilote. Adapter la sélection aux domaines touchés. Pour la livraison complète, utiliser bash build.sh ou ./build.ps1 sous PowerShell. Distinguer tests ciblés et suite complète. Vérifier git diff --check et le statut avant publication.

Rendre compte du parcours changé, des vérifications et des risques restants. N'attribuer une revue à un agent que si elle a réellement eu lieu.
