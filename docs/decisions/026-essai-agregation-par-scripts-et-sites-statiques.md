# 026 — Essai : un référentiel agrégé par scripts, publié en deux sites statiques

**État : Proposée, essai sur branche** (04/12/2026, demande du PO relayée par Haussman,
`note-branche-agregation-statique-haussman.md`). Rien de la branche `essai/agregation-statique` ne va sur `main` sans
décision du PO. L'application continue sur `main`.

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
