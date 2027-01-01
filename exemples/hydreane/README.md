# Jeu de démonstration : Hydréane

Hydréane est une **entreprise fictive** : opérateur public de l'eau potable et de l'assainissement de la vallée de
l'Arvenne (152 000 abonnés, 3 usines de production, 11 stations d'épuration, 2 450 km de réseaux, 420 salariés).
Ses sites, ses applications, ses personnes et ses chiffres sont inventés ; toute ressemblance avec une organisation
existante serait fortuite. Le jeu sert à essayer l'outil, à le montrer et à le tester avec des données réalistes, sans
rien anonymiser.

| Fichier | Contenu |
|---|---|
| `hydreane-referentiel.xml` | modèle Archi au format d'échange Open Group (ArchiMate 3.1) : 632 éléments, 1531 relations, 59 vues ; partages de fichiers, profils de poste, VM et grappes sous-typés par la propriété `asset.subtype` ; étapes des chaînes « Du raccordement à la facture » et « De l'incident à la remise en service », processus « Traitement d'une déclaration de travaux » en 5 phases et 13 étapes, avec tâches, acteurs, outils (services applicatifs), données produites et 5 ruptures déclarées (EV-13, d'après l'image de référence du PO) ; « Souscrire un abonnement », « Relever les compteurs », « Facturer les consommations » et « Recouvrer les impayés » (P7, lot 1), puis « Intervenir sur une fuite », « Organiser l'astreinte », « Planifier la maintenance préventive » et « Programmer le renouvellement des réseaux » (lot 2), « Produire et traiter l'eau », « Surveiller la qualité de l'eau », « Gérer une non-conformité sanitaire », « Déclarer l'autosurveillance » et « Traiter les eaux usées » (lot 3), « Passer un marché », « Payer les fournisseurs », « Établir la paie », « Délivrer les habilitations » et « Traiter une réclamation » (lot 4) : les 19 processus de tête, tous en étapes avec tâches, acteurs, outils, données et ruptures ; chaque rupture porte sa nature (`rupture.nature`), son outil de départ et d'arrivée, DICT Express hébergé chez son éditeur (EV-06) |
| `hydreane-catalogue-donnees-flux.xlsx` | catalogue des données et des flux : 23 applications, 18 objets de données, 87 attributs, 30 flux applicatifs, 11 flux techniques, 57 liens de traçabilité, listes de référence |
| `hydreane-cmdb-postes.csv` | export de la CMDB : 94 postes de travail (et deux autres équipements), avec site, entité, modèle et le code de leur profil de poste |
| `hydreane-referentiel-urbanisation.xlsx` | classeur d'urbanisation : 38 applications, 1 080 preuves de notation, formules recalculées |
| `trajectoires-prj-itsm.json` | scénarios S1 à S3 de PRJ-ITSM et dépendance à la migration de la messagerie |
| `trajectoires-prj-fac.json` | S0 à deux serveurs pour le dossier de terrain, S1 proposé et T1 fictif de PRJ-FAC, pour comparer les statuts et faire le cas deux → trois serveurs |
| `hydreane-facturation-saas.drawio` | dessin draw.io d'une équipe projet : la facturation en SaaS en formes ArchiMate (page 1) et un croquis de l'existant en formes ordinaires, page compressée (page 2) |
| `facturation-cible.drawio`, `facturation-cible-v2.drawio`, `infra-facturation-2027.drawio`, `releve-cible.drawio` | dessins « de collègue » pour la recette du rapprochement (EV-05) : formes ordinaires, noms approchés, aucun `ae.id` ; la v2 est une copie de la v1 renvoyée sous un autre nom ; le dessin 3 reprend la v1 comme gabarit |
| `Hydreane-methode-urbanisation.pptx` | présentation de la méthode de notation et des premiers résultats, chiffres tirés du classeur |

Pour recetter les scénarios pas à pas, avec les valeurs attendues dans chaque écran et les limites des exports, suivre la [démonstration guidée des scénarios et de l’intervention terrain](demo-scenarios.md).

## Charger le jeu

Sur une instance vide, **Tenir à jour › Imports et exports** :

1. importer `hydreane-referentiel.xml` ;
2. puis importer `hydreane-referentiel-urbanisation.xlsx`.

Résultat attendu : aucune anomalie, 38 applications enrichies par le classeur (aucune créée), 8 projets avec leurs
impacts.

Pour la vue d'un projet (décision 031), ajoutez dans **Sources de « Tout importer »** une ligne de nature
**« Trajectoires des projets »**, qui désigne `trajectoires-prj-itsm.json`, après le modèle Archi et le catalogue. Elle charge : les trois scénarios de PRJ-ITSM (S1 écarté, S2
retenu provisoire, S3 retenu cible) et la date de fin de « 2025-Migration de la messagerie », dont dépend le jalon J2.
Un second chargement remplace ces scénarios sans les doubler.

Le fichier `trajectoires-prj-fac.json` ajoute, pour PRJ-FAC, **S0** proposé avec exactement deux serveurs pour le dossier de terrain, **S1** proposé avec VM-FACT-02 et **T1** en brouillon avec VM-FACT-03. Il se charge après le modèle Archi avec la même nature « Trajectoires des projets » et ne remplace pas les scénarios de PRJ-ITSM. Ces cas ne valent ni constat 4d ni publication ; le [guide](demo-scenarios.md) détaille le parcours deux → trois serveurs et les résultats attendus.

Pour le registre des décisions (décision 033), ajoutez une ligne de nature **« Décisions d'architecture »**, qui désigne
`decisions-hydreane.json`, après le modèle Archi. Elle charge sept décisions, dans les cinq statuts : la supervision
industrielle authentifiée temporairement sur l'Annuaire central (sans pilote), les courriels du Centre de services IT par
le relais interne (liée à PRJ-ITSM, date de revue passée), « FINEO fait foi pour le Référentiel fournisseurs »
(rapportée, à confirmer), une décision remplacée avec son successeur, une piste et une annulée. Un second chargement
remplace ces décisions sans les doubler.

Ensuite, **Tenir à jour › Importer un dessin** avec `hydreane-facturation-saas.drawio` : 12 formes et liens
rattachés au référentiel, une application et quatre flux à créer, trois formes gardées comme dessin. Le modèle s'ouvre aussi dans Archi (Fichier › Importer › Modèle au format d'échange Open Group).

## Ce que le jeu couvre

| Couche | Contenu |
|---|---|
| Stratégie | 73 capacités sur 3 niveaux, nature (`capacite.nature` : cœur, support, pilotage) sur les 9 de premier niveau, 4 chaînes de valeur, moteurs, objectifs et principes |
| Métier | 19 processus, acteurs, rôles, services et événements, 25 objets métier |
| Fonctionnelle | plan d'occupation des sols : 5 zones, leurs quartiers et blocs fonctionnels |
| Applicative | 59 applications, services et interfaces, 81 flux portant protocole et chiffrement ; GEST-DROITS et ses documents (un dossier sur SharePoint visible dans les vues exportées, une procédure interne, des notes sur un partage), SSO interne et annuaire central marqués « annuaire », protocoles d'authentification vers l'annuaire, 4 scripts qui écrivent dans l'annuaire (2 sans responsable), 2 applications d'origine « développement métier » (1 sans responsable) ; 8 points d'accès (EV-20, A11) : DICT Express sur internet pour les usagers et en interne pour l'administration (vérifié il y a plus d'un an), messagerie sur internet, portail fournisseurs sur internet en HTTP seul, MAINTEO (GMAO) publiée dans l'accès privé, PAIE RH à publier, FINEO non concernée, l'intranet non renseigné ; la solution d'accès privé est une valeur du jeu, à déclarer dans le métamodèle si on veut la liste ; départs de référent (`referent.depart`) : GEST-DROITS et Talents dans les 6 mois, MAINTEO plus tard ; SIG-HISTORIQUE arrêtée (« Retired ») mais encore servie par VM-SIG-01 ; fins de support (`fin-support`, EV-22) : SRV-SCADA-01 hors support (HYDROVISION, critique), Windows Server 2012 R2 hors support (GEST-DROITS), VM-FACT-01 dans 12 mois, VM-SIG-01 en 2030 ; deux relations portent leur code catalogue (FA-009, FA-018), sinon elles seraient à égalité |
| Données | objets de données et référentiel maître de chaque donnée |
| Technique | nœuds, logiciels, réseaux avec VLAN, sites, chemins et artefacts |
| Industrielle | usines, stations, équipements d'exploitation, matières et réseaux d'eau |
| Transformation | 7 projets (télérelève, portail abonnés, facturation en SaaS, segmentation industrielle, GMAO, données, messagerie), chacun avec ses vues existant et cible |

Situations volontairement présentes pour exercer l'outil : 14 applications du modèle absentes du classeur (dont HYDROVISION assainissement), une
application retirée et une à l'usage arrêté, deux notations incomplètes, neuf décisions « À instruire » dont ONDINE
(facturation, déclencheur rouge sur C1), des décisions retenues en comité qui s'écartent de la décision calculée.

### Le catalogue des données et des flux

Après le modèle Archi, **Tenir à jour › Importer le catalogue** avec `hydreane-catalogue-donnees-flux.xlsx` : les 23
applications et 10 objets de données sont rapprochés par leur nom. Lier DO-003 « Factures abonnés » à « Factures émises »
(proposé comme nom proche), le reste peut être créé. Puis, sur une source « Fichier » de la CMDB, onglet **Postes de
travail** : champ pivot « Profil de poste », site « Site », entité « Entité », modèle « Modèle », lignes dont « Catégorie »
vaut « Poste de travail », et `hydreane-cmdb-postes.csv`. Le parcours de « Factures émises » répond alors à la question
« où sont mes factures » : ONDINE et VM-FACT-01 (base Oracle), le portail sur VM-WEB-01, le bus sur VM-ECH-01 en transit, le
duplicata PDF sur le partage Clientèle, 27 postes du profil PC bureautique Direction clientèle.

Situations laissées exprès : « Partage Exploitation », nœud nommé « Partage… » sans sous-type, à reclasser ; le profil
« PC métier exploitation » sans code (l'outil lui attribue PP-004) ; dans le catalogue, une sensibilité tirée d'un autre
vocabulaire que la liste de référence, des chaînes techniques qui n'atteignent pas l'application cible (FA-028 vers
l'archivage), un destinataire « EXTERNE » hors de l'onglet Applications, des consommateurs qui ne sont pas des
applications ; dans la CMDB, des postes sans profil, trois avec un code inconnu et deux qui portent le nom du profil au
lieu de son code.

Le test `ExampleDatasetTests` importe ce jeu à chaque exécution des tests et vérifie qu'il reste cohérent.

### Les dessins « de collègue » (recette d'EV-05)

Contenu métier : `note-dessins-collegues-hydreane-haussman` (instance de l'équipe). **Base de départ** : modèle Archi,
classeur et catalogue chargés, **sans** `hydreane-facturation-saas.drawio`, sinon « Facturation SaaS » existe déjà.

- `facturation-cible.drawio`, par le chef de projet « Facturation en SaaS » : une page « Facturation cible », 12 formes
  (dont un rectangle grisé « Ondine (à décommissionner) », « Bus + ETL » qui désigne deux applications, un cylindre
  « Oracle factu », un fichier « Suivi relances (Excel) » et une note) et 9 flèches, dont une sans libellé. Aucune flèche
  entre CRM et Ondine, alors que le référentiel relie CRM Usagers à ONDINE : c'est un lien manquant attendu.
- `facturation-cible-v2.drawio`, trois semaines plus tard : **copie** de la v1, donc même identifiant de page et mêmes
  identifiants de formes, sous un autre nom de fichier. « Portail » devient « Mon Espace Eau (portail) » ; « Archivage »
  (avec sa flèche « factures PDF ») et « Coffre-fort abonnés » sont ajoutés ; « Suivi relances (Excel) » et sa flèche
  disparaissent. À l'import, la question « même dessin ? » doit se poser, et la bonne réponse est oui.
- `releve-cible.drawio` (dessin 3, `note-ev05-proprietes-dessin3-haussman` §4), par le chef de projet « Télérelève
  généralisée » : la v1 **prise comme gabarit**, donc même identifiant de page et mêmes identifiants de formes, mais
  autre contenu. Page « Relève cible » : la plupart des formes sont renommées (« Concentrateurs radio », « Entrepôt de
  données »…), quatre sont effacées, « Prévisions de consommation » est ajoutée ; trois flèches gardées sont
  reconnectées (« index », « index journaliers », « alertes de fuite »), cinq effacées, une ajoutée. Seuls Portail,
  Bus + ETL, Capta et la flèche sans libellé sont repris tels quels (4 éléments sur 21) : la question « même dessin ? »
  doit se poser, préréglée sur « non, autre dessin ».
- `infra-facturation-2027.drawio`, par l'équipe infrastructure : autre fichier, autre identifiant de page, une page
  « Hébergement facturation », 5 formes et 3 flèches. « Portail » doit être rapproché de Mon Espace Eau grâce au nom
  retenu au dessin 1.

Ce que la version 0.15 fait aujourd'hui de ces dessins (avant EV-05) : seuls les noms identiques à la casse près sont
rattachés (Capta, Ondine, VM-FACT-01) ; toutes les autres formes restent du dessin, sans proposition. Le résultat attendu
de chaque forme, critère par critère, est dans la note de Haussman.

### Les vues en couloirs (EV-13, P7)

Les 19 processus de tête sont découpés en étapes (89 étapes hors DICT, 13 pour le DICT) et chacun donne sa vue en couloirs : étapes et tâches, acteurs (ou « Système
(exécution automatique) »), outils désignés par leur fonction, données produites, ruptures potentielles. Le mot d'une case est le nom
de la relation entre l'étape et l'objet (« Agent de ligne », « Facture envoyée ») ; l'objet garde son nom.

Le DICT reprend mot à mot le contenu de l'image du PO (01/12) : son nom, « Traitement d'une déclaration de travaux », les
phases avec « & », et **l'étape 4, « Pré-analyse automatique », sans acteur** : sa case Acteurs est vide, et le contrôle
de la vue le signale. C'est la seule case vide du jeu, laissée exprès. Les étapes 2, 3 et 10 sont déclarées automatiques
(`processus.automatique = oui`) et portent le mot de l'image (`processus.automatique.libelle`) : « Traitements
automatiques » pour les étapes 2 et 3, « Système (exécution automatique) » pour l'étape 10, qui est aussi le mot par
défaut.

**Nature d'une rupture** (`rupture.nature`), selon que l'information passe d'une étape à l'autre, et comment :

| Nature | L'information… |
|---|---|
| ressaisie | passe, mais à la main |
| changement d'outil | ne passe pas |
| changement de main | passe entre personnes, hors outil |
| contournement | sort dans un tableur ou sur papier, faute de fonction |

**Deux instances qui tombent séparément sont deux applications** (règle de Colbert) : HYDROVISION supervise l'eau
potable (usines, réservoirs, stations de pompage) ; « HYDROVISION assainissement », hébergée sur les automates de la
station de Valrive, sert les étapes de « Traiter les eaux usées ». L'impact d'un automate d'usine n'atteint donc pas la
station d'épuration.


## Démonstration guidée du changement d’outil de support

Importer le modèle Archi, le catalogue puis les trajectoires du projet comme indiqué plus haut.
Depuis **Accueil → Projets**, ouvrir **2027-Outil de gestion des services IT en SaaS**.
Les quatre applications sont à vérifier. Les dix tickets sont un objectif de test. Aucune recette n’est présumée réussie.

| Acteur | Question en réunion | Parcours |
|---|---|---|
| Agence | Vais-je recevoir le numéro de mon incident ? | Objectif et impacts → Accueil des agences → retour au projet |
| Équipe applicative | Quelles applications tester ? | Objectif et impacts → Centre de services IT → Analyse d’impact |
| Chef de projet | Que faut-il préparer pour le 1er mars 2027 ? | Choix et calendrier → Support → protocole des dix tickets |
| RSSI | Qui peut envoyer des confirmations en notre nom ? | Choix et calendrier → RSSI → exigence de contrôle des expéditeurs |
| Exploitation | Comment revenir en arrière en septembre ? | Choix et calendrier → Exploitation → test de repli |
| Direction | Quelles preuves demander avant le feu vert ? | Choix et calendrier → DSI → conditions de mise en service |
| Architecte | Que se passe-t-il si la migration prend du retard ? | Choix et calendrier → Projets à coordonner → Migration de la messagerie |

La vue métier restreinte ne donne pas accès aux scénarios. Le profil de questions choisi sur l’accueil ne modifie aucun droit.

## Vérifier les flux et les écoutes

Dans **Flux → Entre applications**, filtrer sur « Base FINEO ». Ouvrir le récepteur pour retrouver l’écoute TCP 1433 sur sa fiche. Dans **Flux → Entre serveurs**, retrouver la relation déclarée de VM-FACT-01 vers VM-FIN-01. Les deux relations sont documentées séparément. La présence d’une écoute sur Base FINEO ne prouve pas qu’un accès est autorisé.

Pour actualiser un exemple déjà chargé, réimporter le modèle XML dans une copie de travail et examiner les écarts avant validation.

Le flux applicatif et le flux entre machines déclarent chacun leur port de destination sur la relation. Ouvrir le parcours de Base FINEO pour retrouver TCP 1433 sur la flèche. La colonne des écoutes reste indépendante du port du flux.

## Qualifier un dessin de facturation

Ouvrir `qualification.drawio` après chargement du référentiel Hydréane. Dans le couloir **Comptabilité**, suivre **Vérifier la facture** jusqu’à **Conforme ?**. La branche **Oui** mène à l’envoi. La branche **Non** passe par la correction avant une nouvelle vérification.

- Examiner les deux propriétés du rectangle **VM-FACT-01** (`environnement=PRD` et `categorie=VM`). Comparer la proposition de type avec la fiche existante avant de décider du rattachement.
- Pour **LIB-PDF**, comparer le composant applicatif ArchiMate avec la propriété `nature=bibliothèque`. Un profil adapté peut proposer le type Bibliothèque.
- Laisser **Édition** en attente faute d’indice et conserver la légende dans le dessin seul.

Dans **Importer un dessin → Qualifier par règles**, charger le profil `qualification.json`. Le profil utilise les types du métamodèle initial. Il propose Serveur pour les deux rectangles de production portant la catégorie VM. **VM-FACT-ARCHIVE** permet de préparer une création. **VM-FACT-01** a déjà une fiche dans le jeu initial. Le profil propose aussi Processus pour la tâche de vérification du couloir Comptabilité. Ne retenir cette dernière proposition que si ce niveau de détail doit figurer au référentiel.

Dans **Administration → Imports → Préqualifier un modèle Archi**, choisir `hydreane-referentiel.xml` puis le même profil. Retenir la proposition Base de données pour **Base FINEO**, télécharger la copie XML, la recharger et masquer les types déjà marqués. L’import complet du modèle reste une opération séparée.

## Groupe dynamique « PC bureautiques DRH »

Ce parcours utilise les fiches individuelles de `hydreane-groupes.csv`. Les six lignes ne portent aucun code de groupe. Le fichier de comptage agrégé `hydreane-cmdb-postes.csv` reste indépendant.

1. Dans les sources, créer un profil fichier « Parc ». Choisir **Code matériel** comme identifiant stable et **Nom** comme libellé. Associer la catégorie **Poste de travail** au type **Équipement informatique**.
2. Associer les colonnes Direction, Usage et Statut à trois propriétés du référentiel, par exemple `parc.direction`, `parc.usage` et `parc.statut`. Comparer puis valider la création des six fiches dans un référentiel de démonstration.
3. Ouvrir la fiche qui représente le groupe, importée depuis Archi ou créée localement. Choisir **Groupe dynamique** puis **Configurer le groupe**. Retenir le type des membres, puis **Tous les critères** avec Direction égale à DRH, Usage égal à Bureautique et Statut égal à En service.
4. Simuler. Sur ces six fiches, PC-RH-101 et PC-RH-106 correspondent. PC-RH-103 reste à qualifier car son usage manque. PC-RH-105 est réformé. Enregistrer puis ouvrir une fiche membre et revenir au groupe.
5. Pour vérifier le recalcul, remplacer DRH par DAF pour HYD-101 dans une copie du CSV. Synchroniser les fiches liées avec le même profil, puis rouvrir le groupe. Seul PC-RH-106 correspond encore.

Une exception manuelle s'applique aux objets actifs du type choisi. Un groupe ne contient aucun autre groupe. Une fiche peut appartenir à plusieurs groupes. Les liens dessinés sur le groupe restent portés par ce dernier. L'appartenance ne prouve ni l'autorisation ni l'observation d'un flux réseau.

## Arbitrer une direction entre deux sources

Après avoir créé les six postes du parcours précédent, importer `hydreane-affectations.csv` avec un second profil fichier « Inventaire des affectations ». Utiliser **Code inventaire** comme identifiant, **Poste** comme nom et **Famille** comme catégorie. Associer la catégorie complète à **Équipement informatique** et la colonne **Direction utilisatrice** à la même propriété `parc.direction` que le premier profil. Vérifier les deux rapprochements proposés avant de les appliquer.

Sur la fiche PC-RH-101, ouvrir **Origine des valeurs** avec un compte administrateur du référentiel complet. Déplier **Direction**. Le parc (HYD-101) fournit DRH, l’inventaire (INV-401) DAF. La valeur DRH reste en place tant que les deux sources actives divergent en mode automatique.

- Choisir l’inventaire applique DAF immédiatement et fait sortir le poste du groupe bureautique DRH à la prochaine lecture.
- Geler la valeur locale conserve la valeur de la fiche face aux synchronisations CMDB. Une édition manuelle reste possible.
- Revenir en mode automatique conserve la valeur courante jusqu’à la prochaine synchronisation. Une colonne présente mais vide peut effacer une propriété. Pour le nom, le paramètre de maîtrise du profil continue de s’appliquer.

Le panneau conserve la dernière observation de chaque profil par champ, avec la catégorie et la version du mappage. La date indique le dernier changement d’observation. Les imports précédant cette fonctionnalité ne sont pas reconstitués. Une nouvelle synchronisation est nécessaire. Le journal de la fiche conserve les modifications de valeur et les arbitrages.

## Simuler des catégories et des conversions CMDB

Dans **Administration → Sources**, ouvrir un profil fichier puis son onglet **Correspondances**. Charger un aperçu de `hydreane-transcodage.csv`. Les cinq lignes sont fictives.

1. Choisir **Code** pour l’identifiant, **Nom** pour le libellé et **Catégorie** pour la nature.
2. Associer `Informatique/Postes` à **Équipement informatique** et `Informatique/Serveurs` à **Serveur** en cochant **Descendants** pour les deux. Une correspondance exacte est prioritaire, puis la branche la plus précise. Le séparateur est `/`. Une règle sur `Postes` ne couvre pas `Postes mobiles`.
3. Reprendre **Affectation** dans `parc.direction`. Choisir le dernier segment du chemin et traduire « Ressources humaines » en « DRH » et « Finances » en « DAF ».
4. Reprendre **État** dans `parc.statut`. Choisir les majuscules et traduire « ACTIF » en « En service ». Une valeur sans traduction garde le résultat de la transformation, par exemple « STOCK ».
5. Cliquer sur **Simuler les correspondances**. Vérifier les trois équipements et les deux serveurs. La simulation utilise au plus cinq lignes, sans écrire dans le référentiel. Enregistrer puis lancer le rapprochement complet et vérifier les propositions avant de les appliquer.
6. Sur un autre profil, choisir **Lister les autres profils** puis **Copier dans le brouillon**. Seules les correspondances sont reprises. Les réglages de connexion, les secrets et la maîtrise du nom restent propres au profil cible.

Une conversion s’applique à la comparaison, à la création et à la synchronisation. **Origine des valeurs** permet de comparer la valeur brute et le résultat. Un changement de mappage impose un nouveau rapprochement avant application.

### Préparer un changement en CMDB

Après import des trajectoires de PRJ-ITSM, ouvrir la fiche du projet en tant qu’administrateur, sur l’existant et sans restriction de périmètre. Sélectionner **Exporter un CSV pour la CMDB** puis un profil défini dans **Sources externes**. Pour un essai, un profil fichier avec les colonnes Code et Nom suffit.

1. Comparer **Projet · existant** et **Projet · cible** au jalon J2 de S3. Le VPN apparaît dans la cible.
2. Choisir **Projet · écarts** au même jalon et conserver le nom. L’aperçu indique le VPN site à site ajouté et le Centre de services IT modifié depuis l’existant. Les changements de relations sont exclus.
3. Vérifier les champs vides avant de télécharger. Un code absent signifie que le profil ne fournit aucun identifiant lié à cet objet. Les propriétés utilisent les valeurs consolidées sans inversion des transformations d’import.

Pour préparer un lot indépendant d’un projet, ouvrir le même assistant dans **Sources externes** et choisir **Sélection d’objets**. Le téléchargement est journalisé. L’import du fichier dans la CMDB reste une opération séparée.
