# Que peut-on faire dans AE Tool ?

Le [suivi R1](avancement.md) fixe les compteurs. Cette matrice relie chaque résultat aux [exigences du cahier](couverture-cahier-des-charges.md) et indique comment il a été vérifié. Elle distingue les preuves historiques et les nouveaux essais du parcours Avis. Le détail des essais récents figure dans [le relais](en-cours.md).

**V** signifie vérifié sur le périmètre indiqué, **P** partiel et **AV** à vérifier. Une preuve serveur peut exister avant l’écran. Un test sur données fictives laisse ouverte la validation dans l’entreprise.

## Lot 1 · Retrouver une information fiable sur le SI

| Jalon | Exigences principales | Parcours, preuve et reste à établir |
|---|---|---|
| 1a · V | EF-01/02/05, ED-03/04 | Réimporter Archi et CMDB, retrouver la même fiche et arbitrer les homonymes. P0 navigateur et serveur. [Recette](recette-produit.md#p0--une-seule-fiche-par-serveur) |
| 1b · V | EF-05/42/43, EV-04 | Suivre la donnée du processus aux applications et au responsable, retrouver un contact depuis un service exposé. P1 navigateur. EF-42 garde l’écart du graphe navigable dessiné. [P1](../outils/recette-p1.py) |
| 1c · V | EF-03/04/44 | Rouvrir le filtre JSON, obtenir les mêmes 30 fiches en CSV et XLSX. Navigateur et relecture openpyxl. EF-03 partielle, recherche textuelle sans choix de propriété arbitraire. EF-44 reste plus large que l’export du référentiel. [Exports](../outils/recette-exports.py) |
| 1d · V | EF-05/53, ED-05 | Répartir 652 fiches par type et propriétaire, vérifier dates absentes et futures. Navigateur et serveur. La fraîcheur et les regroupements corrigent l’ancien constat EF-53. La nomination obligatoire du responsable est distincte. [Recette qualité](../outils/recette-qualite.py) |

## Lot 2 · Instruire un projet avec les données des sources

| Jalon | Exigences principales | Parcours, preuve et reste à établir |
|---|---|---|
| 2a · V | EF-04/05, ED-03/04, interface CMDB | Réutiliser un profil de transcodage et arbitrer les valeurs concurrentes par champ avec leur provenance. Tests serveur Tabular et Origins. [Suivi](avancement.md#critères-de-fin-r1) |
| 2b · V | EF-04/20, interface CMDB | Rattacher un concept générique à un groupe CMDB et préparer le CSV d’une sélection ou d’un projet. Tests serveur Group et unitaire interface. Acceptation par la CMDB en S4. [CSV](../frontend/tests/cmdb-export.test.ts) |
| 2c · V | EF-20 à 23 | Ouvrir un projet depuis son objectif, comparer options, impacts et adhérences, repérer la décision attendue. P1 navigateur et ProjectPageTests serveur. [Tests](../backend/tests/AeTool.Tests/ProjectPageTests.cs) |
| 2d · AV | EF-12/20/24, EX-05, interfaces CMDB et projets | Serveur et HTTP fictifs pour la comparaison planifiée, le rejeu de projet et le refus du rapport périmé. Parcours navigateur de la planification, clavier et retour par « À traiter ». [Avis](avis-architecture.md), décision distincte du comité et impression restreinte vérifiés dans Chromium avec Hydréane. Messages distincts pour une panne, une source vide et une comparaison sans écart vérifiés par [test serveur](../backend/tests/AeTool.Tests/SourcesApiTests.cs). Raccordement CMDB réel à qualifier. Raccordements réels Planner et Gouti reportés après 2d par le PO. [Preuves](en-cours.md) · [039](decisions/039-avis-d-architecture-et-comparaison-planifiee.md) |

## Lot 3 · Représenter le SI et réconcilier les dessins

| Jalon | Exigences principales | Parcours, preuve et reste à établir |
|---|---|---|
| 3a · V | EF-61/68/69, ED-02/03 | Reprendre une session Archi, qualifier puis réconcilier le retour XML. Navigateur sur référentiel jetable. [Session Archi](../outils/recette-session-archi.py) |
| 3b · V | EV-01, EF-61/69 | Qualifier draw.io et BPMN, rapprocher formes, séquences et conditions au retour. Navigateur et tests serveur de l’import. [Qualification](../outils/recette-qualification.py) |
| 3c · P | EF-61/63/64/69 | Distinguer application, base, donnée et ports dans les vues. Navigateur pour les écoutes. [Création personnalisée](../outils/recette-types.py) vérifiée du paramétrage au formulaire, à la liste et à la fiche. [Diagramme ArchiMate](rendu-personnalise.png) vérifié pour un type personnalisé, deux formes, le pictogramme, la couleur et un port explicite. [Réglage individuel, réinitialisation et dessin draw.io](representations.md) vérifiés sur le même objet. Recette Hydréane isolée réussie. Validation R1 à intégrer. [Écoutes](../outils/recette-ecoutes.py) |
| 3d · AV | EF-60/62/65/66/67, EV-02 | Export Archi en place. [Disposition](../outils/recette-disposition.py) et [PNG du cadrage](../outils/recette-image.py) vérifiés sous Chromium. [Composition d’une vue](../outils/recette-dessin.py) : objets, liens permis par le métamodèle, imbrication, alignement, étape de scénario, PNG, SVG, PDF et paquet autonome sous Chromium. L’éditeur draw.io intégré reste absent. Arbitrer l’équivalence d’un aller-retour externe. [Vue Angular](../frontend/src/app/pages/views.ts) |

## Lot 4 · Préparer un changement et intégrer le réalisé

| Jalon | Exigences principales | Parcours, preuve et reste à établir |
|---|---|---|
| 4a · V | EF-30 à 36, EV-03 | Comparer variantes et étapes, remplacer un serveur et vérifier applications et flux dans la projection. P1 navigateur et TrajectoryTests serveur. [Tests](../backend/tests/AeTool.Tests/TrajectoryTests.cs) |
| 4b · V | EF-12/52/54 | Consigner, réexaminer et relire l’historique via le serveur, avec date de décision et « qui a tranché ». Absence d’écran complet du registre des décisions à arbitrer. La saisie comité couvre l’instance et la date. Le réexamen complet depuis l’interface reste à établir. [API](../backend/src/AeTool.Api/Endpoints/DecisionEndpoints.cs) · [033](decisions/033-registre-des-decisions.md) |
| 4c · P | EF-30 à 36, ED-06/07 | Export projet de lecture et saisie locale disponibles. Démontrer l’aller-retour modifiable isolé, sans données voisines hors périmètre. [031](decisions/031-vue-projet-une-page.md) |
| 4d · P | EF-30 à 36, EF-51/52, ED-04 | Le formulaire et les tests serveur couvrent le nom et une propriété du remplaçant, avec historique du scénario et refus d’une saisie périmée. Étendre aux écarts de flux et démontrer la validation du réalisé et la publication contrôlée dans l’existant. [Tests](../backend/tests/AeTool.Tests/FieldReturnTests.cs) |

## Quand la version est-elle terminée ?

Les quatre lots doivent satisfaire les seize critères. Il faut aussi terminer les contrôles ci-dessous et traiter les écarts du cahier ou documenter une dérogation explicite. ET-04 (stockage fichier) en bénéficie déjà. Les anciens constats de la version 0.15.0 nécessitent une nouvelle vérification avant toute conclusion sur une exigence.

- Architecture 3/3 · A1 et A2 (ET-02/03) vérifiés sur les frontières et ports des parcours engagés. A3 vérifié à 1 920 × 1 080 en navigateur, profils simulés côté interface. Le « registre » de cette recette est celui des données personnelles. [034](decisions/034-migration-modulaire.md) · [A3](../outils/recette-a3.py)
- Sécurité 1/4 · S1 vérifié sous Linux (ET-33, EX-04). S2 attend le scénario simultané dossier/trousseau. S3 attend le poste Windows et la restauration après rotation sur un second poste. S4 attend les échanges tiers réels, la vérification des périmètres et l’arbitrage sur le rapport de fouille (ED-07, 038). [038](decisions/038-confidentialite-poste.md) · [Pilote](stockage-protege.md)
