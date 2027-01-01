# Travail en cours sur cette branche

État provisoire, réécrit à chaque livraison. La méthode pour le lire et le vérifier est dans [le guide de reprise](reprise.md). Le [suivi](avancement.md) reste la seule référence des jalons et des compteurs.

## Référence R2 · Démonstration des scénarios · `vibe/demo-scenarios-7a66c6`

**Direction produit ratifiée.** Le PO a explicitement accepté la création de R2 et l’archivage de R1, ainsi que les principes « consigner sans comité, publier après validation », « pack unique au Dossier » et « auteur et date obligatoires ». [La proposition](proposition-simplification-scenarios.md) et [la décision 045](decisions/045-pack-intervention-reference-r2.md) distinguent cet accord du cadrage architectural, encore en attente. Le jeu `trajectoires-prj-fac.json` ajoute à Hydréane un scénario PRJ-FAC proposé et une copie terrain fictive en brouillon : deux serveurs existants conservés, un troisième projeté, des adresses IP fictives et des ports distincts. [Le guide](../exemples/hydreane/demo-scenarios.md) donne le chargement et les résultats attendus.

**Preuves de la base `69dd1da`.** .NET 10 Release sans avertissement. Nouveau domaine `InterventionDataset` 4/4, ensemble ciblé 130/130, construction complète 892/892 backend, 282/282 frontend et 8/8 contrôles d’architecture sous Linux. Bundle initial 503,21 ko, avertissement inchangé de 3,21 ko ; `statique/app.js` 1 664 944 octets. La référence active est désormais **R2 0/4**, R2-A partiel ; R1 conserve son archive **16/16**. Architecture **3/3**, sécurité **2/4**, maintenance A2 **5/8**. Consommation de tokens indisponible.

**Livraison R2-A · `a719747`.** P3 à P6 distinguent désormais « non calculé », zéro calculé et résultat présent dans Architecture par jalon et Choix et calendrier. La reproduction initiale déclarait huit contrôles « Vérifié, sans point » sans scénario retenu ; le calcul P6 est maintenant suspendu tant que des étapes retenues ne sont pas projetées. Les exports sont nommés **Exporter en lecture seule (ZIP)** et **Constat hors ligne — champs limités**, avec leur contenu et leurs limites visibles.

**Preuves R2-A.** Construction complète sous Linux avec .NET 10.0.405 : 892/892 tests backend, 287/287 tests frontend, 8/8 contrôles d’architecture, compilation .NET 0 Warning(s) / 0 Error(s). Tests ciblés du modèle et du retour hors ligne 17/17. Bundle initial 503,21 ko, avertissement inchangé de 3,21 ko ; `statique/app.js` 1 668 204 octets. Quatre-vingt-dix-neuf liens relatifs des documents modifiés vérifiés. Compteur R2 inchangé à 0/4. Consommation de tokens indisponible.

**Limites et prochaine action.** R2-A ne change ni les règles métier, ni les statuts, ni les droits, ni les formats des exports. T1 reste une démonstration, pas un constat 4d ni une publication. La [recette utilisateur du guide](../exemples/hydreane/demo-scenarios.md#7-recette-utilisateur-r2-a-à-réaliser) reste à faire : R2-A demeure partiel et aucun jalon n’est clos. R2-B reste à prototyper avec l’UX. Aucune revue urbaniste, sécurité ou qualité indépendante n’a été simulée ; l’urbaniste seul puis la sécurité doivent être réellement consultés avant R2-C/D. A2-6 reste la première action de maintenance non vérifiée ; S3 et S4 restent ouverts.

## Lot technique de maintenance A2 · 5/8 actions vérifiées

Sur codex/architecture-pilote, [carte du code](carte-du-code.md) et [huit actions](maintenance.md) en `3aa1b27`. Action 2 en `0306ecd`. La modification des couches normalise les clés avant de vérifier unicité et références. Les refus 400 et 409 conservent le classement des couches et ne créent aucune trace de modification. Le contrôle porte sur PUT /api/metamodel/layers. La validation de l’import JSON est prévue à l’action 5.

**Preuves.** Compilation Release sans avertissement. 76/76 tests Metamodel, MetamodelApi, MetamodelInsight, AccessRules, Scope et Views. Après renforcement des assertions HTTP, 12/12 MetamodelApi rejoués. Six tests de frontières frontend réussis. Missions SOFIA maintenance et couches-a2 vérifiées. Consommation de tokens indisponible. Fichiers libérés.

**Action 3** en `9ef0c9c`. ActDecision orchestre la validation sous verrou via IDecisionTransaction. ArchitectureOpinion détermine si un avis peut être cité. Format inchangé. Après une panne d’écriture, vérifier la fiche rouverte car le journal séparé peut conserver une tentative de validation. Voir [exploitation §4](exploitation.md#4-journal).

**Preuves de l’action 3.** Release sans avertissement. 80/80 tests Registre, Avis, AccessRules, Scope et Construction. Après extension du test de panne, 39/39 Registre rejoués. 7/7 tests de frontières frontend. Mission SOFIA registre-maint vérifiée avec urbaniste, sécurité et qualité. Consommation de tokens indisponible. Fichiers libérés.

**Action 4** en `a7e2eb5`. ArchiMatching propose les candidats et valide les choix sans XML. Un lien ambigu bloque l’import. Une référence modifiée invalide la réponse. Le bilan groupé conserve le motif de blocage sans la revue d’identité, vérifié après relecture. Les anciennes copies restent à gérer et la revue individuelle expose toujours les références externes à l’administrateur.

**Preuves de l’action 4.** Release sans avertissement. 94/94 tests ciblés Import, ImportAll, ArchiPending, AccessRules, Scope et Export. 8/8 contrôles d’architecture. SOFIA identite-maint vérifiée avec urbaniste, sécurité et qualité. Consommation de tokens indisponible. Fichiers libérés.

**Action 5** en `e96ffd3`. L’édition et l’import partagent LayerRules. ImportMetamodel valide les copies des types conservés avant de remplacer le modèle. Les refus testés gardent le fichier, le journal et les types intacts après réouverture. Une sauvegarde préalable reste possible. Voir les [différences de format](decisions/034-migration-modulaire.md#cohérence-des-couches).

**Preuves de l’action 5.** Release sans avertissement. 112/112 tests Metamodel, MetamodelApi, MetamodelInsight, AccessRules, Scope, Views, Transcoding et Upgrade après correction de la migration interne V1 des propriétés seules. 8/8 contrôles d’architecture. SOFIA invariants-maint vérifiée avec urbaniste, sécurité et qualité. Consommation de tokens indisponible. Fichiers libérés.

**Suite.** Action 6 du [mandat de maintenance](maintenance.md). Exécuter `python3 outils/mission.py A2 --mode realisation`. Suivre le renommage et le retrait d’une étape partagée dans CreationPlan, vérifier les usages et les refus sans mutation. S3 et S4 restent ouverts.

## Lot technique S4 · Retour partiel Archi · 6e29494

Sur codex/architecture-pilote, import classique et groupé sans archivage des absents, remplacement du classement sur choix explicite. Voir [guide](prise-en-main.md) et [recette](recette-vues.md). SOFIA retour-s4 vérifiée avec urbaniste, sécurité et qualité. Fichiers libérés.

**Preuves.** Release sans avertissement. 171/171 tests ciblés Import, Export, ArchiPending, Composition, ImportAll, Scope, Layout, Drawio, ExampleDataset. Interface 280/280, compilation Angular avec dépassement de 3,21 ko du budget initial. Chromium Hydréane sur import classique, annulation et remplacement volontaire.

**Suite.** Qualifier les éditeurs tiers sur poste. Cas partiel après homonymie et via « Tout importer » vérifié dans `156648a` sur codex/architecture-pilote. [Recette](recette-vues.md) avec et sans dossiers, blocage avant décision, rattachement, déplacement de la forme au rejeu et contrôle du projet ITSM. Release sans avertissement, 15/15 tests ImportAll. Revue qualité SOFIA `rejeu-s4` vérifiée. Aucune modification du produit. Fichiers libérés. Les essais CMDB, le rapport de fouille et S3 sur Windows restent ouverts.

## S4 · Extraits Archi et draw.io · f47a933

Sur codex/architecture-pilote, 42/43 avant correction (classement Archi transmis), puis 93/93 sur les sept domaines de la [recette des vues](recette-vues.md). Compilation Release sans avertissement. SOFIA vues-s4 vérifiée, urbaniste, sécurité et qualité. Fichiers libérés.

**Suite.** Qualifier les deux éditeurs sur poste avec données fictives. Pour Archi, retour dans un référentiel vierge uniquement. Voir le correctif ci-dessus. S4 reste partiel, essais CMDB et arbitrage sur le rapport de fouille en attente. S3 reste à qualifier sur Windows.

**A2 · Pilote CSV terminé** sur codex/architecture-pilote, code `7d7cbb7`. [Bilan des trois actions](consolidation-a2.md). SOFIA `csv-deux` et `csv-trois` vérifiées. Release sans avertissement, 70/70 tests VueProjet et SourcesApi puis 31/31 VueProjet après renforcement de la seule assertion de contenu, 9/9 tests interface ciblés. Recette Chromium sur le frontend déjà construit, quatre objets Hydréane avec code et nom. Aucun essai CMDB réelle. Fichiers libérés.

## Reprise · S4, CSV CMDB après cbc5e60 · 2027-01-01

**Livré.** L’assistant présélectionne uniquement le code externe, avec le changement obligatoire en mode écarts. L’aperçu nomme le profil. Le téléchargement refuse une révision périmée, y compris après remplacement du secret. Une valeur multiple dans une colonne sélectionnée bloque la préparation, même hors des 20 lignes visibles. Les réponses des sources demandent au client de ne pas les conserver. La projection globale est refusée sur les trois routes CSV.

**Contrôles.** SOFIA `csv-s4` vérifiée avec urbaniste et sécurité. .NET 10 Release, 68 tests réussis sur VueProjet et SourcesApi avant le dernier ajustement HTTP, 280 tests d’interface et compilation Angular (503,21 ko pour 500 ko). Après ajustement de l’en-tête à l’envoi de la réponse, Chromium 1920 × 1080 a contrôlé les erreurs 401 et 400, puis les quatre lignes et les deux colonnes code et nom du projet ITSM Hydréane. Voir [recette CMDB](recette-cmdb.md) et [ADR 044](decisions/044-fiabilite.md).

**Suite.** Vérifier les échanges Archi et draw.io sur données fictives. Les essais externes CMDB et la validation RSSI du transfert restent nécessaires. Reprendre aussi S3 sur Windows comme indiqué ci-dessous. Aucun changement de périmètre ni de compteur. Fichiers libérés.

## Reprise · S3, contrôle des droits après 052a373

**Livré sur la branche Codex.** L’ouverture du [stockage protégé](stockage-protege.md) et les transferts contrôlent maintenant les permissions avant lecture du contenu. Aucun changement automatique des permissions. L’urbaniste a demandé le refus en cas de doute. La revue sécurité a conduit à contrôler aussi le temporaire du repère, le verrou et l’accès avant inventaire. Mission SOFIA `droits-s3` vérifiée, deux rôles.

**Preuves.** Compilation .NET 10 Release sans avertissement et 49/49 tests Storage et Continuite sous Linux. Test Unix de refus des dossiers accessibles à des tiers et du lien de verrou. Aucun essai Windows dans cette livraison. Les dossiers Unix auparavant ouverts en 755 devront être réservés au compte de l’outil.

**Suite.** Exécuter la [recette Windows](recette-windows.md) avec deux postes et vérifier le test « S3 Windows ». Inclure le refus des droits hérités d’un tiers et vérifier les fichiers nouvellement créés si les droits ne se propagent pas. Confirmer les exceptions système avec le RSSI, mesurer les temps et fixer les seuils avec l’exploitation. S3 reste partiel, S4 reste ouvert. Aucune modification du suivi R1. Fichiers libérés.

## Reprise · Audit d0057d1 corrigé sur la branche Codex

Le travail de Claude à d0057d1 est inclus. Aucun fichier réservé. Les points suivants sont des commits de reprise dans les lots existants. [Choix et limites dans la décision 044](decisions/044-fiabilite.md).

| Lot | Commit | Ce qui a été vérifié |
|---|---|---|
| 2 · 2d | 802cc11 | Changement d’URL sans changement de mappage, comparaison tardive, champ pivot des postes et redémarrage. Relire les anciens rapports. |
| 1 · 1c | 3bbc7b1 | Deux occurrences de la même propriété retrouvées sur la même fiche dans les cellules CSV et Excel avec `python3 outils/recette-valeurs.py`. |
| 4 · 4c et 4d | 3397f17 | Masquage des noms de projets dans le contenu déchiffré, distinction des rôles sur deux publications et date de réalisation au changement de jour à Paris. |
| S3 et S4 | 44a58b2 | Rapport du ZIP vérifié sous Linux. Verdict Windows modifié, non exécuté dans cette reprise. |
| 3 · 3d | 94532a7 | PNG et SVG sous Chromium avec `outils/recette-image.py`, attente allongée. Deux marqueurs privés absents et libellé visible présent. |

**Bilan après 94532a7.** Compilation .NET Release, Angular et regroupement statique réussis. Dépassement du budget Angular initial de 3,21 ko. 279/279 tests interface et 162/162 tests serveur ciblés. La suite serveur complète antérieure à ces modifications ne vaut pas validation de cette révision. Contrôle SOFIA de la mission fiabilite réussi pour les quatre rôles. La première revue sécurité interrompue a été reprise indépendamment.

**Rejouer les tests serveur ciblés** depuis la racine avec `dotnet run --project backend/tests/AeTool.Tests -c Release -- --domaine HorsLigne,Realise,Export,SourcesApi,ImportAll,Trajectory,Views,Composition,Registre`.

**Suite historique, avant création de R2.** R1 était alors à 16/16, quatre lots clos, architecture 3/3 et sécurité 2/4 ; ces résultats sont désormais archivés et la suite active est décrite en tête de page. Prochaine vérification S3 sur deux postes Windows. En S4 contrôler les destinataires, les rendus tiers et les échanges réels autorisés. Utiliser uniquement des données fictives en attendant l’avis du RSSI. À cette étape historique, l’ajout de matériels et de flux hors ligne restait une demande en note conformément à 041 ; la cible acceptée est maintenant suivie en R2-C/D. La lecture autonome via file:// n’a pas été validée ici.

## Reprise · S3 à essayer sur Windows

**S3** · Le propriétaire lance [la recette Windows](recette-windows.md) sur deux postes et transmet deux fichiers de résultat. Script `outils/recette-windows.ps1`, essayé seulement sous Linux avec PowerShell 7. S3 reste « Partiel » jusqu’aux résultats réels. Restent ensuite les seuils à fixer et la validation du contrôle des droits sur Windows.

## Reprise · S2 livré

**S2** · Un ancien dossier remis avec son ancien trousseau ferme l’outil. La reprise se fait sur la machine. Règles dans [043](decisions/043-retour-a-un-ancien-etat.md), marche à suivre dans [le guide du stockage protégé](stockage-protege.md).

**Preuve S2** · `python3 outils/recette-retour.py` et domaine de tests serveur `Continuite`.

**Complément S3** · Le contrôle du dossier de données a été ajouté après 052a373. La qualification Windows reste ouverte.

## Reprise · 4d livré

**4d** · Page d’un projet → scénario proposé → « Consigner la décision du comité », puis sur une étape « Constater et publier ». Règles dans [042](decisions/042-publication-du-realise.md). Le fichier passe au schéma 17, un ancien exécutable l’ouvre en lecture seule.

**Preuve** · `python3 outils/recette-publication.py` et domaine de tests serveur `Realise`.

**Relectures** · Architecte, sécurité et UX ont relu 4c et 4d après livraison. Corrections intégrées. Une écriture dont l’enregistrement échoue ne reste plus en mémoire.

**Relevés à traiter** · « Mise à jour attendue » peut disparaître trop tôt après une saisie manuelle sur un lien, jusqu’au prochain import. Une lecture REST dont le total annoncé égale la taille de page est crue complète. La décision du comité s’annule par l’API, sans bouton à l’écran. Après un refus de quitter, le sélecteur « SI regardé » garde l’étape choisie. Si la déconnexion acceptée échoue, la saisie n’est plus protégée. Un motif égal à un libellé composé par le serveur (« Chez l’éditeur ») bloque encore l’export Projet. Sur un gros référentiel (53 Mo), une publication bloque les autres écritures environ 4 secondes.

## Reprise · 3d livré

**Point du 28 décembre 2026 après `8b597dd`** · Pour préparer une revue, ouvrir Vues, régler le zoom puis choisir Réglages avancés → Exporter le cadrage en PNG hors édition. [Exemple fictif Hydréane](export-cadrage.png). Le fichier local contient le dessin cadré sans menus, légende ni infobulles. Il reste à protéger après téléchargement.

**Preuves** · Sur base fictive, Chromium à 1 920 × 1 080. [Disposition](../outils/recette-disposition.py) vérifie déplacement, redimensionnement, annulation, sauvegarde, rechargement et retour à l’origine. [Image](../outils/recette-image.py) compare une carte à deux zooms et vérifie dimensions, absence d’appel HTTP pendant l’export et échec de conversion sans téléchargement. Angular et regroupement statique réussis avec dépassement initial de 3,41 ko. 269 tests interface réussis. L’export en lecture restreinte et depuis le paquet autonome reste à vérifier.

**Composer une vue** · Vues → Nouvelle vue. Chercher un objet et l’ajouter ou le glisser, créer un objet absent, relier deux formes avec une relation permise par le métamodèle, ranger une forme dans une autre, aligner, annuler un déplacement. Un objet ou une relation créé ici rejoint le référentiel. Seules les vues créées dans l’outil se composent. Celles d’Archi et de draw.io gardent leur maître. [Capture](composer-vue.png)

**Étape de scénario** · La vue montre aussi les objets et relations que l’étape ajoute, sans les enregistrer dans la vue. Un objet ajouté sans lien avec le dessin n’y figure pas. [Capture](vue-etape.png)

**Exports** · Réglages avancés → PNG, SVG ou PDF A4 du cadrage, vérifiés aussi dans le paquet autonome au périmètre métier et pour un lecteur. Le PDF contient une image, son texte ne se sélectionne pas.

**Limites** · Par vue, 1 000 formes, 2 000 liens et 8 niveaux d’imbrication. Une vue renvoyée par Archi se modifie ensuite dans Archi, comme les objets (014 et 015). L’ouverture des exports dans Archi reste à vérifier.

**Preuve** · `python3 outils/recette-dessin.py` sous Chromium, données fictives, et domaine de tests serveur `Composition`.

**Clôture** · 2d, 3c et 3d vérifiés au [suivi](avancement.md) le 28 décembre 2026. EV-02 par équivalence ([040](decisions/040-dessin-dans-l-outil.md)). Prochain jalon 4c.

## Reprise · 3c vérifié

Base de cette reprise Codex `8aa5f9a`, dernier état Claude contrôlé `48639c2`.

**Parcours livré** · Administration → Métamodèle → Types d’objets. Créer un type, régler la forme et le pictogramme, enregistrer. « Créer un objet de ce type » ouvre le formulaire avec le type et son aperçu. « Voir les objets de ce type » ouvre le référentiel filtré. [Capture de la création](type-personnalise.png).

**Preuve** · Compilation Angular et statique réussie (avertissement initial de 3,41 ko), 269 tests unitaires. Sur base temporaire vide, Chromium a vérifié la forme et le pictogramme sur le formulaire, le pictogramme et le type en liste, puis le pictogramme en fiche. La recette Avis passe avec le même lanceur isolé.

**Diagramme** · Vues → Réglages avancés → Rendu → Selon le métamodèle. Les cartes utilisent le pictogramme, les couleurs et la forme fournis par le serveur. Les zones et gabarits ronds conservent leur fonction de regroupement ou de disque. Le choix du rendu ne modifie aucun objet. [Capture du flux fictif](rendu-personnalise.png).

**Preuve complémentaire** · Après la création du type, la recette importe un XML ArchiMate synthétique et requalifie un SystemSoftware via l’API. Chromium vérifie la forme hexagonale, le pictogramme, le port TCP 15432 saisi dans le XML, le retour au rendu lisible, la conservation du choix de couleurs Archi et le passage en ellipse avec couleur personnalisée après rechargement. Aucune valeur de port déduite par le produit.

**Preuve draw.io** · [Trois captures du même objet et procédure](representations.md). Le dessin lié conserve la forme et les couleurs dès l’import. Dans le rendu d’origine, changer la palette conserve la géométrie. Le rendu par type applique la forme individuelle, puis celle du type après réinitialisation. Un ancien dessin dont la forme a été perdue nécessite un réimport contrôlé.

**Contrôles** · `python3 outils/recette-types.py` et `python3 outils/recette-ecoutes.py --isole` réussis dans Chromium. Sur Hydréane, contrôles du flux TCP 1433, du récepteur et de sa saisie, des serveurs, des changements projet et du réglage. Compilation Release .NET 10 et 104/104 tests ciblés (Drawio, Editing, MetamodelApi, Views, Scope, Construction, Layout, Api). Compilation Angular, regroupement statique et 269/269 tests unitaires. Les suites serveur non concernées ne sont pas rejouées ici.


## Lot 2 · 2d vérifié sur données fictives

Constaté en simulation sur données fictives. Aucun raccordement réel.

| Sujet | État |
|---|---|
| Import, rejeu, modification et conflit entre sources par API | Fonctionne |
| Projets par le client générique, avec le type `projet` | [Recette automatisée](../outils/recette-2d-projets.py) sur API fictive, y compris après redémarrage |
| Lecture incomplète signalée, disparus dits non fiables | Livré, répétitions entre pages comprises. Page plafonnée traitée en bfc9a7a. Sans total ni lien reconnu, une page courte ne prouve plus la fin. Une ligne supprimée chez la source entre deux pages reste un faux disparu sans trace |
| « Tout importer » signale une source à vérifier | Livré |
| Réponse interrompue ou total mal formé, message clair | Livré |
| Application liée au rapport affiché, sinon 409 | Livré |
| Connexion directe aux sources, sans proxy (019, précision) | Livré, proxy Windows non essayé |
| Comparaison planifiée | Service, onglet Planification et accès depuis À traiter livrés en simulation |
| Avis d’architecture EF-24 | [API et règles de rendu](avis-architecture.md) ajoutées avec le schéma 16. Le registre de décisions et son import par « Tout importer » existent déjà. Écran, impression et liaison à la décision du comité vérifiés sur Hydréane. |

[Matrice par parcours](matrice-produit.md) · [Capture du dossier Hydréane](avis-hydreane.png)

La recette `python3 outils/recette-avis.py` a vérifié dans Chromium (1 920 × 1 080) trois comptes locaux distincts, un avis défavorable, une décision indépendante, sa date et son instance après rechargement, le PDF et l’export JSON. La recette crée une base fictive temporaire. Compilation Angular et regroupement statique réussis avec avertissement de taille initiale (503,41 ko pour un seuil de 500 ko). 269 tests unitaires de l’interface réussis. Aucun raccordement de production.

Avis d’architecture, étape serveur terminée. Compilation Release .NET 10 sous Linux sans avertissement. 126/126 tests ciblés réussis sur données fictives (Avis, Registre, Construction, AccessRules, Scope, OpenApi, Storage, Views). Contrôle SOFIA réussi pour urbaniste, développement et sécurité. Le pilote protégé requiert les [précautions de migration](stockage-protege.md).

Comparaison planifiée vérifiée sur Linux au commit e7c07d9. Compilation Release .NET 10, 145/145 tests ciblés (RestSourceClient, SourcesApi, Storage, ComparisonSchedule, AccessRules, OpenApi, Scope), 269/269 tests interface, compilation Angular et recette Chromium à 1920 × 1080 avec redémarrage. La suite serveur complète reste à rejouer après intégration.

Planification éteinte par défaut. Première échéance à J+1 ou J+7 après activation, un seul rattrapage, reprise des erreurs passagères le lendemain et suspension après trois échecs. Refus ou configuration invalide suspendent immédiatement le compte. L’état séparé suit le transfert et la rotation des clés. Le serveur actif vérifie les échéances chaque minute et traite une source à la fois (30 minutes, 200 Mio). Avec Bearer, faute d’identité vérifiable, la suspension est commune aux jetons de la même origine. Une lecture vide ou incomplète préserve le dernier rapport valable. Un rapport automatique expire après 90 jours sans confirmation. Les rapports manuels sont exclus de cette expiration. Seul un utilisateur applique les écarts.

Vérification antérieure sur Linux, code de Claude repris à `48639c2` et recette Codex `aa6bf02`. Suite serveur .NET 10 réussie (780/780), interface (269/269), compilation Angular et regroupement statique réussis. Contre-vérification indépendante du parcours projet avant ajout du redémarrage, puis vérification du redémarrage par la coordination.

## Preuve reproductible des projets par API

Depuis la racine, avec le SDK .NET 10 et Python 3.11 ou supérieur, exécuter sur un poste de test :

```sh
dotnet build backend/src/AeTool.Api -c Release
python3 outils/recette-2d-projets.py
```

La recette lance une API AE Tool temporaire et un service de projets fictif en boucle locale. Elle vérifie la comparaison sans écriture, la création, le rejeu sans doublon et le refus HTTP 409 d’un rapport remplacé. La liste et le dossier affichent le même identifiant et le statut attendu. Après redémarrage de l’API, le projet est conservé et la comparaison ne montre aucun écart. Aucun compte de production requis. Ce test ne couvre ni Planner ni Gouti.

Avec l’interface compilée, Playwright Python et Chromium installés, ajouter `--interface` à la commande Python pour vérifier l’activation au clavier, le retour depuis « À traiter » et la désactivation.

## Bilan du lot 2 et relais

Suite serveur complète sur la première compilation intégrée, avant ajout de l’instance et de la date à la restitution du comité et du dernier test CMDB. Les 805 tests ont réussi. Les contrôles ciblés ci-dessous couvrent les dernières modifications.

- Sur le code de l’écran final, 70/70 tests du registre, des avis, des droits, de la publication, de la construction et d’OpenAPI réussis. Les deux recettes Chromium ont été rejouées avec succès. Les 76/76 tests ciblés des sources incluent le cas « aucun écart », le cas vide et la panne HTTP 503. Le test supplémentaire ne modifie aucun comportement métier.
- Le serveur générique de test démontre le cycle du connecteur. La connexion à une CMDB réelle reste à vérifier sous contrôle de la DSI. Planner et Gouti restent après 2d selon 039. Ne communiquer ni clé ni extraction réelle dans le relais.

## Prochaine action

Dans l’historique R1, les seize jalons produit sont vérifiés ; la référence active R2 est à 0/4. S2 est livré. Restent S3 et S4, qui demandent un poste Windows et des échanges réels. Le raccordement réel à la CMDB attend une source autorisée et un compte en lecture seule fournis par la DSI.

## Fichiers réservés

Relais du 2026-12-28 sur `codex/architecture-pilote` après interruption de Claude. Dernier commit repris de `claude/funny-hopper-bqy9qr` : `48639c2`. Les fichiers de cette livraison sont libérés. Vérifier les deux branches et les éventuels travaux locaux avant de reprendre les travaux.

Réservations de 3d et 4d levées. Aucun fichier réservé.

Intégrateur : équipe Claude, branche `claude/funny-hopper-bqy9qr`, désignée par le propriétaire le 28 décembre 2026.

## Arbitrages historiques antérieurs à R2

1. Raccordement réel de l'outil de projet, après 2d : accès et authentification.
2. Le registre a une saisie depuis un avis. Le réexamen complet depuis l’interface reste à qualifier pour 4b.

Les arbitrages R2 sont consignés dans [la proposition](proposition-simplification-scenarios.md#7-arbitrages-du-po) et [la décision 045](decisions/045-pack-intervention-reference-r2.md).
