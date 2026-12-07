# 028 — Construire en un geste : tout construire, corriger dans le site « tout », une veille relance la chaîne

**État : Acceptée** (ratifiée par le PO le 07/12/2026, version révisée, précision S4 comprise). Elle suit la demande du PO et sa révision du même jour

**Abandonnée par la [029](029-recentrage-application-et-points-de-vue.md) (07/12/2026)**, avant toute ligne de code : la saisie reste dans l'application.
(`shared/features/feature-construction-en-un-geste.md`, section « Révision du PO »). Elle complète la 026 (chaîne
`run_all.py`) et la 027 §8 (fichiers de saisie). Elle se fait après le lot 6 de la refonte, avant les pages (lot 2).


## Contexte

- Le PO ne veut jamais éditer de CSV. Il construit tout d'abord, puis il corrige ou complète **sur un écran du site
  « tout »**. « Valider » produit un fichier de saisie, et la chaîne repart.
- Le site est statique, ouvert en `file://`. Il ne peut ni lancer un programme ni écrire où il veut.
- G7 : Python de la bibliothèque standard, aucun téléchargement, aucun appel extérieur.
- La première version (fenêtre tkinter) est remplacée. Le lanceur, l'ajout seulement (027 §8.5) et l'écart de dbt
  restent.

## Décision

### 1. Les pièces

| Pièce | Rôle |
|---|---|
| **La chaîne** (`run_all.py`) | Construit et publie. Écrit aussi les cas « à décider » comme donnée du site (`a-decider.js`), avec un identifiant stable par cas (hachage de la source, de la clé et de la nature) |
| **L'écran « À décider et corriger »** (site « tout » seulement) | Liste les cas : écarts, données sans maître, propriétés jamais classées. Sur chaque fiche, « corriger » : nom, description, autre nom, maître. Les propriétés tenues par une source « fait foi » n'y sont pas proposées (017 §1, 027 §8.4). « Valider » produit **un** fichier de saisie |
| **La veille** (`construire.py`, lancé par `construire.cmd`) | Construit, ouvre le site, puis attend un fichier. Elle le contrôle, ajoute ses lignes à `saisies/`, relance la chaîne et signale au site qu'il peut se recharger |

L'écran ne calcule ni candidat ni règle. Il montre ce que la chaîne a calculé et il met en forme la réponse.

### 1 bis. Deux modes : « Corriger » sur le poste du PO, « Proposer une correction » partout ailleurs

- **Les dossiers publiés ne contiennent jamais le jeton.** `publie/tout/` et `publie/metier/` sont diffusables tels
  quels, sans rien à retirer.
- Le jeton et `etat.js` sont écrits **hors de `publie/`**, dans `poste/` (à côté du projet). La page essaie de charger
  `poste/poste.js` par une balise `<script>`.
  - **Présent** (site construit sur le poste du PO) : mode « Corriger ». La page a l'écran « À décider et corriger »,
    porte le jeton et se recharge.
  - **Absent** (site diffusé, « tout » ou « métier ») : mode « Proposer une correction ». Sur la fiche, la page produit
    un fichier `ae-proposition-<date-heure>.csv` à envoyer au PO, avec un champ « proposé par », obligatoire, qui
    devient `par`. Ce fichier n'a pas de jeton. Il n'est pris que si le PO le dépose dans `saisies/entrantes/` (§3).
- **Au « métier »**, une proposition ne porte que sur ce que le « métier » voit : nom, description, autre nom, maître
  d'une donnée, et seulement les objets présents au « métier ». La liste « À décider » n'y figure pas, car elle cite
  des objets d'infrastructure.
- C'est le circuit des contributions (S4) : sans compte ni droit à gérer, tout passe par le PO.

### 2. Du site au dossier : écriture directe si Edge la permet, téléchargement sinon

1. **Écriture directe.** L'API d'accès aux fichiers des navigateurs Chromium (`showDirectoryPicker`) est l'essai à
   faire en premier.
   - Le PO choisit **une fois** le dossier `saisies/entrantes/`. Le navigateur garde l'autorisation et y écrit le
     fichier à chaque « Valider ».
   - Deux incertitudes, à lever par un essai sur l'Edge du PO **avant** le reste (≈ 1 à 2 k) :
     - que l'API soit ouverte en `file://` ;
     - qu'une stratégie de l'entreprise ne bloque pas l'écriture de fichiers par les pages.
   - L'autorisation peut aussi être redemandée à chaque ouverture du navigateur. C'est un clic, acceptable.
2. **Téléchargement, à défaut.** « Valider » enregistre `ae-saisie-<date-heure>-<n>.csv` dans le dossier de
   téléchargement, et la veille surveille aussi ce dossier.
3. Le navigateur n'écrit **jamais** dans `saisies/`. Il dépose dans `saisies/entrantes/` (ou dans le dossier de
   téléchargement). Seule la veille ajoute à `saisies/`, après contrôle.

### 3. La sécurité de la veille

- **Aucun port, aucune socket.** La veille regarde deux dossiers toutes les deux secondes (`os.scandir`, bibliothèque
  standard). Elle ne parle à rien d'autre que le système de fichiers et le moteur local.
- **Le dossier de téléchargement est le point faible.** N'importe quelle page web peut y déposer un fichier. La veille
  n'y prend donc qu'un fichier :
  - au nom attendu (`ae-saisie-*.csv`) ;
  - de moins de 1 Mo ;
  - qui porte le **jeton de la construction en cours**. La chaîne tire ce jeton au hasard à chaque construction
    (`secrets`), et l'écrit dans le site local et dans la veille. Une page extérieure ne peut pas le lire. Un fichier
    sans le bon jeton est refusé.
- **Dans `saisies/entrantes/`**, un fichier est pris sans jeton. Le déposer là est un acte du PO : c'est le circuit
  des contributions (S4, §1 bis). Un chef de projet envoie sa proposition, le PO la dépose ou non. Le journal de la
  veille note le fichier, son `par` et l'heure du dépôt.
- **Tout fichier passe par le contrat de sa saisie** (027 §8.6) avant qu'une ligne soit ajoutée. Une colonne inconnue,
  une valeur hors liste ou une ligne ambiguë le font refuser **en entier**. Il est déplacé dans
  `saisies/entrantes/refusees/`, avec un fichier `.motif.txt` à côté. Rien n'est ajouté à moitié.
- **Une valeur qui commence par `=`, `+`, `-` ou `@` est refusée.** Ouverte dans Excel, une saisie ou une table publiée
  pourrait sinon exécuter une formule.
- **Une seule veille à la fois**, par un fichier verrou dans le projet. Fermer la fenêtre de console arrête la veille.
- Le fichier pris est déplacé dans `saisies/entrantes/traitees/`. Il n'est jamais lu deux fois.

### 4. Le rechargement du site

Une page en `file://` ne peut pas interroger un fichier (`fetch` y est refusé). La chaîne écrit donc
`publie/tout/etat.js`, qui contient l'identifiant de la construction. La page recharge ce script toutes les deux
secondes, par une balise `<script>` qui fonctionne en `file://`. Quand l'identifiant change, la page se recharge.
Pendant la construction, elle affiche « construction en cours ».

### 5. Ce qui ne change pas de la première version

- **Lanceur `construire.cmd`, pas `.ps1`.** Un double-clic sur un `.ps1` l'ouvre dans le bloc-notes, et la politique
  d'exécution le bloque souvent. `construire.sh` sous Linux. Python, le moteur et le projet se trouvent par rapport au
  script. Aucun argument à taper.
- **L'outil ajoute des lignes de saisie, sans jamais en modifier une** (027 §8.5, amendé). `par` est l'utilisateur
  de la session (`getpass.getuser()`) et `le` la date. L'écriture est atomique : un fichier temporaire, puis un
  renommage.
- Un arrêt de la chaîne s'affiche **dans le site** (page d'état) avec sa phrase G6. La pile d'appels va dans
  `journal/construire.log`.
- `--sans-veille` construit une fois et s'arrête, pour un serveur ou la CI.
- **dbt : non.** Il n'y a pas de SQL à exécuter. Son installation compte une trentaine de dépendances à télécharger
  (contre G7). On ne le reverrait que pour un entrepôt SQL en aval.

### 6. Le site « métier »

- Il n'a ni l'écran « À décider et corriger », ni `a-decider.js`, ni le jeton, ni `etat.js`. Il a seulement
  « Proposer une correction », limité à ce qu'il montre (§1 bis).
- Le test de fouille de la 026 le vérifie. `a-decider`, le jeton et les noms des objets d'infrastructure ne figurent
  nulle part dans `publie/metier/`, ni le jeton dans `publie/tout/`.

## Coût

| Pièce | Tokens |
|---|---|
| Essai de l'écriture directe sous Edge en `file://`, à faire en premier | 1 à 2 k |
| `a-decider.js` et jeton dans la chaîne | 3 à 5 k |
| Écran « À décider et corriger » et « corriger » sur la fiche (Angular), production du fichier, écriture directe ou téléchargement | 14 à 22 k |
| Veille : deux dossiers, jeton, contrat, refus entier, verrou, ajout atomique, relance | 6 à 9 k |
| Rechargement (`etat.js`) et page d'état des arrêts | 2 à 3 k |
| Lanceurs `construire.cmd` et `construire.sh` | 2 à 3 k |
| Mode « Proposer une correction » (site diffusé, « tout » et « métier ») et `poste/` hors de `publie/` | 3 à 5 k |
| Tests (veille sans navigateur, fouille du « métier » et du jeton) et recette Hydréane | 5 à 8 k |
| **Total** | **≈ 36 à 57 k**, soit 5 à 7 points |

C'est environ 13 à 18 k de plus que la fenêtre tkinter, car l'écran vit dans le site et la veille doit se défendre
du dossier de téléchargement. L'essai sous Windows par le PO est hors de ce compte.

## Conséquences

- On décide sur la fiche, avec les voisins et les candidats sous les yeux.
- Le site construit sur le poste du PO devient un lieu de saisie. Les sites diffusés n'en sont pas un : ils proposent,
  et le PO décide. Comme le jeton vit hors de `publie/`, on peut diffuser le site sans précaution.
- Risque : le dossier de téléchargement, couvert par le jeton, le nom, la taille et le contrat. Si l'écriture directe
  marche sous Edge, ce dossier n'est plus surveillé du tout. C'est la raison de faire l'essai en premier.
