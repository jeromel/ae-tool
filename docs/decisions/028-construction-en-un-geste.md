# 028 — Construire en un geste : un lanceur, une fenêtre pour les décisions, l'outil écrit les saisies

**État : Proposée** (07/12/2026, demande du PO, `shared/features/feature-construction-en-un-geste.md`). Elle complète
la 026 (chaîne `run_all.py`) et la 027 §8 (fichiers de saisie). À faire après le lot 6 de la refonte, avant les pages
(lot 2).

## Contexte

- Le PO ne veut jamais éditer de CSV. Il lance, une fenêtre lui pose les cas « à décider », il valide, et la chaîne
  repart et publie.
- La 027 §8 garde les fichiers de saisie comme mémoire des décisions. Ce qui change, c'est qui les écrit.
- G7 : Python de la bibliothèque standard, aucun téléchargement, aucun appel extérieur.

## Décision

### 1. Trois pièces séparées, et la fenêtre ne décide rien

| Pièce | Rôle | Ce qu'elle ne fait pas |
|---|---|---|
| **La chaîne** (`run_all.py`, existant) | Construit, publie, et écrit `a-decider.json` : un cas par ligne, avec son identifiant stable, la ligne de la source, les candidats déjà calculés et les choix permis | Elle n'ouvre aucune fenêtre |
| **L'écrivain de saisies** (`saisies.py`, existant, plus une fonction `ajouter`) | Transforme une réponse en lignes de saisie conformes au contrat `contrats/saisies/` | Il ne lit pas l'écran |
| **La fenêtre** (`fenetre.py`, tkinter) | Montre les cas, recueille les choix, appelle l'écrivain, relance la chaîne | Elle ne calcule ni candidat ni règle |

- Toute la logique reste testable sans écran : `a-decider.json` et l'écrivain se testent comme le reste de la chaîne.
  La fenêtre n'est qu'un affichage, testé par un essai manuel et un test qui la pilote sans l'afficher.
- **Identifiant de cas** : un hachage de la source, de la clé de la ligne et de la nature du cas. Un cas tranché ne
  revient pas. Un cas « plus tard » revient au lancement suivant, avec le même identifiant.

### 2. Le lanceur

- **Windows : `construire.cmd`**, pas `.ps1`. Un double-clic sur un `.ps1` l'ouvre dans le bloc-notes, et la politique
  d'exécution de PowerShell bloque souvent les scripts sur un poste d'entreprise. Un `.cmd` se lance au double-clic
  partout. Il cherche `py -3`, puis `python`, et appelle `construire.py`.
- **Linux : `construire.sh`**, qui appelle `python3 construire.py`.
- `construire.py` trouve le moteur et le dossier du projet **par rapport à son propre emplacement**. Il n'y a aucun
  argument à taper.
- **Sans tkinter** (Python embarqué, ou paquet `python3-tk` absent sous Linux), il passe en `--sans-dialogue` et le
  dit en une phrase. Il n'installe rien.

### 3. Le déroulé

1. Premier passage de la chaîne.
2. Si `a-decider.json` est vide, publier et ouvrir le site, ou le dossier `publie/` tant que le site n'existe pas.
3. Sinon, la fenêtre liste les cas un par un :
   - la ligne de la source ;
   - les candidats ;
   - les choix **lier à… / créer / garder comme dessin / plus tard**, plus les deux autres natures de cas (C5) :
     maître d'une donnée sans maître, et propriété libre « visible au métier » ou non.

   Rien n'est choisi par défaut, et « Valider » reste grisé tant qu'aucun cas n'est tranché.
4. « Valider » écrit les réponses, puis relance la chaîne. « Plus tard » n'écrit rien.
5. **La boucle s'arrête** quand un tour ne tranche aucun cas. Une relance qui fait apparaître de nouveaux cas, par
   exemple ceux d'un objet créé, rouvre la fenêtre. Sinon, la chaîne publie et s'arrête.
6. Un arrêt de la chaîne (fichier illisible, moteur absent, règle bloquante) s'affiche dans la fenêtre avec sa phrase
   G6. La pile d'appels va dans `journal/construire.log`, jamais à l'écran.

### 4. Écrire les saisies

- **Ajout seulement.** L'écrivain ajoute des lignes en fin de fichier. Il ne modifie ni ne retire jamais une ligne
  existante. La 027 §8 point 5 devient : « le script ne **modifie** jamais une ligne écrite ». L'administrateur peut
  toujours corriger à la main.
- `par` est l'utilisateur de la session du poste (`getpass.getuser()`), `le` la date du jour. Rien ne sort du poste.
- **Écriture atomique.** L'écrivain écrit dans un fichier temporaire du même dossier, puis le renomme. C'est la même
  règle qu'`AtomicFile` dans le moteur. Une coupure ne laisse pas de fichier à moitié écrit.
- Les lignes écrites passent par le contrat de leur fichier **avant** l'écriture. Une réponse que le contrat
  refuserait n'est pas écrite. La fenêtre le dit.

### 5. dbt : non

- La chaîne ne transforme pas du SQL. Elle appelle le moteur et des scripts Python. dbt n'aurait rien à exécuter.
- dbt et son adaptateur s'installent avec une trentaine de dépendances, ce qui demande des téléchargements et
  contredit G7.
- dbt ne pose aucune question à l'utilisateur, alors que c'est le besoin.
- On ne rouvre la question que si les tables publiées partent un jour dans un entrepôt SQL. Ce serait alors pour la
  partie aval, pas pour la construction.

### 6. Hors champ

- Pas de saisie libre dans la fenêtre (nom, description, propriétés). Les corrections ponctuelles restent un fichier
  pour l'administrateur (feature, contraintes).
- Pas de serveur web local pour la fenêtre : il faudrait un port ouvert sur le poste, et tkinter suffit.

## Coût

| Pièce | Tokens |
|---|---|
| `construire.cmd`, `construire.sh`, `construire.py` (recherche de Python et du moteur, repli sans tkinter) | 3 à 5 k |
| `a-decider.json` dans la chaîne : identifiant stable, candidats, choix permis, trois natures de cas | 4 à 7 k |
| Écrivain : ajout, écriture atomique, contrôle par le contrat | 3 à 5 k |
| Fenêtre tkinter : liste, détail d'un cas, choix, validation, affichage des arrêts G6 | 8 à 12 k |
| Boucle de relance et arrêt, journal | 2 à 4 k |
| Tests (sans écran) et recette Hydréane (27 cas, 3 tranchés, 24 reposés) | 4 à 6 k |
| **Total** | **≈ 24 à 39 k**, soit 3 à 5 points |

L'essai sous Windows par le PO est hors de ce compte.

## Conséquences

- Le chemin ordinaire ne passe plus par un éditeur de CSV. Les fichiers de saisie restent lisibles et versionnables.
- `a-decider.json` devient une interface de la chaîne. Il a son contrat dans `contrats/`, comme les tables.
- Risque : tkinter absent ou mal rendu sur un poste verrouillé. Le repli `--sans-dialogue` garde la chaîne
  utilisable, et la recette Windows du PO le vérifie.
