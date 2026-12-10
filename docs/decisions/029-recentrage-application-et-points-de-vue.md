# 029 — Recentrage : l'application pour le PO, des points de vue livrés aux autres

**État : Acceptée** (ratifiée par le PO le 07/12/2026). **L'écran de composition des points de vue et des vues (§6 point 2, « Copier », ajouts et retraits à la main) est reporté** : il viendra après le retour d'un lecteur réel. Ordre et coût des lots : section « Lots ».
[026](026-essai-agregation-par-scripts-et-sites-statiques.md)** : sa refonte complète en statique s'arrête.
**Abandonne la [028](028-construction-en-un-geste.md).** Restreint la [027](027-contrat-des-tables-publiees.md) à son
rôle de format d'export.

## Contexte

- Le PO est le seul à modifier le référentiel. Les autres reçoivent un livrable clé en main. La refonte complète, avec
  la correction dans le site (028), devenait trop lourde pour un seul utilisateur.
- Il garde trois choses :
  - l'application actuelle pour la saisie ;
  - les connecteurs ;
  - cinq points de vue : métier, sécurité, exploitation, portefeuille, projet.
- Il n'a pas choisi la sortie. Il veut d'abord comparer, sur le point de vue Métier, un dossier statique et un
  « voir en tant que » dans l'application.
- La branche `refonte/statique` compte 26 commits au-dessus de `main` : environ 2 600 lignes, dont 1 600 de Python.

## Décision

### 1. Ce qui revient sur `main` depuis `refonte/statique`

On reprend des commits choisis (`cherry-pick`). On ne fusionne pas la branche.

| Reprise | Commits | Pourquoi |
|---|---|---|
| **Marque 024 dans le moteur** (`PropertyDefinition.Infrastructure`, sa route, sa projection) | 068f515, f0fd5fa | La 024 est acceptée, mais elle n'existait que sur la branche. Les deux sorties en ont besoin |
| **Projection « métier » du lot 6** | un test de 8016c19, réécrit sans en-tête ni route (lot 2, 10/12) | La projection est déjà sur `main` (012 et 068f515). 8016c19 n'apporte, hors tests, que l'en-tête et la route du mode ouvert, écartés au §2 |
| **Lecture `file://` de l'interface** (`static-data.ts`, `api.ts`, `app.config.ts`, adaptés à la base relative de a7e1645) | 76e496f, sans les scripts `statique/maquette/` | C'est le socle du dossier statique : les pages actuelles, ouvertes sans serveur, sur des instantanés de données |
| **Identifiants stables** (`StableIds`) | 3f17132 et ses usages | Deux exports du même état sont identiques à l'octet, et un lecteur voit ce qui a changé |
| **Fouille G3, avec la forme ratifiée de la 026 point 4** | `fouille.py`, **réécrite en C#, au lot 3** avec l'export zippé | Elle tourne à chaque export statique. Le poste du PO n'a pas forcément Python (022). Au lot 2, il n'y a encore rien à fouiller |
| **Route `autres-noms` ouverte aux objets d'Archi** | route `POST /objects/{id}/autres-noms` de 0d83999 et son test | Elle sert l'application telle qu'elle est. d1e8683 (table des attributs) ne touche que `publier.py` : rien à reprendre ; une page Métier qui en aurait besoin la fera au lot 3 |

### 2. Ce qui reste sur la branche, sans suite

- **`statique/run_all.py`, `publier.py`, `saisies.py` et leurs tests.** L'application est le lieu de saisie : les
  fichiers de saisie (027 §8) n'ont plus d'objet.
- **Le site complet « tout » en statique.** Le PO a l'application.
- **La 028 entière** : veille, jeton, écran « Corriger » et « Proposer une correction ». Un chef de projet qui veut
  corriger envoie son dessin draw.io au PO, qui l'importe. C'est le point de vue Projet.
- **Le retrait du verrou « venu d'Archi »** (9bf7d2c). Sur `main`, les saisies ne sont pas rejouées : sans le verrou,
  un réimport d'Archi écraserait une modification sans prévenir. `main` garde la 014, comme la 017 le prévoit tant que
  son lot C n'est pas livré.
- **Le mode ouvert avec l'en-tête `X-Perimetre`** (AuthSetup). L'export se fait dans l'application (point 4) et n'a
  pas besoin d'appeler les routes de l'extérieur.

La branche n'est pas supprimée. Elle reste lisible, mais on n'y développe plus.

### 3. Un point de vue est une définition, avec deux sorties

- **La définition** est une donnée de l'application, rangée avec le métamodèle et exportée avec lui. Elle contient :
  - une clé et un libellé ;
  - les types montrés, les propriétés retirées (le filtre 012 et 024, élargi), les routes fermées ;
  - la liste des pages et des tableaux ;
  - la page d'accueil.

  Les objets retenus relèvent du périmètre, et la vue réunit les deux (§6).
- Le périmètre « métier » d'aujourd'hui (012) devient la **première** définition. `ReadScope` passe de deux valeurs
  fixes (« tout », « métier ») à une clé de point de vue. Les quatre autres viendront par la suite.
- **Sortie A, aperçu réservé au PO** (forme retenue par Haussman, sauf avis contraire du PO) :
  - l'administrateur bascule sa propre session sur une vue (§6) pour la voir comme un lecteur, sans changer de compte ;
  - le menu ne montre que les pages du point de vue ;
  - aucun compte de lecteur n'est créé. Le périmètre « métier » des comptes existants (012) reste ce qu'il est.
- **Sortie B, dossier statique** :
  - l'application exporte un point de vue en un dossier zippé : l'interface embarquée (`EmbeddedWebRoot`) et les
    instantanés des routes de lecture que ses pages appellent, pris au périmètre de la définition ;
  - la fouille passe, puis l'export est écrit, ou refusé avec la chaîne trouvée ;
  - c'est du C#, dans l'exécutable portable. Il n'y a ni Python ni Node sur le poste du PO.

### 4. Le métamodèle fixe dans l'application : plus tard

- **Avis : on garde le métamodèle configurable** (EV-12, 017), et le vocabulaire fixe ne sert qu'aux exports, grâce
  aux correspondances de la 027 §2 à §4.
- Raisons :
  - Passer l'application au métamodèle fixe touche les types d'Hydréane, la transposition d'Archi, les écrans de
    création, les contrôles et environ 560 tests : ≈ 80 à 140 k, pour un seul utilisateur qui ne s'en plaint pas.
  - Les points de vue n'en ont pas besoin. Une définition désigne ses types par leur **type fixe** (027 §2), et
    l'application les traduit à la lecture. Si l'on passe un jour au métamodèle fixe, les définitions restent justes.
- On le reverra quand un second référentiel, ou un client, arrivera avec ses propres types.

### 5. Les connecteurs : dans l'application, un bouton « Tout importer »

- **Ils vivent déjà dans l'application** (`AeTool.Connectors`) : Archi, draw.io, catalogue (xlsx), import
  d'urbanisation, CMDB par REST. Chacun a son rapport d'import et ses cas « à décider ». On ne les réécrit pas en
  scripts.
- **Tout passe par l'application** (correction du PO) : pas de `.cmd`, pas de ligne de commande.
  - **La liste des sources se configure dans l'application**, sur l'écran Sources existant (005), qui reçoit aussi les
    sources par fichier : nature, chemin du fichier, ordre, et « inclus dans Tout importer » oui ou non.
  - **Un bouton « Tout importer »** sur la page des imports lance les sources dans l'ordre. Il produit un seul compte
    rendu, une section par source. Il s'arrête à la première erreur bloquante, en disant laquelle, et garde ce qui a
    été importé avant. Il ouvre ensuite les cas « à décider ».
  - **Le chemin est lu par l'exécutable.** Sur le poste du PO (exécutable portable, 022), c'est un chemin local ou un
    partage réseau. Si l'application est un jour sur un serveur, le chemin est celui du serveur, et l'écran le dit.
  - L'import fichier par fichier reste possible, comme aujourd'hui.
- **Pas de Python** sur le poste du PO, rien à installer.
- **Les dessins (Archi, draw.io) restent des sources** : l'application ne devient pas un éditeur de schémas
  (réponse du PO).

### 6. Point de vue, périmètre, vue (ISO 42010) : le PO compose les siens

Les mots fixés par Haussman (`note-points-de-vue-haussman.md`, section 42010) :

| Mot | Ce que c'est | Où il vit |
|---|---|---|
| **Point de vue** | Pour qui, quelles questions, quels **types fixes** (027 §2), quelles propriétés, quelles pages. L'infrastructure est exclue par défaut (024) | Avec le métamodèle, exporté avec lui : il ne cite aucun objet |
| **Périmètre** | Quels **objets** : tout, « ce dont O est responsable », ou une liste choisie, plus des ajouts et des retraits à la main | Avec le référentiel, sauvegardé avec lui : il cite des identifiants |
| **Vue** | Un point de vue appliqué à un périmètre, avec un nom. C'est elle qu'on prévisualise et qu'on exporte | Avec le référentiel |

1. **Les cinq points de vue de base** (métier, sécurité, exploitation, portefeuille, projet) sont fournis tout faits.
   - Le PO peut les **copier** pour les ajuster, ou créer un point de vue de zéro.
   - Une copie est indépendante : une mise à niveau de l'outil peut mettre à jour un point de vue de base, jamais sa
     copie.
   - Le DCF n'est pas un point de vue. C'est le point de vue Métier appliqué au périmètre d'une organisation.
2. **L'écran de définition** (Administration, « Points de vue et vues ») :
   - un point de vue se compose en cochant des types fixes, des propriétés et des pages. Un bouton **« Copier »** en
     crée un nouveau à partir de celui qu'on regarde ;
   - une vue se compose en choisissant un point de vue et un périmètre, puis en ajoutant ou retirant des objets par la
     recherche existante.

   L'écran ne montre qu'une liste et un formulaire, sans éditeur de schéma : l'application ne devient pas un éditeur de
   schémas. Archi et draw.io restent des sources (réponse du PO).
3. **La projection d'une vue** généralise celle de la 012. On garde un objet s'il est d'un type du point de vue **et**
   dans le périmètre. On garde une relation si ses deux extrémités sont gardées. On retire les propriétés hors du point
   de vue. Les étapes et les tâches d'un processus gardé sont gardées avec lui.
4. **Le périmètre « ce dont O est responsable »**, pour une organisation O et ses sous-organisations (correction du
   PO : la règle large « ce qui concerne » n'est pas faite) :
   - les **processus** dont O ou une sous-organisation est responsable ;
   - les **applications** dont O ou une sous-organisation est responsable métier ;
   - les **données** dont une de ces applications est maître (EV-23) ;
   - O et ses sous-organisations.

   Les étapes et les tâches des processus retenus viennent avec eux (point 3).
   - **« Responsable » se lit sur un lien, ou sur un texte résolu sans ambiguïté.** Dans Hydréane,
     `responsable_metier` d'une application est un texte (« DAF »), pas un lien vers une organisation.
     - Un texte compte s'il désigne **une seule** organisation, par son nom ou un de ses autres noms, à la casse et
       aux accents près. Le bandeau dit alors « responsable métier (texte « DAF », autre nom de Finances et achats) ».
     - Un texte qui ne désigne aucune organisation, ou plusieurs, ne retient rien. Il sort dans la qualité sous le
       constat **« responsable métier sans organisation »**, avec l'application et le texte.
     - Le constat propose d'en faire un **autre nom** : le PO choisit l'organisation dans une liste et valide. Il
       passe par la route `autres-noms` existante, sans rien deviner, puisqu'un sigle ne ressemble pas à un nom
       (« DAF » et « Finances et achats »). Une fois l'autre nom posé, le texte est résolu, et la vue le retient au
       calcul suivant.
     - Même traitement pour un responsable de processus écrit en texte.
   - **Pas de cascade.** On ne repart pas d'une application retenue pour chercher d'autres processus ou d'autres
     applications.
   - **La règle se calcule à la lecture.** La vue suit le référentiel sans être redéfinie. Les ajouts et retraits à la
     main sont gardés par identifiant. Un objet ajouté puis supprimé du référentiel est signalé sur l'écran de la vue.
   - **En tête de la vue**, un bandeau la décrit : « Comprend ce dont Finances et achats est responsable :
     6 processus, 9 applications, 14 données ; 1 ajout et 2 retraits à la main ». Chaque nombre ouvre sa liste, avec le critère qui a
     retenu chaque objet.
5. **La fouille de l'export** (§3, sortie B) cherche ce que le **point de vue** retire : l'infrastructure et les
   propriétés marquées. Un objet hors du périmètre n'est pas un secret, seulement hors sujet, et elle ne le cherche
   pas.
6. **Un point de vue qui inclut l'infrastructure** (sécurité, exploitation) produit un export marqué « diffusion
   restreinte » sur chaque page. La fouille n'y retire que les propriétés que le point de vue exclut.
7. **Recette** : la vue « Finances et achats » (point de vue Métier × ce dont « Finances et achats » est responsable, avec ses
   sous-organisations, dont « Comptabilité et trésorerie ») sur Hydréane, en aperçu et en export zippé ouvert par
   double-clic. Le jeu d'exemple ne change pas (choix de Haussman). Hydréane n'a pas d'organisation DCF.
   - Elle passe en deux temps :
     - avant l'autre nom « DAF », les applications dont `responsable_metier` vaut « DAF » sont absentes et figurent
       dans la qualité ;
     - après que le PO a posé « DAF » comme autre nom de « Finances et achats » depuis le constat, elles apparaissent.
   - Le résultat dépend aussi des liens « responsable » et des rôles de maître présents dans Hydréane. Le bandeau
     montre ce que la règle a trouvé, critère par critère.

## Coût

### Remise sur `main` (préalable commun)

| Pièce | Tokens |
|---|---|
| Reprise de la marque 024, de la projection du lot 6, de `StableIds` et de la lecture `file://`, conflits et tests | 8 à 12 k |

### Point de vue Métier, de bout en bout

Les pages existent déjà : chaînes, processus en couloirs, données et maîtres, applications, capacités, parcours.

| Pièce | Tokens |
|---|---|
| **Commun** : modèle et stockage du point de vue, du périmètre et de la vue ; projection d'une vue (types, objets, propriétés), qui généralise `ReadScope` ; menu restreint ; revue des pages Métier (rien d'infrastructure à l'écran) | 14 à 20 k |
| **Écran de définition** (points de vue et vues, « Copier », ajouts et retraits) et les cinq points de vue de base | 11 à 17 k |
| **Périmètre « ce dont O est responsable »** : processus, applications, données maîtrisées, sous-organisations, bandeau avec ses listes et ses critères, objets disparus signalés, tests | 4 à 7 k |
| **Responsable en texte** : résolution par nom et autres noms, constat « responsable métier sans organisation », proposition d'autre nom depuis le constat | 3 à 5 k |
| **Sortie A, aperçu réservé au PO** : bascule de session, routes fermées, tests | 3 à 5 k |
| **Sortie B, export zippé** : instantanés des routes au périmètre de la vue, interface embarquée, fouille en C#, refus sur fuite, marque « diffusion restreinte » | 16 à 24 k |
| **Recette** : vue « Finances et achats » sur Hydréane, en aperçu et par double-clic | 2 à 4 k |
| **Total** | **≈ 53 à 82 k**, soit 7 à 10 points |

- Avec la reprise depuis la branche (8 à 12 k) et « Tout importer » (6 à 10 k), l'ensemble de la 029 coûte
  **≈ 67 à 104 k**.
- La règle réduite fait gagner 4 à 5 k. « Copier » en coûte environ 1 k.
- Les quatre autres points de vue sont livrés comme définitions. Leur recette page par page (sécurité, exploitation,
  portefeuille, projet) vient ensuite, à raison d'environ 3 à 6 k chacun.
- **Hors compte** : une diffusion par « voir en tant que » à des lecteurs. Elle demanderait un serveur interne, des
  comptes et une revue de `securite.md`. L'aperçu réservé au PO n'en demande pas.

### Connecteurs : « Tout importer »

| Pièce | Tokens |
|---|---|
| Sources par fichier sur l'écran Sources (chemin, ordre, inclusion), bouton « Tout importer », compte rendu unique, arrêt sur erreur bloquante, tests | 6 à 10 k |

## Lots (décision du PO, 07/12/2026)

| Lot | Contenu | Tokens |
|---|---|---|
| 1 | « Tout importer » (§5) | 6 à 10 k |
| 2 | Reprise depuis la branche (§1) | 8 à 12 k |
| 3 | Vue Métier sur les cinq points de vue de base, **sans écran de composition** (détail ci-dessous) | **42 à 65 k**, soit 5 à 8 points |
| 4 | Livraison à un lecteur réel, puis la suite selon son retour | selon le retour |
| 5 | Ménage pour un utilisateur seul : inventaire de Colbert, sans code | — |

**Lot 3 sans écran de composition** :
- Les cinq points de vue de base sont des données livrées avec le métamodèle, non modifiables dans l'application.
- Une vue se choisit au moment de l'aperçu ou de l'export, dans un petit formulaire : un point de vue parmi les cinq,
  et un périmètre, « tout » ou « ce dont O est responsable », avec O choisi dans la liste des organisations. Aucune
  vue n'est enregistrée, et il n'y a ni ajout ni retrait à la main.

| Pièce | Tokens |
|---|---|
| Projection d'une vue (types, objets, propriétés), qui généralise `ReadScope` ; menu restreint ; revue des pages Métier | 12 à 17 k |
| Les cinq points de vue de base, en données | 2 à 3 k |
| Périmètre « ce dont O est responsable », bandeau avec ses critères, sans ajout ni retrait | 3 à 6 k |
| Responsable en texte : résolution, constat qualité, autre nom proposé | 3 à 5 k |
| Aperçu réservé au PO, avec le formulaire point de vue × périmètre | 4 à 6 k |
| Export zippé, fouille en C#, « diffusion restreinte » | 16 à 24 k |
| Recette : vue « Finances et achats », en aperçu et par double-clic | 2 à 4 k |
| **Total** | **42 à 65 k** |

**Précisions de réalisation du lot 3 (10/12/2026, Emmett et Colbert)** :
- Les cinq points de vue sont décrits **en C#** (`Core/Viewpoints.cs`), en lecture seule, et servis par
  `GET /api/points-de-vue`. Ils ne sont pas rangés dans le métamodèle avant l'écran de composition. La définition reste
  sérialisable et ne cite aucun objet. Les types sont des types fixes (027 §2), traduits à la lecture. Au Métier, une
  propriété libre non classée reste retirée (027 §1.4).
- `ReadScope` devient une vue (point de vue × périmètre), mise en cache par vue et vidée à chaque écriture. Le
  « métier » des comptes (012) est la vue Métier × tout, à l'identique. Le claim de vue n'est lu que pour un
  administrateur.
- **L'aperçu et l'export lisent avec le même principal « lecteur à cette vue »**, construit en un seul endroit. Pendant
  l'aperçu, la session est en lecture seule, et un bandeau permanent permet d'en sortir.
- L'export appelle les routes dans le processus (sans paquet de test, sans réseau ni jeton), d'après un manifeste par
  point de vue. Une route fermée du manifeste fait échouer l'export. Le zip part en téléchargement, sans chemin
  d'écriture fourni par l'appelant.
- L'interface lisible en `file://` est une seconde sortie du build, en script classique, incorporée à l'exécutable.
- La fouille cherche les objets et les valeurs que **le point de vue** retire, jamais les objets hors du périmètre
  (§6 point 5).

L'écran reporté vaudra environ 12 à 18 k le jour où il sera demandé : composition, « Copier », vues enregistrées,
ajouts et retraits.

## Conséquences

- Ce qui reste a un seul lieu de saisie, un seul langage (C# et Angular) et un seul exécutable, sans script autour. La maintenance
  redevient celle d'avant la refonte.
- Les lots 0, 1 et 6 ne sont pas perdus : la marque 024, la projection, la fouille, les identifiants stables et la
  lecture `file://` reviennent sur `main`. Les correspondances de la 027 deviennent le vocabulaire des points de vue.
- Le Python de la branche (≈ 1 600 lignes) s'abandonne : c'est ce qui rendait la refonte lourde.
- **Risque** : l'export statique repose sur les instantanés des routes de lecture. Une page qui appelle une route non
  listée affiche « donnée absente ». La recette parcourt chaque page de la définition, page par page.
