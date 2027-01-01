# AE Tool · Avancement de la version

**Quatre lots produit fixes.** Architecture et sécurité sont transversales. A2 désigne le deuxième jalon d’architecture. R1 identifie uniquement la version de ce tableau. Point de départ du code [4033b6b](https://github.com/jeromel/ae-tool/commit/4033b6b). Les quatre intitulés viennent du [cahier des charges](../couverture-cahier-des-charges.md#où-en-sont-les-lots). Les jalons ci-dessous sont une reconstruction de suivi à partir des demandes, des décisions et des livraisons. Ils ne constituent pas une nouvelle commande.

| Périmètre | Jalons vérifiés | Prochaine preuve attendue |
|---|---:|---|
| 1 · Référentiel | 4/4 | Maintenir les quatre parcours en non-régression |
| 2 · CMDB et projets | 4/4 | Essayer le raccordement réel avec la DSI, suivi en S4 |
| 3 · Modélisation | 4/4 | Maintenir les recettes de dessin en non-régression |
| 4 · Trajectoires | 4/4 | Maintenir les parcours P1, aller-retour et publication en non-régression |
| A · Architecture initiale | 3/3 | Maintenir les tests de navigation à chaque livraison |
| S · Sécurité ajoutée | 2/4 | Qualifier Windows sur le poste témoin et la reprise sur un second poste |

**Produit · 16/16 jalons vérifiés, 4/4 lots entièrement clos.** Les compteurs A et S restent séparés. Chaque jalon compte une fois, quelle que soit sa charge. Ces nombres ne mesurent ni le temps consommé ni le temps restant.

**Jalon en cours · S3.** Les seize jalons produit sont vérifiés sur données fictives. La version n’est pas close : restent S3, S4 et les écarts du cahier des charges.

## Règles de lecture

- **Vérifié** signifie que le résultat défini est démontré sur le périmètre indiqué. **Partiel** indique un résultat déjà utilisable avec un écart connu. **À vérifier** signale une preuve manquante. Seul « Vérifié » compte.
- Un lot ferme quand tous ses jalons sont vérifiés. La clôture de la version exige aussi A et S et le traitement des écarts du cahier des charges. Une dérogation doit être explicite et tracée. [ET-04](../decisions/011-stockage-fichier-generalisation.md) conserve son statut de dérogation.
- [P0, P1 et P2](../recette-produit.md) sont des campagnes de recette. Une campagne réussie ne clôt pas toutes les exigences du produit. Le suivi R1 regroupe les résultats principaux et renvoie au cahier pour le détail de chaque exigence. Les mentions historiques « non fait » demandent une vérification sur le code actuel.
- Un défaut rouvrant un jalon fait baisser son compteur. Découper une tâche, ajouter des tests ou améliorer une performance ne crée aucun jalon. Aucune échéance ni estimation en jours n’est déduite des compteurs.

## Critères de fin R1

Les références aux tests backend renvoient au [projet de tests](../../backend/tests/AeTool.Tests). Les parcours renvoient aux [recettes Chromium](../../outils) sur données fictives. Les preuves ci-dessous proviennent des livraisons antérieures. Le pointage initial n’est pas une nouvelle exécution des suites.

| ID | Résultat attendu | État | Preuve disponible ou écart restant |
|---|---|---|---|
| 1a | Retrouver la même fiche après réimport Archi et CMDB, sans fusion silencieuse | Vérifié | [P0](../recette-produit.md#p0--une-seule-fiche-par-serveur), homonymes, identifiants, conflits et rejeu |
| 1b | Suivre une donnée du processus aux applications et au responsable, retrouver un contact depuis un service exposé | Vérifié | [Recette P1](../../outils/recette-p1.py), parcours métier et RSSI |
| 1c | Retrouver un filtre enregistré et exporter la sélection en CSV et Excel | Vérifié | [Recette Chromium](../../outils/recette-exports.py) sur Hydréane. Filtre JSON rouvert, 652 objets puis 30 résultats identiques en CSV et XLSX. EF-03 reste partielle pour le choix d’un attribut arbitraire. |
| 1d | Suivre la complétude et la fraîcheur par type et propriétaire | Vérifié | [Recette Chromium](../../outils/recette-qualite.py), [règles de calcul](../recette-produit.md#1d--répartir-les-fiches-à-revoir) et QualityCoverageTests. Dates absentes et futures isolées. |
| 2a | Réutiliser un profil de transcodage CMDB et arbitrer les conflits par champ avec provenance | Vérifié | 6f77d15 et 5f1a631, tests Tabular et Origins |
| 2b | Relier un concept générique à un groupe CMDB et préparer un CSV ponctuel par sélection ou projet | Vérifié | 2882465 et 2d3129f, tests Group et [export CSV](../../frontend/tests/cmdb-export.test.ts). Acceptation externe en S4 |
| 2c | Partir d’un objectif projet, comparer les options, impacts et dépendances et identifier la décision attendue | Vérifié | ProjectPageTests et parcours direction de P1 |
| 2d | Vérifier le cycle opérationnel CMDB et projets, synchronisation planifiée, API projet et avis d’architecture | Vérifié | Sur données fictives, périmètre fixé par le propriétaire le 28 décembre 2026. [Projets](../../outils/recette-2d-projets.py), [avis](../../outils/recette-avis.py), tests de la comparaison planifiée. Raccordement à la CMDB réelle jamais essayé, suivi avec les essais externes de S4 |
| 3a | Qualifier progressivement un modèle Archi, reprendre une session et réconcilier le retour XML | Vérifié | [Session Archi](../../outils/recette-session-archi.py), 0c02343 et 2fd26ac |
| 3b | Qualifier draw.io et BPMN, rapprocher formes, séquences et conditions au retour | Vérifié | [Qualification](../../outils/recette-qualification.py), 82f261d et 0ca218e |
| 3c | Paramétrer les types et leurs représentations, distinguer application, base, donnée et ports sur les vues concernées | Vérifié | [Type personnalisé de bout en bout](../../outils/recette-types.py) et [écoutes](../../outils/recette-ecoutes.py) rejoués sur Hydréane |
| 3d | Vérifier les opérations d’édition graphique et d’export d’image du cahier initial | Vérifié | [Composition, étape de scénario et exports](../../outils/recette-dessin.py), [disposition](../../outils/recette-disposition.py). EV-02 par équivalence, [040](../decisions/040-dessin-dans-l-outil.md). Ouverture dans Archi à essayer avec S4 |
| 4a | Comparer des étapes et variantes, remplacer un serveur et vérifier les applications et flux sans modifier l’existant | Vérifié | TrajectoryTests et P1, remplacement avec retrait dans la projection |
| 4b | Consigner une décision, la réexaminer et retrouver son historique | Vérifié | [Registre](../decisions/033-registre-des-decisions.md) et DecisionTests, concurrence et historique |
| 4c | Emporter uniquement le périmètre projet, modifier hors ligne puis rapporter les changements | Vérifié | [Aller-retour d’un scénario](../../outils/recette-aller-retour.py) hors ligne sur Hydréane, OfflineTests et [041](../decisions/041-aller-retour-projet.md) acceptée par le propriétaire le 29 décembre 2026. Données fictives seulement jusqu’à l’avis du RSSI |
| 4d | Examiner les écarts d’objets et de flux, valider le réalisé et publier dans l’existant avec historique | Vérifié | [Décider, constater, publier, annuler et réimporter](../../outils/recette-publication.py) sur Hydréane, StepPublishingTests et [042](../decisions/042-publication-du-realise.md), arbitrages du propriétaire le 29 décembre 2026. Données fictives seulement. Archi et CMDB réelles suivies en S4 |
| A1 | Maintenir les dépendances orientées vers le domaine et démontrer une commande via un port transactionnel | Vérifié | [Tests des dépendances](../../frontend/tests/architecture.test.ts) et commande ActDecision, 3d93575 |
| A2 | Appliquer les principes hexagonaux, Onion et DDD aux parcours engagés, isoler invariants, cas d’usage, stockage et HTTP | Vérifié | [Matrice des parcours et limites](../decisions/034-migration-modulaire.md#vérification-da2-sur-les-parcours-engagés). [Registre](../../backend/tests/AeTool.Tests/DecisionTests.cs), [trajectoires](../../backend/tests/AeTool.Tests/TrajectoryTests.cs) et [frontières](../../frontend/tests/architecture.test.ts). Compatibilité sans migration. |
| A3 | Uniformiser la navigation et les composants Angular réutilisables des parcours, vérifier la lisibilité à 1920 × 1080 | Vérifié | [Navigation](../../outils/recette-navigation.py) et [recette Chromium](../../outils/recette-a3.py) sur Hydréane à 1 920 × 1 080. Retour clavier sur projet, registre et portefeuille. Contrôle des repères visibles et du débordement horizontal sur sept vues. Profils lecteur, métier et publication statique simulés côté interface uniquement. |
| S1 | Protéger les fichiers internes, journal, annexes et sauvegardes et vérifier restauration et rotation sur données fictives | Vérifié | [Pilote local](../stockage-protege.md) et StorageTests sous Linux |
| S2 | Détecter la remise simultanée d’un ancien dossier et de son ancien trousseau | Vérifié | 0bf8c41 ferme l’outil jusqu’à une reprise sur la machine, sous Linux. Retour de toute la machine non détecté, limite acceptée et affichée. [043](../decisions/043-retour-a-un-ancien-etat.md) |
| S3 | Qualifier Windows sur le poste témoin et reprendre après rotation sur un second poste avec comptes et droits | Partiel | Banc Linux et reprise locale vérifiés. Windows, seuils et second poste à éprouver |
| S4 | Vérifier avec les outils tiers les échanges autorisés et l’absence de données hors périmètre | Partiel | Tests internes et ZIP contrôlés. Restent les essais réels prévus par [038](../decisions/038-confidentialite-poste.md) et l’arbitrage sur le rapport de fouille. S’y ajoutent le raccordement CMDB réel et l’ouverture dans Archi d’une vue composée |

## Gestion des changements

Depuis la racine, contrôler les critères et les compteurs avec `python3 outils/verifier-avancement.py` ou `py -3 outils/verifier-avancement.py` sous Windows.

R1 fixe les identifiants, intitulés et résultats attendus. Pour changer le périmètre, présenter l’écart, son motif et l’effet sur le décompte au responsable produit. Après son accord explicite seulement, archiver la référence précédente avec ses compteurs, puis créer une nouvelle référence avec la correspondance des anciens et nouveaux jalons. Les demandes nouvelles restent hors décompte en attendant cette décision. Les propositions P3 à P8 n’ont aucun statut de lot engagé. Les besoins déjà exprimés, notamment le terrain et l’architecture, restent visibles ci-dessus.

## Historique des points de contrôle

| Référence du code | Mouvement | Produit | Architecture | Sécurité |
|---|---|---|---|---|
| 4033b6b | R1 initiale, aucun nouveau lot créé | 9/16 | 1/3 | 1/4 |
| 0625d51 | A2 partiel · règle d’acte isolée, concurrence, droits et relecture vérifiés dans [DecisionTests](../../backend/tests/AeTool.Tests/DecisionTests.cs). 735/735 tests backend sous Linux, .NET 10 | 9/16 | 1/3 | 1/4 |
| 6f39123 | A2 partiel · consultation isolée, filtres combinés, compteurs, confidentialité et droits vérifiés. 737/737 tests backend et 255/255 tests interface sous Linux | 9/16 | 1/3 | 1/4 |
| a38028b | A2 partiel · fiche, historique, filiation, droits et rejeu du formulaire. 28/28 tests backend ciblés et 255/255 tests interface sous Linux | 9/16 | 1/3 | 1/4 |
| c9257b8 | A2 vérifié sur les parcours engagés. Suite générale 750/750 avant les dernières corrections de reprise et de refus de scénario. Sur le code final, 182/182 tests backend ciblés et 256/256 tests interface sous Linux. Périmètre produit inchangé. | 9/16 | 2/3 | 1/4 |
| 77ac902 | A3 vérifié. Compilation Angular et regroupement statique réussis, 259/259 tests interface sous Linux et deux parcours Chromium. | 9/16 | 3/3 | 1/4 |
| c1dbde9 | 1c vérifié. 261/261 tests interface, 58/58 tests backend ciblés sous Linux. Fichiers XLSX relus avec openpyxl, sans essai dans Excel bureautique. | 10/16 | 3/3 | 1/4 |
| 20b39e5 | 1d vérifié. 652 fiches réconciliées sur quatre regroupements dans Chromium, 263/263 tests interface et 63/63 tests backend ciblés sous Linux. | 11/16 | 3/3 | 1/4 |
| 73e5554 | 2d, 3c et 3d vérifiés, lots 2 et 3 clos. Intégration confiée par le propriétaire à l’équipe Claude, avec l’équivalence d’EV-02 et la clôture de 2d sur données fictives. 817/817 tests serveur, 275/275 tests interface sous Linux et recettes Chromium. Contre-vérification qualité et sécurité de 3d, corrections contrôlées par la coordination. | 14/16 | 3/3 | 1/4 |
| 0104990 | 4c construit et contre-vérifié, compteur inchangé. Extrait chiffré limité au scénario, retour trié ligne à ligne, existant intact. Avis urbaniste et sécurité avant code, contre-vérification qualité, corrections contrôlées par la coordination. Aucun brouillon atteint par un scénario proposé, journal retiré du résumé d’accueil. 824/824 tests serveur, 277/277 tests interface sous Linux et recettes Chromium. | 14/16 | 3/3 | 1/4 |
| 36996e6 | 4c vérifié. Le propriétaire accepte les champs modifiables, l’export par un contributeur, les 30 jours et l’exclusion des données réelles. Preuves du point précédent, aucun code changé. | 15/16 | 3/3 | 1/4 |
| dce0e14 | 4d vérifié, lot 4 clos. Décision du comité attestée, écarts d’objets et de flux, aperçu exact, publication, annulation, corrections à porter suivies jusqu’à l’import. Avis urbaniste et sécurité avant code, quatre passes de contre-vérification qualité, dernière favorable. 839/839 tests serveur, 279/279 tests interface sous Linux et recette Chromium. Recette humaine, Archi et CMDB réelles non faites. | 16/16 | 3/3 | 1/4 |
| c7543b9 | 4d relu après livraison, compteur inchangé. Architecte, sécurité et UX ont relu 4c et 4d, décisions 041 et 042 gardées, corrections intégrées. Deux passes de contre-vérification qualité, dernière favorable, trois retouches d’une ligne contrôlées ensuite par la coordination. 847/847 tests serveur, 279/279 tests interface sous Linux et recette Chromium. Recette humaine, Archi et CMDB réelles non faites. | 16/16 | 3/3 | 1/4 |
| 0bf8c41 | S2 vérifié. Cadrage urbaniste, sécurité et architecte, cinq choix du propriétaire. Première relecture refusée par la sécurité et la qualité, seconde favorable des deux. Dernières retouches mineures contrôlées par la coordination. 861/861 tests serveur, 279/279 tests interface sous Linux et recette Chromium avec arrêts brutaux. Windows et annuaire Microsoft réel non essayés. | 16/16 | 3/3 | 2/4 |
| 2949944 | S3 préparé, compteur inchangé. [Recette guidée](../recette-windows.md) pour deux postes Windows, relue deux fois par la sécurité et la qualité. Première version refusée, seconde favorable. Parcours complet sous Linux avec PowerShell 7.5 et exécutable portable, 861/861 tests serveur. Aucun essai sous Windows : S3 reste partiel. | 16/16 | 3/3 | 2/4 |
| `vibe/demo-scenarios-7a66c6` | Proposition R2 non ratifiée · jeu PRJ-FAC et [guide](../../exemples/hydreane/demo-scenarios.md) ajoutés, sans changer le moteur ni les exports. InterventionDataset 4/4, ciblé 130/130, construction complète 892/892 backend et 282/282 frontend sous Linux, .NET 10. A2 reste 5/8 ; aucune revue indépendante simulée. | 16/16 | 3/3 | 2/4 |
