# Travailler sur AE Tool

## Reprendre le travail

Au début d’une session, si le propriétaire n’indique ni branche ni état, suivre [le guide de reprise](docs/reprise.md). Avant de s’arrêter, mettre à jour [le travail en cours](docs/en-cours.md) et pousser.

## Équipes de fournisseurs différents

Appliquer [la coordination interéquipes](docs/equipes.md) pour partager un jalon. Les profils de modèles Codex concernent Codex. Les autres fournisseurs conservent les mêmes contrats SOFIA et adaptent le modèle à la capacité nécessaire. En parallèle, seul l’intégrateur modifie le suivi après vérification des contributions réunies.

## Suivi stable des livraisons

Lire [le suivi versionné](docs/avancement.md) avant chaque bilan et livraison. Conserver les quatre lots, leurs identifiants, leurs critères et leurs dénominateurs. Seul un arbitrage explicite du propriétaire du produit permet de créer une nouvelle référence. Les campagnes techniques restent rattachées aux jalons existants.

Dans les bilans courants, nommer le jalon en cours et rappeler les quatre lots produit. Garder le numéro de version du tableau dans la documentation. Les étapes internes à un jalon ne changent aucun dénominateur.

À chaque livraison, consigner les preuves, les écarts et le prochain jalon. Ajouter un point daté ou identifié par commit à l’historique sans réécrire les précédents. Exécuter `python3 outils/verifier-avancement.py` et reprendre son bilan dans la réponse avec la variation depuis le dernier point, même si elle est nulle.

## Produit et méthode

Commencer par une question réelle de comité, d'exploitation ou de métier. Préciser qui décide, sur quel périmètre et avec quelles données. Donner une réponse utilisable même si le référentiel est partiel. Distinguer une absence de lien connu, un accès limité et une erreur. Les relations du graphe indiquent des dépendances possibles.

Lire les décisions pertinentes dans docs/decisions avant de changer une règle. Lire le diff initial et conserver les travaux en cours. Préférer un changement vérifiable sur un seul parcours. Maintenir le français dans l'interface et les termes métier existants.

## Coordination SOFIA v0.3.8

Lire [le routage](sofia/sofia.md) et [les conventions](sofia/shared/conventions.md).
Le PO humain tranche les divergences. Codex sélectionne les rôles nécessaires dans le mandat reçu, attribue les fichiers, relaie les avis sans les fusionner et vérifie l’intégration. Pour une mission déléguée, fournir le contrat du rôle, la question et les références autorisées dans un contexte neuf. Les spécialistes ne se délèguent rien entre eux.

Pour une tâche simple, limiter les rôles au besoin. Séparer réalisation et revue. Signaler toute impossibilité de lancer un agent. Ne publier aucune trace privée dans le dépôt public.

Avant chaque mission, appliquer la [sélection des modèles et du niveau de raisonnement](sofia/sofia.md#choix-du-modèle). Vérifier les modèles disponibles. Choisir le profil, ajuster le niveau à la tâche et transmettre explicitement ces réglages si le client ne charge pas les profils. Pour une délégation Codex avec réglages spécifiques, créer un contexte neuf (`fork_turns="none"`) et y fournir le contrat et les références nécessaires.

Compter le coordinateur dans le plafond simultané de 1 à 4 agents. À la fin du lot, signaler les escalades ou replis, comparer l’estimation aux tokens mesurés si disponibles et ajuster la prévision. Signaler une mesure indisponible sans inventer de consommation.

## Cadrage obligatoire

Appliquer [037](docs/decisions/037-coordination-sofia.md) et [038](docs/decisions/038-confidentialite-poste.md). La confidentialité élevée sur poste bureautique courant et l’interopérabilité guident chaque décision d’architecture. Solliciter l’urbaniste au cadrage de ces décisions et transmettre ses orientations avant la conception. Faire examiner les risques par securite. Pour chaque mission déléguée, suivre la clôture des conventions et exécuter `python3 outils/verifier-sofia.py --mission SUJET` avant d’annoncer la fin. Conserver seulement les échanges utiles et les ADR expurgées.

## Référentiel et navigation

Suivre la décision 035 et les [parcours produit](docs/parcours-produit.md). Partir de la fiche et des relations disponibles, même sans dessin importé. Pour toute nouvelle page, prévoir une entrée, une destination explicite et un retour qui conserve le contexte. Réutiliser les contrôles communs et vérifier à 1 920 × 1 080 les informations nécessaires à la décision.
Les exemples Hydréane servent aux démonstrations et aux tests. Dans le produit, utiliser les rôles, les correspondances et les propriétés configurables du métamodèle, les saisies et les imports. Ne jamais déduire une valeur à partir du nom d’un exemple ou d’un port habituel.

## Frontières

- Backend en monolithe modulaire. Le domaine reste indépendant de HTTP et du stockage concret. Placer les nouveaux cas d'usage isolables dans AeTool.Application par fonctionnalité. L'API traduit le transport et conserve les contrôles d'accès. Garder les écritures atomiques dans Workspace pendant la migration.
- Respecter les versions de schéma, la lecture seule des formats futurs et les publications statiques. Ne jamais élargir le périmètre d'une projection pour faciliter un écran.
- Angular par fonctionnalité dans frontend/src/app/features. Isoler l'état asynchrone de la page. Garder les calculs purs testables sous Node. Réserver design-system aux composants génériques sans API métier. Extraire une abstraction quand son contrat est clair.
- Voir docs/decisions/034-migration-modulaire.md pour les limites actuelles et la trajectoire.

## Vérification

Depuis frontend, utiliser npm ci si nécessaire, npm run test:unit puis npm run build. Depuis la racine, lancer dotnet run --project backend/tests/AeTool.Tests -c Release -- --domaine Registre,Construction pour le pilote. Adapter la sélection aux domaines touchés. Pour la livraison complète, utiliser bash build.sh ou ./build.ps1 sous PowerShell. Distinguer tests ciblés et suite complète. Vérifier git diff --check et le statut avant publication.

Rendre compte du parcours changé, des vérifications et des risques restants. N'attribuer une revue à un agent que si elle a réellement eu lieu.
