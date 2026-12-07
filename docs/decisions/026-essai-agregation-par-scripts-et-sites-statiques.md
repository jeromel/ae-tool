# 026 — Refonte : un référentiel agrégé par scripts, publié en tables et en deux sites statiques

**État : Acceptée** (option A, ratifiée par le PO le 05/12/2026, avec le métamodèle fixe et sa compatibilité BPMN simple ; proposée le 04/12/2026, révisée le 05/12/2026). La demande du PO, relayée par Haussman, n'est plus un essai

**Amendée par la [029](029-recentrage-application-et-points-de-vue.md) (07/12/2026)** : la refonte complète s'arrête. L'application reste le lieu de saisie, et les points de vue sont livrés depuis elle.
mais une **refonte de toute l'application**, sur la branche `refonte/statique`
(`note-branche-agregation-statique-haussman.md`). `main` reste intacte et utilisable. EV-20, EV-21 et EV-22 se font
dans le nouveau format. Le choix entre A et B est au PO.

**Inventaire fonction par fonction** (ce que chaque fonction devient, ou pourquoi elle est perdue) et **coût par lot** :
`team/shared/notes/note-inventaire-refonte-statique-colbert.md`.

## Révision du 05/12/2026 : refonte et « data product »

- **Le produit, ce sont les tables publiées.** Il y a deux produits de données, « tout » et « métier », publiés
  séparément. Chaque table a :
  - un **contrat** (`contrats/<table>.json` : colonnes, sens, clés, version) ;
  - une **fraîcheur** (`fraicheur.csv` : la date de chaque source reflétée) ;
  - un **propriétaire** (qui tient la source ou la saisie) ;
  - une **qualité** (les résultats des contrôles, et les écarts « à décider »).
- Les sites sont des **consommateurs** des tables, au même titre qu'Excel ou un outil de tableaux de bord. Ils sont
  construits depuis les seules tables publiées. EV-21 est absorbé par les contrats.
- **A, puis B par module** (remplace le point 1 ci-dessous) :
  - On part du moteur existant (A).
  - Chaque étape peut ensuite être réécrite en Python **seule**, quand elle doit changer. Un test vérifie que la
    nouvelle étape produit, à l'octet, la même table que l'ancienne (le contrat le permet).
  - Les fonctions nouvelles (EV-20, EV-22) s'écrivent **directement en Python**, sur les tables publiées.
  - Comme `main` ne bouge plus, l'argument des « deux vérités » tombe. Le choix se fait entre le **coût immédiat** (A
    moins cher de 150 à 230 k) et des **transformations lisibles** par ceux qui tiennent les données (B).
- **Coût de la refonte complète** (détail dans la note) :
  - A : 215 à 340 k (37 à 59 points) ;
  - B : 380 à 590 k (66 à 102 points).
  Le chiffrage d'essai ci-dessous (75 à 120 k) ne vaut plus.
- **Perdus pour de bon** :
  - la saisie en séance et « Annuler » ;
  - le circuit de validation, les comptes et la connexion ;
  - l'éditeur du métamodèle ;
  - le déplacement d'une boîte dans une vue ;
  - l'exploration libre et les matrices à axes libres ;
  - le SI projeté rejoué dans tous les écrans ;
  - l'appel aux API REST.
  L'historique, la validation et les sauvegardes passent à Git.

**Seconde révision (05/12/2026, exigence du PO : toutes les pages de lecture, rien de réduit).**
- **Les pages Angular actuelles sont gardées, servies sans serveur.** Toute lecture passe par un seul `fetch`
  (`api.ts`). En mode statique, il lit des réponses calculées d'avance (`data/<jalon>/<clé>.js`, scripts classiques
  chargés à la demande). Les gestes d'écriture sont masqués.
- **Le générateur est fait des routes GET existantes.** Elles sont appelées pour chaque objet et chaque jalon, et sous
  le périmètre « métier » pour le site « métier » (G3, même projection que l'API).
- **SI projeté** : il est calculé d'avance, un jeu par jalon. Le calculer dans le navigateur ferait une seconde vérité.
- **Exploration libre et matrices à axes libres** : elles sont calculées dans le navigateur, sur les données
  incorporées.
- **CMDB par REST** : elle est gardée (019). G7 interdit seulement internet, le cloud et la télémétrie.
- Le point 6 du texte du 04/12 (pages en HTML généré) ne vaut plus que **si la maquette `file://` de l'interface
  échoue**. Cette maquette se fait d'abord.
- **Coût** :
  - A : 170 à 270 k ;
  - B : 420 à 640 k.
  En B, il faut réécrire en Python toute la lecture de l'API.

**Compatibilité BPMN simple (PO, 05/12/2026)**, dans le contrat des tables :
- Deux types de la couche métier : `evenement` (nature : début, fin, intermédiaire ; déclencheur : aucun, message,
  minuterie) et `passerelle` (nature : exclusive, parallèle). Ils entrent dans l'enchaînement des étapes d'un
  processus.
- La relation `suit` porte une colonne `condition` (texte, vide par défaut).
- Un connecteur BPMN 2.0 XML, dans les deux sens. Il suit la correspondance de `note-metamodele-fixe-haussman.md`.
  - L'**import** lit le XML par `SafeXml`. Les identifiants BPMN deviennent `id_source`, et ce qui n'a pas de
    correspondance va dans « à décider ».
  - L'**export** produit le diagramme (BPMNDI) à partir de la géométrie des couloirs (`StepGrid`). Les applications
    passent dans une extension `ae`, ignorée par les autres outils.
  - Hors périmètre : compensation, transaction, erreur, escalade, chorégraphie. À l'import, ils sont dits « non
    repris ».
- **Existant** (EV-01, 0.11.0) : seule la **reconnaissance d'un BPMN dessiné dans draw.io** existe (`DrawioBpmn` :
  pool, couloir, tâche, passerelle, événement). Passerelles et événements y restent du dessin. Il n'y a aucun
  connecteur BPMN 2.0 XML. On reprend sa table de correspondance, et le reste est neuf.
- **Test d'aller-retour** : export puis import donnent des tables identiques à l'octet.

Le texte ci-dessous est celui du 04/12. Il reste valable pour la structure, les contrats de saisie, G3, le
déterminisme et le site lisible par double-clic.

## Contexte

- Le PO veut essayer une autre forme. Des sources déposées et des saisies en CSV sont agrégées par des scripts, qui
  produisent deux sites statiques, « tout » et « métier ». Ces sites s'ouvrent dans un navigateur, sans serveur.
- Les règles existent déjà, en C#, dans `AeTool.Core` et `AeTool.Connectors` (environ 11 000 lignes testées) :
  - le métamodèle et la transcription ;
  - les imports Archi, classeur, catalogue et draw.io ;
  - la similarité unique (010) ;
  - les couloirs (`StepGrid`), le parcours d'une donnée, l'impact, la notation ;
  - les contrôles du catalogue ;
  - les projections « métier » (012, 024, 025) ;
  - le maître d'une donnée (EV-23, en cours).
- Critère G7 : Python de la bibliothèque standard, aucun appel extérieur. Critère G3 : le site « métier » ne
  **contient** pas l'infrastructure.

## Décision

1. **Le cœur existant fait les règles ; Python orchestre et publie.** On ne réécrit pas les règles en Python.
   - Un exécutable en ligne de commande, `aetool-agreger`, est construit sur `AeTool.Core` et `AeTool.Connectors`. Il
     n'a aucun paquet (006), et il est publié en un seul fichier autonome comme l'exe portable (022).
   - Python, bibliothèque standard seule, porte le reste :
     - l'ordre des étapes (`run_all.py`) ;
     - la vérification des fichiers de saisie ;
     - la table « à décider » ;
     - la construction des deux sites (`build_site.py`) ;
     - les tests de l'essai (G1, G3).
   - **Pourquoi** :
     - réécrire 11 000 lignes de règles coûte quatre fois plus (voir Coût) ;
     - surtout, cela ferait **deux vérités** : chaque correction de `main` (EV-20, EV-22, EV-23…) serait à refaire à
       la main dans la branche, et l'essai ne comparerait plus la forme, mais deux moteurs ;
     - l'essai porte sur la **forme** (fichiers, scripts, site sans serveur), pas sur le langage des règles.
   - ~ `[contestable]` Si le PO tient à du Python **seul**, c'est l'option B (Écarté), chiffrée à part.
2. **Ordre fixe des étapes**, chacune étant une sous-commande qui lit l'état de l'étape précédente
   (`normalise/etat.json`) :
   1. `archi` : le modèle Archi, puis `saisies/autres-noms.csv` ;
   2. `urbanisation` : le classeur, notations et TIME ;
   3. `catalogue` : données et flux, puis `saisies/maitres-donnees.csv` (rôle Maître, EV-23) ;
   4. `cmdb` : hébergement, export de fichier seulement (pas d'API REST : G7) ;
   5. `acces` : points d'accès et exposition, puis `saisies/acces-prive.csv` (023). L'étape suit EV-20 sur `main`.
   6. `dessins` : draw.io, avec `saisies/correspondances-dessins.csv` comme décisions (010, R1 à R4) ;
   7. `etapes` : `saisies/etapes-et-taches.csv`, par `CreationPlan`, comme un collage ;
   8. `socles` : échéances héritées. L'étape suit EV-22 sur `main`.
   9. `controles` : règles de qualité. Une règle **bloquante** arrête la chaîne avec sa phrase (G6) ; les autres vont
      dans « à décider ».
   10. `exporter` : les tables normalisées, pour chaque périmètre (point 4).
   - Une étape qui échoue arrête `run_all.py`, avec le nom de l'étape, le fichier et la ligne (G6).
3. **Contrats CSV des saisies.** UTF-8, séparateur `;`, première ligne d'en-tête. Chaque ligne porte `par` (qui) et
   `le` (date ISO), qui font l'historique (G4) avec l'historique Git.
   - `autres-noms.csv` : `objet ; autre_nom ; par ; le`.
   - `maitres-donnees.csv` : `donnee ; application ; mode (remplacer|ajouter) ; par ; le`.
   - `acces-prive.csv` : `adresse ; acces_prive (publié|à publier|non concerné) ; solution ; par ; le`.
   - `correspondances-dessins.csv` : `fichier ; page ; forme ; action (lier|créer|dessin) ; objet ; aussi_autre
     (oui|non) ; par ; le`.
   - `etapes-et-taches.csv` : `processus ; phase ; etape ; tache ; ordre ; par ; le`.
   - Désignation d'un objet : par son **identifiant**, ou par son nom exact quand celui-ci est unique. Un nom ambigu ou
     inconnu est une erreur qui dit la ligne : il n'y a **pas** de rapprochement approché dans les saisies.
   - La table `normalise/a-decider.csv` donne, pour chaque écart, **la ligne exacte à copier** dans la saisie qui le
     règle (G5).
4. **Le site « métier » ne contient pas l'infrastructure (G3), par construction.**
   - `exporter` écrit deux jeux de tables séparés, `normalise/tout/` et `normalise/metier/`. Le second est produit
     **depuis la projection « métier »** (012), avec les propriétés marquées retirées (024) et les seules valeurs
     dérivées nommées (025).
   - `build_site.py` construit chaque site depuis **son** jeu seulement. Le passage « métier » n'ouvre jamais
     `normalise/tout/`, ce qu'une garde du script vérifie.
   - Les deux sites vont dans deux dossiers, déposés à deux endroits aux droits distincts. Le site « tout » est en
     **diffusion restreinte**, comme le référentiel.
   - **Test de fouille**, écrit en Python sur les fichiers produits :
     - il établit, depuis `normalise/tout/`, la liste des identifiants, des noms et des valeurs marquées de tous les
       objets retirés au « métier » ;
     - il cherche chacune de ces chaînes dans **chaque octet** du site « métier » (HTML, SVG, scripts, index de
       recherche), en clair, échappée en HTML et encodée en URL ;
     - il exclut les noms identiques à celui d'un objet gardé (homonymes), ainsi que les chaînes de moins de 4
       caractères ;
     - **valeur retirée prise dans un texte gardé** (lot 6, ratifié le 07/12/2026). On retire la structure de
       l'infrastructure, pas un mot dans une phrase :
       - une valeur retirée (éditeur, version, VLAN…) qui apparaît **à l'intérieur** d'un texte gardé n'est pas une
         fuite. C'est le cas d'« Oracle » dans le protocole « Oracle Net » d'un flux ou dans une description ;
       - la même valeur, si elle forme **à elle seule** un champ (cellule d'une table, valeur JSON, attribut ou nœud
         de texte HTML entier), reste une fuite ;
       - chaque valeur ignorée est listée dans le rapport de la fouille, avec le fichier et le champ où elle figure,
         pour qu'une personne puisse la relire ;
     - **sans exception** pour les noms, autres noms et identifiants d'objets et de relations d'infrastructure : ils
       restent cherchés partout, y compris à l'intérieur d'un texte gardé. Seule l'exclusion des homonymes s'y
       applique ;
     - il est rouge si l'on construit le site « métier » depuis `normalise/tout/`.
5. **Déterminisme (G1).**
   - Les identifiants créés par l'outil (`id-` + GUID, en 8 endroits du cœur et des connecteurs) passent par un
     **générateur injecté**. Dans l'essai, il dérive l'identifiant d'un hachage de la clé de la source (fichier, page,
     forme ou ligne).
   - Partout ailleurs, `main` garde le GUID. C'est le seul changement du cœur, et il est neutre pour l'application.
   - Les sorties sont triées. La date de génération n'est écrite qu'en un seul endroit, `site/*/generation.txt`. Test :
     deux passages donnent des arborescences identiques à l'octet, hors ce fichier.
6. **Sites lisibles par double-clic, sans serveur.**
   - ◐ `[blind_spot]` L'interface Angular actuelle **ne peut pas** servir : elle est faite de modules JavaScript, que
     les navigateurs refusent en `file://`, et elle lit une API.
   - Les pages sont donc du **HTML généré**, avec des schémas en SVG (couloirs, chaîne de valeur, parcours) dessinés
     au moment de la construction, à partir des grilles du cœur (`StepGrid`).
   - Les scripts sont classiques, et les données incluses dans la page : pas de `fetch`, pas de module.
   - Les formes et les couleurs reprennent celles des écrans actuels, et les pages sont celles de Camille.
   - La recherche se fait sur un index propre à chaque site, inclus en script classique.
7. **Ce qui ne se transpose pas**, et que l'essai dit :
   - la saisie dans les vues (EV-18) ;
   - le circuit Proposé / Validé et les comptes, remplacés par la revue des fichiers de saisie dans Git ;
   - « Annuler », remplacé par Git ;
   - la protection par compte, remplacée par les droits de l'endroit où le site est déposé.
   - Les fonctions qui ne sont pas encore livrées sur `main` (EV-20 accès privé, EV-22 échéances) n'entrent dans
     l'essai **qu'une fois livrées sur `main`**. Elles y arrivent alors sans réécriture, puisque le cœur est commun.

## Conséquences

- **Coût de l'option retenue (A) : 75 à 120 k, soit 13 à 21 points.**

| Lot | Tokens |
|---|---|
| `aetool-agreger` : sous-commandes, lecture et vérification des saisies, `etat.json`, export par périmètre | 15 à 25 k |
| Générateur d'identifiants injecté (8 endroits), déterminisme, test des deux passages | 4 à 7 k |
| `run_all.py`, arrêt clair, « à décider » avec la ligne à copier, contrats CSV et vérification (Python) | 8 à 12 k |
| `build_site.py` : pages HTML et SVG (portefeuille, fiche, couloirs, chaîne, parcours, maître, impact, à décider, recherche), deux passages | 35 à 55 k |
| Test de fouille G3 et garde du passage « métier » | 4 à 6 k |
| Hydréane complet de bout en bout (G1 à G6), forme (Camille), revue (Colbert), recette | 9 à 15 k |
| **Total** | **75 à 120 k** |

- Le gros du coût est la construction des pages, qui reste la même quelle que soit l'option.
- Le PO devra arbitrer si l'essai réussit. Garder deux formes sur un même cœur coûte peu. Abandonner l'application,
  c'est abandonner la saisie en séance (EV-18) et la validation.

## Écarté

- **B. Tout réécrire en Python (règles comprises) : 190 à 300 k.** Il faudrait réécrire, en bibliothèque standard
  seule, sans les tests existants :
  - les imports Archi, classeur (lecture xlsx), catalogue et draw.io ;
  - le métamodèle et la transcription, la similarité ;
  - les couloirs, le parcours, l'impact, la notation ;
  - les contrôles et les projections 012, 024 et 025.
  Ensuite, chaque évolution de `main` est à refaire, et une fuite G3 peut venir d'une projection récrite qui diverge.
- **C. Servir l'interface actuelle à partir de réponses d'API figées** : elle ne s'ouvre pas en `file://` (modules),
  et il faudrait un serveur, ce qui contredit la demande.
- **D. Un seul site, avec un filtre dans le navigateur** : il contredit G3. L'infrastructure serait dans les fichiers.
