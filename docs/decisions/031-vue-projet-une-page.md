# 031 — La vue d'un projet sur une page : scénarios, trajectoire, impacts, points d'attention

**État : Acceptée** (ratifiée par le PO le 10/12/2026, avec la cartographie par couche du §5). Demande du PO : `shared/features/feature-vue-projet-une-page.md`, précision du PO du
10/12 comprise). C'est le premier livrable du point de vue **Projet** de la 029. Il se fait après le lot 3 de la 029 et
avant la 030. Le métamodèle reste configurable (029 §4).

## Contexte

- Une seule page sert le chef de projet et l'architecte. Elle tient sur une A3 paysage. Elle s'ouvre en aperçu et sort
  en export.
- Elle montre la couche technique, donc son export est en **diffusion restreinte** (029 §6 point 6).
- `main` porte déjà les trajectoires (`Trajectories.cs`) :
  - un projet a des **scénarios**, avec un statut (`Brouillon` à `Réalisé`, dont `Retenu` et `Écarté`) ;
  - un scénario a des **étapes datées** : ce sont les jalons ;
  - une étape porte des **changements** (ajout, retrait, modification, remplacement), sur un objet ou une relation ;
  - un scénario peut partir d'une étape d'un autre scénario (variante) ;
  - les objets envisagés n'existent que dans le scénario ;
  - `Projection.Build` calcule le SI à une étape, avec ses marques ajouté, modifié et retiré.

## Décision

### 1. Verdict et motif d'un scénario

- **Le verdict reste le statut existant** : `Écarté` ou `Retenu`. On ajoute **un seul champ**, `Motif` (une ligne),
  au scénario.
- **« Provisoire » et « cible » se déduisent, ils ne se saisissent pas.** Un scénario retenu dont une variante retenue
  part d'une de ses étapes est **retenu provisoire** jusqu'à cette étape. Un scénario retenu sans variante retenue est
  **retenu cible**. Une donnée saisie deux fois finirait par se contredire.
- Le cas PRJ-ITSM, selon la règle du PO du 10/12 : **si un objet existe déjà, on le réutilise**, sans doublon.
  - **L'ITSM n'est pas une nouvelle application.** C'est « Centre de services IT », **modifiée** (`~`) à J1 :
    nouvel éditeur et nouveau contrat ; elle est déjà en `SaaS` (voir Précisions, point 6).
  - **S1** est écarté, avec son motif. Son étape J1 porte la même modification, plus l'envoi vers le SMTPS mutualisé
    de l'éditeur.
  - **S2** est retenu. Son étape J1 porte :
    - la modification de Centre de services IT ;
    - la création du VPN ;
    - les trois flux de référentiel. Un flux **qui existe déjà** est réutilisé et seulement associé au VPN (`~`), sans
      être recréé. C'est le cas de Annuaire central ↔ Centre de services IT, présent dans Hydréane ;
    - la création de l'envoi par le relais interne (existant), à travers le VPN.
  - **Pas de jalon « fin de l'hébergement interne »** : Hydréane ne porte aucun hébergement pour Centre de services IT
    (relevé du 10/12, décision de Haussman).
  - **Le relais de messagerie interne est un existant** du jeu (messagerie actuelle). Le projet ne le crée pas, et son
    retrait relève de « 2025-Migration de la messagerie », pas de PRJ-ITSM.
  - **S3** est retenu. C'est une **variante qui part de S2**. Son étape J2 retire l'envoi par le relais et crée l'envoi
    vers la Messagerie collaborative. **Le `−` de la page est ce flux d'envoi par le relais, retiré à J2.**
  - S2 est donc « retenu provisoire, jusqu'à J2 », et S3 « retenu cible ». La frise (P3) se lit directement : S2 de J1
    à J2, puis S3.
  - La page montre ainsi des `+` (VPN, flux nouveaux), des `~` (Centre de services IT, flux existant associé au VPN) et
    un `−` (l'envoi par le relais à J2).

### 2. Changement rattaché à un scénario et à un jalon

- C'est déjà le modèle : un changement appartient à une étape, qui appartient à un scénario.
- **Ajout** : un jalon peut dépendre de l'étape d'un autre projet. On ajoute `TrajectoryStep.Apres` (un scénario et
  une étape). J2 est « après la fin de 2025-Migration de la messagerie ». Sa date se lit alors sur l'autre projet,
  et la frise l'écrit ainsi.
- Si la date dont dépend un jalon tombe avant un jalon antérieur du même scénario, un constat le signale, sans
  recaler les dates. C'est le cas que la feature redoute pour J1.
- La liste des changements (P5) donne, pour chacun : objet, action, jalon, scénario. Elle couvre les scénarios retenus
  seulement. Les changements de S1 n'apparaissent que dans P2.

### 3. Le VPN et le relais

| Objet | Modélisation | Pourquoi |
|---|---|---|
| **VPN site à site** | Type `chemin` (Path d'ArchiMate), couche technique, envisagé dans S2 à J1 | C'est un chemin de communication entre deux sites, pas une application. Il est d'infrastructure, absent du « métier » |
| **Le flux passe par le VPN** | **Association du flux vers le chemin** (une relation qui vise une relation, permise par ArchiMate et déjà lue par `ReadScope`), libellée « passe par » | C'est natif dans Archi, et un flux peut passer par plusieurs chemins |
| **Relais de messagerie interne** | **Application** (« Relais de messagerie interne »), existante, à créer dans Hydréane s'il n'y est pas | L'envoi est un flux d'application à application, comme vers la Messagerie collaborative dans S3. Un nœud obligerait à faire passer un flux entre couches |
| **ITSM en SaaS** | « Centre de services IT », existante, déjà en `SaaS` (`asset.origin`), modifiée à J1 : éditeur et contrat | C'est elle qui fait de ses flux avec l'interne des traversées de frontière |

**Manque sur `main`** : un changement « ajout de relation » ne peut viser qu'un objet. Il faut qu'il puisse viser une
relation ajoutée **par le même scénario** (le flux d'envoi, puis son passage par le VPN). `PlannedRelation` reçoit donc
une extrémité de nature relation, et `Projection` résout ces extrémités dans l'ordre.

### 4. Points d'attention calculés (P6)

Ils sont calculés sur le SI **projeté à chaque jalon**, pour les objets touchés par le projet et leurs voisins
immédiats. Rien n'y est saisi.

| Code | Règle | Attendu sur PRJ-ITSM |
|---|---|---|
| A1 | Un flux associé à un `chemin` le traverse. On compte les flux par chemin et par jalon | VPN : 4 flux à J1, 3 à J2 |
| A2 | Un flux entre une application `SaaS` ou externe et une application interne, **sans chemin**, traverse internet | À J2, l'envoi vers la Messagerie collaborative (SaaS) : SMTPS par internet. Dès J1, **le flux existant avec « Supervision informatique »**, que le cas ne fait pas passer par le VPN. C'est un vrai constat pour l'architecte : à associer au VPN ou à justifier |
| A3 | Un chemin qui ne porte plus aucun flux après un jalon : « à retirer ? » | Rien : le VPN garde 3 flux. C'est le point que le PO veut voir |
| A4 | Un flux qui porte une donnée personnelle : association flux → donnée, avec `Données personnelles` = Oui (catalogue) | Export des collaborateurs, liste des entités RH |
| A5 | Une application ou un hébergement retirés qui ont encore des flux ou des applications hébergées actifs au même jalon | Rien attendu sur PRJ-ITSM : le projet ne retire ni application ni hébergement. La règle reste pour les autres projets |
| **Écarts aux principes** (architecte) | | |
| E1 | Flux qui porte une donnée **sans maître** (EV-23, `DataMasters`) | Selon le catalogue |
| E2 | Application **sans échéance de socle** (025) | ITSM en SaaS : pas de socle à nous. La règle ne s'applique pas à une application `SaaS`, sans quoi elle signalerait à tort |
| E3 | **Exposition internet sans accès privé décidé** (023, `acces-prive` vide) | Selon les points d'accès de l'ITSM |

E1 à E3 réutilisent les contrôles existants (qualité, 023, 025, EV-23), appliqués au SI projeté et limités au
périmètre du projet. Il n'y a pas de règle nouvelle à maintenir.

### 5. La page

- **Cartographie par couche** (P4, décision du PO du 10/12, qui remplace les deux niveaux) :
  - Trois couches se **cochent ensemble** : **Métier** (processus, étapes, acteurs), **Applications et données**
    (applications, flux, données) et **Infrastructure** (chemins, zones réseau, points d'accès, serveurs).
  - La couche d'un objet se lit sur son type (`LayerKey` du métamodèle, et la marque Infrastructure de la 024). Rien ne
    se saisit.
  - Par défaut, seule « Applications et données » est cochée.
  - **Objet de liaison** : un objet d'une couche non cochée qui relie deux objets visibles est montré **en pointillé**,
    sans marque. Le chemin n'est pas coupé. C'est le VPN entre l'ITSM et l'Annuaire central quand « Infrastructure »
    n'est pas cochée.
  - Les marques viennent de `Projection` : `+` ajouté, `~` modifié, `−` retiré et barré, gris pour l'inchangé. La
    couleur n'est jamais seule.
  - Le placement réutilise `auto-layout`, avec une **bande horizontale par couche cochée**, dans l'ordre Métier,
    Applications et données, Infrastructure. **L'impression** donne les mêmes bandes.
  - Au-delà de 25 objets touchés dans une couche, cette couche regroupe par application.
- **Sélecteur de jalon** : J1 et J2, sur le scénario retenu en vigueur à ce jalon (S2 pour J1, S3 pour J2).
- **Impression** : une feuille de style A3 paysage. P5 et P6 en texte, pour la copie dans un compte rendu.
- **Export** : point de vue Projet × périmètre = le projet, ses objets touchés et leurs voisins. Il porte la marque
  « diffusion restreinte » sur chaque page, et la fouille ne retire que les propriétés que le point de vue exclut.

### 6. Aller-retour avec Archi pour le cas

- **Ce qui part dans Archi** (« Pas encore dans Archi », `ArchiPending`) :
  - le projet PRJ-ITSM (WorkPackage), et le relais, existant ajouté au jeu, s'il n'est pas encore dans Archi ;
  - ensuite, à mesure que les jalons sont **livrés** (`Livrée`), les objets et relations qu'ils font entrer dans
    l'existant : modification de Centre de services IT (mêmes identifiants, Archi garde l'objet), VPN, flux nouveaux
    et associations « passe par ».

    Cette seconde partie suppose le paquet **R**, « Reporter dans l'existant », qui fera entrer dans l'existant ce
    qu'une étape `Livrée` décrit, en un geste qu'on peut défaire (roadmap du PO du 10/12, tranche 3). Avant R, le
    statut `Livrée` se lit mais n'agit sur rien. 031b se fait sans R.
- **Ce qui ne part pas** : les scénarios, leurs verdicts et motifs, les jalons et les objets envisagés non livrés. Ils
  vivent dans l'outil, comme toutes les trajectoires (on n'exporte ni Plateau ni Gap). Archi reçoit ce qui existe, pas
  ce qui est étudié.
- **Point d'essai** : l'association d'un flux vers un chemin (relation vers relation) doit revenir intacte.
  - La recette exporte J1 livré, l'ouvre dans Archi, réimporte, et vérifie : même identifiant, même cible, aucun
    « à décider ».
  - Si Archi la refusait, le repli est une propriété `flux.chemin` portant le nom du chemin, avec perte du lien dans
    Archi seulement.

## Précisions de réalisation (11/12/2026, Emmett et Colbert)

Ces précisions viennent de la relecture de l'estimation d'Emmett (`shared/notes/estimation-031-emmett.md`).

1. **Deux lots, une revue chacun.**
   - **031a, le modèle**, sans écran. C'est le contrôle technique de Colbert.
   - **031b, la page**. C'est la revue de Camille.

   Le calcul des points d'attention et la projection d'une relation vers une relation sont vérifiés avant que rien ne
   soit dessiné dessus.
2. **Les scénarios du cas** sont dans un fichier de trajectoires que « Tout importer » charge après le XML.
   - Son format est celui que le référentiel donne déjà aux trajectoires. On n'invente pas de second schéma.
   - Les objets y sont désignés par leur identifiant Archi.
   - Un identifiant inconnu est signalé dans le compte rendu. Il ne crée jamais d'objet existant.
   - Un second chargement remplace les scénarios du même projet, sans les doubler.
3. **Aller-retour avec Archi.** L'équipe vérifie par son propre export suivi de son propre import : même identifiant,
   même cible, aucun « à décider ». Le PO ouvre ensuite le fichier dans Archi. Le repli `flux.chemin` n'est codé que si
   Archi refuse.
4. **Le périmètre « projet »** est un second genre de périmètre de la vue (029), avec sa propre clé de cache. Il
   contient :
   - les objets touchés par les scénarios retenus ;
   - leurs voisins immédiats, pris dans l'existant et au SI projeté de chaque jalon des scénarios retenus, en union ;
   - les objets touchés par un scénario écarté, nommés dans P2, mais sans leurs voisins ;
   - pour un jalon `Apres`, le nom et la date de l'étape de l'autre projet, sans ses objets.

   Les points d'attention se calculent sur le SI **projeté puis filtré**, jamais filtré puis projeté (012 point 3).
5. **Les zones réseau de P4 se déduisent**, sans créer d'objet.
   - Elles se lisent sur l'origine de l'application, `asset.origin`, la clé que lit déjà la règle d'hébergement
     (`StepGrid`).
     - « Hébergement de l'éditeur » pour `SaaS`.
     - « Notre SI » pour un progiciel acheté, un développement interne, un développement métier ou un script.
   - **Il n'y a pas de zone « en ligne »** tant qu'aucun marqueur d'application externe n'existe dans le métamodèle. On
     ne code pas de branche pour une valeur que rien ne porte.
   - Une application sans origine n'est rangée dans aucune zone. Elle n'est pas comptée « notre SI » : ce serait
     affirmer ce qu'on ignore.
   - A2 et P4 appellent **la même fonction**. Une traversée d'internet et une frontière de zone ne peuvent donc pas se
     contredire.
   - **A2 ne se tait pas sur l'inconnu.** Un flux entre une application interne et une application sans origine donne
     en P6 la ligne « traversée inconnue : origine non renseignée », avec le nom de l'application.
   - `urba:Hébergement` (sur site, SaaS, cloud), venue du classeur d'urbanisation, n'est pas lue ici. On garde une
     seule source pour la frontière.
6. **Correction du cas PRJ-ITSM (relevé du 11/12).** Dans Hydréane, Centre de services IT est **déjà** en SaaS
   (`asset.origin` = `SaaS`, preuves « Sans objet : saas »). La propriété `hebergement` citée aux §1 et §3 n'existe pas.
   - Le projet est donc un **changement d'éditeur SaaS**. La modification `~` de J1 porte sur l'éditeur (`vendor.name`)
     et le contrat. L'origine reste `SaaS`.
   - Les flux de Centre de services IT avec l'interne traversaient déjà une frontière. Le VPN de S2 les y fait
     passer.
   - Pour que le flux avec Supervision informatique soit vu par A2 dès J1, comme le §4 l'attend, Supervision
     informatique reçoit `asset.origin` = `PurchasedSoftware` dans le jeu.
   - Le jeu Hydréane est modifié (origine de Supervision, relais, flux de référentiel, données personnelles), et la
     note de livraison le dit.
7. **Contrôle de 031a (11/12/2026).**
   - **A2 entre deux éditeurs.** Deux applications SaaS traversent internet, sauf si elles ont le même éditeur
     (`vendor.name`). Un éditeur vide est nommé dans le message.
   - **A2 entre deux origines inconnues.** Un flux dont les deux applications n'ont pas d'origine donne lui aussi la
     ligne « traversée inconnue », avec les deux noms. L'inconnu se dit toujours.
   - **Calculer, puis montrer par la vue.** Les règles se calculent sur le SI projeté entier : c'est la première
     moitié de « projeté puis filtré ». La seconde moitié porte sur ce qui est montré. Dans une vue, la page n'écrit
     que ce que le point de vue garde : une valeur de propriété que le filtre de la vue retire n'apparaît dans aucun
     texte de la page, P5 compris, ni dans un message de P6. Un compte lecteur à qui l'on a donné une vue ne doit pas lire
     sur cette page ce que les autres pages lui cachent.
   - **Le `~` d'un flux associé à un chemin.** Un flux existant dont l'association à un chemin est ajoutée ou retirée
     à un jalon est marqué `~` dans les données de P4 (§1 : « réutilisé et seulement associé au VPN (`~`) »). La
     marque se calcule côté serveur. L'interface ne la déduit pas.
8. **Contrôle de 031b (12/12/2026).**
   - **Le projet entre dans son propre périmètre**, en tant qu'objet seul : ni ses impacts ni ses affectations n'y
     entrent. Sans lui, l'export ne peut pas le lister ni porter son nom.
   - **Deux voisinages, à deux usages.**
     - Le périmètre de l'export garde l'union sur les jalons (point 4).
     - **P4 dessine chaque jalon avec les voisins de ce jalon** : ceux qui touchent un élément touché dans le SI
       projeté à ce jalon. Une application qui ne devient voisine qu'à J2 (la Messagerie collaborative) n'est pas
       dessinée à J1.
   - **Les marques d'un jalon se calculent au serveur, par rapport au jalon précédent** (pour le premier jalon, par
     rapport à l'existant). L'interface ne compare pas deux états. Un objet modifié à J1 puis de nouveau à J2 porte
     `~` aux deux jalons. Les comptes par couche suivent la même règle.
   - **« Commun » dans P5 se calcule** (sens tranché par Haussman, review-029 ; définition technique de Colbert). Un
     changement est « commun » quand **tous les scénarios non écartés du projet** portent la même action sur le même
     objet. On ne saisit rien, et un changement reste rattaché à un seul scénario.
     - **Les scénarios comptés** : ceux du projet qui ne sont ni écartés ni brouillons, comme sur la page. Il en faut
       au moins deux, sinon rien n'est commun.
     - **Ce que porte un scénario** : ses propres changements, plus ceux de la chaîne d'où il part (une variante porte
       ce que son départ a fait jusqu'à l'étape de départ).
     - **La même action** : la même opération, et pour un remplacement le même remplaçant. Les valeurs posées par une
       modification ne comptent pas.
     - **Le même objet** : le même identifiant. Pour une relation ajoutée, chaque scénario lui donne un identifiant de
       changement différent ; on compare alors son type et ses deux extrémités, résolues jusqu'aux éléments.
     - Sur PRJ-ITSM, la modification du Centre de services IT à J1, portée par S2 et héritée par S3, est commune. S1,
       écarté, ne compte pas.
   - La zone d'une application d'origine inconnue est la chaîne vide, et `null` signifie « pas une application ».
   - **Ce que marque un changement** (0.23.1) : ce qu'il désigne lui-même. Une modification marque l'objet. Une
     relation ajoutée marque la relation, et `~` la relation qu'elle cite (un flux « passe par » un chemin), jamais
     les objets à ses bouts : ajouter un flux vers une application ne la modifie pas.
   - **Les éléments dessinés à un jalon** sont, sur le SI projeté à ce jalon :
     - les éléments touchés ou marqués ;
     - les extrémités des relations qui les touchent ;
     - les relations qui citent une relation dessinée ;
     - les extrémités d'une relation retirée.

     Un élément retiré à un jalon précédent n'est plus dessiné.
9. **Coût recalé** : ~94 à 122 k de bout en bout, dont ~45 à 58 k pour 031a et ~50 à 64 k pour 031b. Le chiffre de
   la table ci-dessous ne comptait ni l'outillage, ni la recette, ni les reprises (recalage du 10/12, 032).

## Coût

| Pièce | Tokens |
|---|---|
| Scénario : `Motif`, provisoire et cible déduits ; jalon `Apres` une étape d'un autre projet, constat de date | 3 à 5 k |
| Relation ajoutée qui vise une relation du même scénario (`PlannedRelation`, `Projection`) | 3 à 5 k |
| Page P1, P2, P3, P5 ; sélecteur de jalon ; impression A3 | 10 à 14 k |
| Cartographie P4 par couche : trois couches cochables, objets de liaison en pointillé, bandes à l'écran et à l'impression, marques et signes, regroupement au-delà de 25 objets | 10 à 15 k |
| Points d'attention A1 à A5 et écarts E1 à E3 sur le SI projeté | 7 à 10 k |
| Point de vue Projet, export en diffusion restreinte (sur le lot 3 de la 029) | 2 à 3 k |
| Cas PRJ-ITSM dans Hydréane : objets, relais, VPN, trois scénarios, flux, données personnelles, dates | 3 à 5 k |
| Aller-retour avec Archi du cas, tests et recette | 4 à 6 k |
| **Total** | **≈ 42 à 63 k**, soit 6 à 8 points |

La maquette de Camille est hors de ce compte. La couche technique et les écarts aux principes (précision du PO)
comptent pour environ 6 à 9 k dans ce total, et la cartographie par couche ajoute 3 à 4 k aux deux niveaux.

## Conséquences

- Le point de vue Projet a son premier livrable. Les scénarios gagnent un motif, et leur rôle (provisoire ou cible)
  se lit sans être saisi.
- Les contrôles existants (023, 025, EV-23) servent une seconde fois, sur le SI futur d'un projet.
- **Risque** : la cartographie dépend de la qualité des flux dans Hydréane. Un flux sans donnée associée ne déclenche
  ni A4 ni E1. La page dit « flux sans donnée associée » plutôt que de se taire.
