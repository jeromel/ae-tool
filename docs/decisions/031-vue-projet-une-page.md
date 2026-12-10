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
    `hebergement` passe d'interne à `SaaS`, avec un nouvel éditeur et un nouveau contrat.
  - **S1** est écarté, avec son motif. Son étape J1 porte la même modification, plus l'envoi vers le SMTPS mutualisé
    de l'éditeur.
  - **S2** est retenu. Son étape J1 porte :
    - la modification de Centre de services IT ;
    - la création du VPN ;
    - les trois flux de référentiel. Un flux **qui existe déjà** est réutilisé et seulement associé au VPN (`~`), sans
      être recréé. C'est le cas de Annuaire central ↔ Centre de services IT, présent dans Hydréane ;
    - la création de l'envoi par le relais interne, à travers le VPN.
  - **Le retrait (`−`) porte sur l'hébergement interne de Centre de services IT, trois mois après J1.** Il est placé
    dans une étape J1 + 3 mois :
    - si cette date tombe avant J2, l'étape est dans S2, et S3 part de S2 à cette étape ;
    - sinon, elle est dans S3, après J2.
  - **Hydréane ne porte aucun hébergement pour Centre de services IT** : aucun serveur ni VM ne lui est relié
    (relevé du 10/12). Emmett le signale, et le repli du PO s'applique : le retrait est montré sur le seul relais de
    messagerie interne à J2, s'il ne sert plus.
  - **S3** est retenu. C'est une **variante qui part de S2**. Son étape J2 retire l'envoi par le relais et crée l'envoi
    vers la Messagerie collaborative.
  - S2 est donc « retenu provisoire, jusqu'à J2 », et S3 « retenu cible ». La frise (P3) se lit directement : S2 de J1
    à J2, puis S3.
  - La page montre ainsi un `~` dans « Applications et données » et un `−` dans « Infrastructure ».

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
| **ITSM en SaaS** | « Centre de services IT », existante, modifiée à J1 : `hebergement` = `SaaS` | C'est elle qui fait de ses flux avec l'interne des traversées de frontière |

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
| A5 | Une application ou un hébergement retirés qui ont encore des flux ou des applications hébergées actifs au même jalon | Rien attendu : Centre de services IT n'est plus retirée. La règle reste, pour le relais à J2 s'il garde des flux |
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
- **Sélecteur de jalon** : J1, J1 + 3 mois et J2, dans l'ordre des dates, sur le scénario retenu en vigueur à ce jalon.
- **Impression** : une feuille de style A3 paysage. P5 et P6 en texte, pour la copie dans un compte rendu.
- **Export** : point de vue Projet × périmètre = le projet, ses objets touchés et leurs voisins. Il porte la marque
  « diffusion restreinte » sur chaque page, et la fouille ne retire que les propriétés que le point de vue exclut.

### 6. Aller-retour avec Archi pour le cas

- **Ce qui part dans Archi** (« Pas encore dans Archi », `ArchiPending`) :
  - le projet PRJ-ITSM (WorkPackage) et le relais, s'il est créé dans le référentiel ;
  - ensuite, à mesure que les jalons sont **livrés** (`Livrée`), les objets et relations qu'ils font entrer dans
    l'existant : modification de Centre de services IT (mêmes identifiants, Archi garde l'objet), VPN, flux nouveaux
    et associations « passe par ».
- **Ce qui ne part pas** : les scénarios, leurs verdicts et motifs, les jalons et les objets envisagés non livrés. Ils
  vivent dans l'outil, comme toutes les trajectoires (on n'exporte ni Plateau ni Gap). Archi reçoit ce qui existe, pas
  ce qui est étudié.
- **Point d'essai** : l'association d'un flux vers un chemin (relation vers relation) doit revenir intacte.
  - La recette exporte J1 livré, l'ouvre dans Archi, réimporte, et vérifie : même identifiant, même cible, aucun
    « à décider ».
  - Si Archi la refusait, le repli est une propriété `flux.chemin` portant le nom du chemin, avec perte du lien dans
    Archi seulement.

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
