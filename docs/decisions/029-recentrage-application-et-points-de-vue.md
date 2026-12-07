# 029 — Recentrage : l'application pour le PO, des points de vue livrés aux autres

**État : Proposée** (07/12/2026, demande du PO, `shared/notes/note-points-de-vue-haussman.md`). **Amende la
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
| **Projection « métier » du lot 6** (code de l'application, `ReadScope`, tests) | partie moteur de 8016c19 | C'est le filtre du point de vue Métier, dans l'application comme dans l'export |
| **Lecture `file://` de l'interface** (`static-data.ts`, `api.ts`, `app.config.ts`) | 76e496f | C'est le socle du dossier statique : les pages actuelles, ouvertes sans serveur, sur des instantanés de données |
| **Identifiants stables** (`StableIds`) | 3f17132 et ses usages | Deux exports du même état sont identiques à l'octet, et un lecteur voit ce qui a changé |
| **Fouille G3, avec la forme ratifiée de la 026 point 4** | `fouille.py`, **réécrite en C#** | Elle tourne à chaque export statique. Le poste du PO n'a pas forcément Python (022) |
| **Route `autres-noms` ouverte aux objets d'Archi, table des attributs depuis le catalogue** | parties moteur de 0d83999 et d1e8683 | Elles servent l'application telle qu'elle est |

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

### 5. Les connecteurs : dans l'application, lancés par l'exécutable

- **Ils vivent déjà dans l'application** (`AeTool.Connectors`) : Archi, draw.io, catalogue (xlsx), import
  d'urbanisation, CMDB par REST. Chacun a son rapport d'import et ses cas « à décider ». On ne les réécrit pas en
  scripts.
- **Un geste sous Windows** : `importer.cmd`, posé à côté de l'exécutable portable (022).
  - Il lance `ae-tool.exe importer`, qui lit `sources.json` dans le dossier de données. Ce fichier liste chaque
    source (nature, chemin du fichier ou adresse de la CMDB), dans l'ordre.
  - L'outil importe tout, puis ouvre l'application sur la page des imports, avec les cas « à décider ».
  - Sans argument, l'exécutable reste l'application, comme aujourd'hui.
- **Pas de Python** sur le poste du PO. Le PO n'a rien à installer, et l'exécutable porte déjà la sécurité de la
  022 (paquets signés, clés DPAPI).
- **Les dessins (Archi, draw.io) restent des sources légitimes**, lues par connecteur. C'est la lecture de Haussman,
  à confirmer par le PO.

### 6. Point de vue, périmètre, vue (ISO 42010) : le PO compose les siens

Les mots fixés par Haussman (`note-points-de-vue-haussman.md`, section 42010) :

| Mot | Ce que c'est | Où il vit |
|---|---|---|
| **Point de vue** | Pour qui, quelles questions, quels **types fixes** (027 §2), quelles propriétés, quelles pages. L'infrastructure est exclue par défaut (024) | Avec le métamodèle, exporté avec lui : il ne cite aucun objet |
| **Périmètre** | Quels **objets** : tout, « ce qui concerne » une organisation, ou une liste choisie, plus des ajouts et des retraits à la main | Avec le référentiel, sauvegardé avec lui : il cite des identifiants |
| **Vue** | Un point de vue appliqué à un périmètre, avec un nom. C'est elle qu'on prévisualise et qu'on exporte | Avec le référentiel |

1. **Les cinq points de vue livrés** (métier, sécurité, exploitation, portefeuille, projet) sont fournis tout faits,
   et modifiables comme les autres.
2. **L'écran de définition** (Administration, « Points de vue et vues ») :
   - un point de vue se compose en cochant des types fixes, des propriétés et des pages ;
   - une vue se compose en choisissant un point de vue et un périmètre, puis en ajoutant ou retirant des objets par la
     recherche existante.

   L'écran ne montre qu'une liste et un formulaire, sans éditeur de schéma : l'application ne devient pas un éditeur de
   schémas. Archi et draw.io restent des sources (réponse du PO).
3. **La projection d'une vue** généralise celle de la 012. On garde un objet s'il est d'un type du point de vue **et**
   dans le périmètre. On garde une relation si ses deux extrémités sont gardées. On retire les propriétés hors du point
   de vue. Les étapes et les tâches d'un processus gardé sont gardées avec lui.
4. **Le périmètre « ce qui concerne une organisation O »**, avec ses sous-organisations :
   - **Départ** : les **processus** dont une étape fait intervenir un acteur de O, ou dont O est responsable.
   - **Un pas, depuis ce départ** :
     - les **applications** dont O est responsable métier, ou qui outillent une étape de ces processus ;
     - les **données** lues ou produites par ces étapes, ou dont une de ces applications est maître ;
     - les **chaînes** qui enchaînent ces processus ;
     - O, ses sous-organisations et leurs acteurs.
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
   - **Pas de cascade.** On ne repart pas d'une application retenue pour chercher d'autres processus.
   - **La règle se calcule à la lecture.** La vue suit le référentiel sans être redéfinie. Les ajouts et retraits à la
     main sont gardés par identifiant. Un objet ajouté puis supprimé du référentiel est signalé sur l'écran de la vue.
   - **En tête de la vue**, un bandeau la décrit : « Comprend ce qui concerne le DCF : 6 processus, 9 applications,
     14 données, 2 chaînes ; 1 ajout et 2 retraits à la main ». Chaque nombre ouvre sa liste, avec le critère qui a
     retenu chaque objet.
5. **La fouille de l'export** (§3, sortie B) cherche ce que le **point de vue** retire : l'infrastructure et les
   propriétés marquées. Un objet hors du périmètre n'est pas un secret, seulement hors sujet, et elle ne le cherche
   pas.
6. **Un point de vue qui inclut l'infrastructure** (sécurité, exploitation) produit un export marqué « diffusion
   restreinte » sur chaque page. La fouille n'y retire que les propriétés que le point de vue exclut.
7. **Recette** : la vue « Finances et achats » (point de vue Métier × ce qui concerne « Finances et achats » et ses
   sous-organisations, dont « Comptabilité et trésorerie ») sur Hydréane, en aperçu et en export zippé ouvert par
   double-clic. Le jeu d'exemple ne change pas (choix de Haussman). Hydréane n'a pas d'organisation DCF.
   - Elle passe en deux temps :
     - avant l'autre nom « DAF », les applications dont `responsable_metier` vaut « DAF » sont absentes et figurent
       dans la qualité ;
     - après que le PO a posé « DAF » comme autre nom de « Finances et achats » depuis le constat, elles apparaissent.
   - Le résultat dépend aussi des relations « responsable » et « intervient » présentes dans Hydréane. Le bandeau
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
| **Écran de définition** (points de vue et vues, ajouts et retraits) et les cinq points de vue fournis | 10 à 16 k |
| **Périmètre « ce qui concerne »** : règle, sous-organisations, bandeau avec ses listes et ses critères, objets disparus signalés, tests | 8 à 12 k |
| **Responsable en texte** : résolution par nom et autres noms, constat « responsable métier sans organisation », proposition d'autre nom depuis le constat | 3 à 5 k |
| **Sortie A, aperçu réservé au PO** : bascule de session, routes fermées, tests | 3 à 5 k |
| **Sortie B, export zippé** : instantanés des routes au périmètre de la vue, interface embarquée, fouille en C#, refus sur fuite, marque « diffusion restreinte » | 16 à 24 k |
| **Recette** : vue DCF sur Hydréane, en aperçu et par double-clic | 2 à 4 k |
| **Total** | **≈ 56 à 86 k**, soit 7 à 11 points |

- Avec la reprise depuis la branche (8 à 12 k) et les connecteurs en un geste (6 à 10 k), l'ensemble de la 029 coûte
  **≈ 70 à 108 k**.
- Les quatre autres points de vue sont livrés comme définitions. Leur recette page par page (sécurité, exploitation,
  portefeuille, projet) vient ensuite, à raison d'environ 3 à 6 k chacun.
- **Hors compte** : une diffusion par « voir en tant que » à des lecteurs. Elle demanderait un serveur interne, des
  comptes et une revue de `securite.md`. L'aperçu réservé au PO n'en demande pas.

### Connecteurs en un geste

| Pièce | Tokens |
|---|---|
| `ae-tool.exe importer`, `sources.json`, `importer.cmd`, ouverture sur les imports, tests | 6 à 10 k |

## Conséquences

- Ce qui reste a un seul lieu de saisie, un seul langage (C# et Angular) et un seul exécutable. La maintenance
  redevient celle d'avant la refonte.
- Les lots 0, 1 et 6 ne sont pas perdus : la marque 024, la projection, la fouille, les identifiants stables et la
  lecture `file://` reviennent sur `main`. Les correspondances de la 027 deviennent le vocabulaire des points de vue.
- Le Python de la branche (≈ 1 600 lignes) s'abandonne : c'est ce qui rendait la refonte lourde.
- **Risque** : l'export statique repose sur les instantanés des routes de lecture. Une page qui appelle une route non
  listée affiche « donnée absente ». La recette parcourt chaque page de la définition, page par page.
