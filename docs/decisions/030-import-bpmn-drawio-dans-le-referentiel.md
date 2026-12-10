# 030 — Un processus dessiné en BPMN dans draw.io se charge dans le référentiel

**État : Acceptée** (ratifiée par le PO le 10/12/2026 : une seule source de dessin par processus, Archi ou un BPMN draw.io, point 5) (10/12/2026, demande du PO, `shared/features/feature-import-drawio-bpmn.md`). Elle change le choix
de `DrawioBpmn.cs`, selon lequel « le détail d'un BPMN ne charge pas le référentiel ». Elle reste sur le métamodèle
configurable de `main` (029 §4). Elle se fait après le lot 3 de la 029.

## Contexte

Le PO dessine un processus dans draw.io, avec la bibliothèque BPMN. L'import doit en faire un processus du référentiel
(étapes, ordre, conditions, acteurs, passerelles, événements, données), et pas seulement un dessin.

## Ce qui existe sur `main`, et ce qui manque

| BPMN | Sur `main` | Manque |
|---|---|---|
| Pool | Type `processus`. Plusieurs pools : `organisation` | Rien |
| Tâche | **Étape** : un `processus` composé par le processus de tête (EV-13). Elle est reconnue par la forme (`mxgraph.bpmn.*`), jamais par son contenu (017 §4) | Rien. Le type est le même, mais il faut changer ce que propose l'import (point 1) |
| Sous-processus, groupe | **Phase** : un processus composé qui a ses propres étapes (EV-13) | Rien |
| Couloir | Affectation acteur → étape, déjà **déduite d'un couloir** par l'import draw.io (`DrawioImporter`, `cellId` avec `>`) | Proposer `acteur` ou `organisation`, et non plus `role` |
| Flux de séquence | Relation `declenchement` (rôle enchaînement), avec la rupture | **`condition`**, une propriété de la relation (point 2) |
| Passerelle | Types `jonction-et` et `jonction-ou` (Junction d'ArchiMate), rangés en **fond de carte** et toujours laissés en dessin | Les faire **entrer dans l'enchaînement**, avec leur nature (point 3) |
| Événement de début ou de fin | Types `evenement-*`. La vue en couloirs lit déjà l'événement qui déclenche une étape (`StepGrid`) | Lire aussi l'événement de fin (une étape déclenche un événement) |
| Objet de données | Accès étape → donnée, avec son sens (`AccessType`) | Déduire le sens du sens de la flèche (point 1) |
| Flux de message entre pools | Relation `flux` entre organisations | Rien |
| Annotation citant une application | Relation `service`, application → étape (outil) | Rapprocher par nom, sur proposition (point 1) |
| Ordre | `StepGrid.Order` : un tri topologique. L'ordre n'est « complet » que si les étapes forment **une seule ligne** | **Les branches** : avec une passerelle, le processus passe aujourd'hui pour « non ordonné » (point 4) |
| Second import | `DrawioMemory` retient la page et compare au dessin précédent (EV-05) | Proposer le retrait d'une étape ou d'un enchaînement disparu du dessin (point 5) |

## Décision

1. **`DrawioBpmn` change de correspondance** pour une page reconnue comme BPMN :

   | BPMN | Proposition par défaut |
   |---|---|
   | Tâche | créer l'étape, composée par le processus de la pool |
   | Couloir | lier ou créer l'acteur ou l'organisation, puis l'affecter aux étapes du couloir |
   | Flux de séquence | créer `declenchement`, avec le libellé de la flèche dans `condition` |
   | Passerelle | créer la jonction (point 3) |
   | Objet de données | lier ou créer la donnée. Une flèche donnée → tâche donne `lecture`, tâche → donnée donne `écriture` |
   | Annotation reliée à une tâche | proposer l'application la plus proche par nom (`CreationPlan.Closeness`, mode Proposition). On ne lie jamais sans que le PO valide |

   - Le choix reste sur l'écran d'import d'EV-05 : lier, créer ou garder comme dessin. Seul le **défaut** change : on
     crée ce qui manque.
   - Le dessin reste aussi une vue du référentiel, comme pour tout import draw.io.
   - Ce qui est importé arrive « Proposé » (ménage M1 : les imports restent à valider).
2. **`condition`** est une propriété de la relation d'enchaînement : un texte libre (« dossier complet », « sinon »).
   Elle s'ajoute au métamodèle livré et se pose par mise à niveau sur un référentiel existant (`Upgrade`). Ce n'est
   qu'une donnée.
3. **Les passerelles entrent dans l'enchaînement.**
   - Exclusive → `jonction-ou` ; parallèle → `jonction-et` ; inclusive → `jonction-ou`, avec `passerelle.nature` =
     `inclusive`.
   - Les deux types perdent le rôle « fond de carte » dans le métamodèle livré, et `declenchement` est permis vers et
     depuis eux.
   - Pas de nouveau type : l'aller-retour avec Archi reste natif (Junction et/ou).
4. **L'ordre accepte les branches** (`StepGrid`).
   - Le rang d'une étape est la longueur du plus long chemin depuis le début. Des étapes de même rang sont dans des
     branches parallèles.
   - `StepColumn.Next` devient une liste de passages, chacun avec sa `condition`.
   - Un retour en arrière (« sinon, revenir à la saisie ») est un passage marqué « retour », pas une boucle qui casse
     l'ordre.
   - Le processus est « ordonné » si chaque étape est atteinte depuis un début et mène à une fin.
   - **La vue en couloirs** garde une colonne par étape, dans l'ordre des rangs. Une passerelle est une colonne
     étroite qui porte ses conditions (« dossier complet → Contrôler ; sinon → Relancer »). Les branches se lisent par
     ces libellés. Ce n'est pas un dessin BPMN en deux dimensions : celui-là reste la vue importée.
5. **Second import d'un processus connu.**
   - Les étapes et enchaînements **nouveaux** sont proposés.
   - Ceux qui ont **disparu** du dessin sont proposés au **retrait**, jamais retirés en silence.
   - Ce qui n'a pas changé n'est pas reposé.
   - **Processus venu d'Archi** (le cas de Hydréane) : un ajout est permis et part dans « Pas encore dans Archi »
     (`ArchiPending`). Un retrait est refusé, avec « à retirer dans Archi », puisque Archi reste maître de ce qu'il a
     apporté (014, gardée par la 029). Le PO choisit donc, pour un processus donné, où il le dessine.

## Hors champ

- L'export inverse (processus → BPMN draw.io) reste au programme du métamodèle fixe (029 §4).
- Les éléments BPMN rares (minuterie, signal, compensation, sous-processus d'événement) sont gardés comme dessin, et
  le compte rendu les liste.

## Coût

| Pièce | Tokens |
|---|---|
| `DrawioBpmn` et `DrawioImporter` : nouvelle correspondance, défaut « créer », couloirs vers acteur ou organisation, sens des données, annotations proposées | 9 à 14 k |
| `condition` et passerelles dans le métamodèle livré, mise à niveau, transposition Archi | 2 à 4 k |
| `StepGrid` : rangs, branches, passages avec condition, retours, événement de fin | 6 à 9 k |
| Vue en couloirs : colonne de passerelle, conditions, retours | 4 à 7 k |
| Second import : retraits proposés, refus sur un processus d'Archi | 3 à 5 k |
| Tests et recette (facturation : 2 couloirs, 6 tâches, 1 passerelle, 1 donnée ; second import avec une tâche de plus) | 3 à 5 k |
| **Total** | **≈ 27 à 44 k**, soit 4 à 6 points |

## Conséquences

- Un processus peut naître dans draw.io et vivre dans le référentiel. Les points de vue Métier et Projet le montrent
  comme un processus venu d'Archi.
- Les branches profitent aussi aux processus venus d'Archi : un processus avec une jonction cesse d'être « non
  ordonné ».
- **Risque** : un dessin BPMN libre (flèches qui se croisent, tâches hors couloir) donne un ordre ambigu. L'import le
  signale (« étape sans entrée », « étape sans sortie ») et ne devine pas.
