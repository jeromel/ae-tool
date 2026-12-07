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
  - le périmètre : les types montrés, les propriétés retirées (le filtre 012 et 024, élargi), les routes fermées ;
  - la liste des pages et des tableaux ;
  - la page d'accueil.
- Le périmètre « métier » d'aujourd'hui (012) devient la **première** définition. `ReadScope` passe de deux valeurs
  fixes (« tout », « métier ») à une clé de point de vue. Les quatre autres viendront par la suite.
- **Sortie A, « voir en tant que »** :
  - un compte reçoit un point de vue, comme il reçoit aujourd'hui le périmètre « métier » ;
  - l'administrateur peut basculer sa propre vue sur un point de vue pour le prévisualiser, sans changer de compte ;
  - le menu ne montre que les pages de la définition.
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

## Coût

### Remise sur `main` (préalable commun)

| Pièce | Tokens |
|---|---|
| Reprise de la marque 024, de la projection du lot 6, de `StableIds` et de la lecture `file://`, conflits et tests | 8 à 12 k |

### Point de vue Métier, de bout en bout

Les pages existent déjà : chaînes, processus en couloirs, données et maîtres, applications, capacités, parcours.

| Pièce | Tokens |
|---|---|
| **Commun** : définition d'un point de vue (modèle, stockage, export avec le métamodèle) ; `ReadScope` sur une clé ; définition Métier ; menu restreint ; revue des pages Métier (rien d'infrastructure à l'écran) | 12 à 18 k |
| **Sortie A** : point de vue sur le compte, aperçu de l'administrateur, routes fermées, tests | 6 à 10 k |
| **Sortie B** : export zippé (instantanés des routes au périmètre, interface embarquée), fouille en C#, refus sur fuite, recette par double-clic | 16 à 24 k |
| **Total Métier, les deux sorties** | **≈ 34 à 52 k** (commun + A + B), soit 4 à 7 points |

- **A seule : 18 à 28 k. B seule : 28 à 42 k.**
- **Hors compte pour A** : les lecteurs doivent atteindre l'application. Aujourd'hui, elle tourne sur le poste du PO.
  Il faut donc un serveur interne, des comptes et une revue de `securite.md`. Ce coût dépend de l'informatique de
  l'entreprise, pas de nous. C'est le principal argument pour B.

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
