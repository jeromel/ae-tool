# 033 — Registre des décisions d'architecture (lot 1)

**État : Acceptée** (préconisations ratifiées par le PO le 12/12/2026). Sources :
- `shared/features/source-po-decisions-architecture-v2.md` (demande du PO) ;
- `shared/notes/note-registre-decisions-haussman.md` (analyse, arbitrage et consolidation) ;
- `shared/review/review-registre-decisions-colbert.md` (architecture, droits, migration, coût) ;
- `shared/review/review-registre-decisions-camille.md` (libellés et écrans, repris ici).

## Contexte

En atelier, un choix peut engager plusieurs projets sans comité ni calendrier. Celui qui saisit n'est pas toujours
celui qui a tranché. Le PO veut consigner en moins de deux minutes une décision, souvent **transitoire**, assortie
d'une orientation cible, sans projet, sans budget et sans cible choisie, puis la retrouver et la réexaminer.

Rien de cela n'existe dans l'outil. Le circuit Brouillon → Proposé → Validé approuve une saisie ; il ne consigne pas un
arbitrage. « Revu le » (032 §2) dit « regardé », pas « réexaminé ».

## Décision

### 1. Un enregistrement à part, hors du métamodèle

- Une décision est un enregistrement du produit : `Repository.Decisions`, à côté des scénarios et des notations. Ce
  n'est pas un type d'objet du métamodèle, et elle ne part pas dans Archi.
- **Pourquoi : la fermeture par construction.** `ReadScope.Project` construit le référentiel d'une vue en énumérant
  ce qu'il recopie, et `Decisions` n'y figure pas. Le registre est donc absent de toute vue, de tout aperçu et de tout
  export sans filtre à écrire. Comme type d'objet, il aurait fallu l'exclure à une dizaine d'endroits (points de vue,
  export vers Archi, recherche, compteurs, impact, matrices, fouille). Son statut serait aussi devenu une propriété
  éditable.
- **Règle durable** : on n'ajoute jamais `Decisions` à la liste de ce que recopie la projection sans une décision qui
  définisse sa valeur réduite (025).
- Il n'y a qu'un seul concept, la décision, avec son suivi intégré. Pas d'« engagement » ni d'« étude » séparés dans
  ce lot.

### 2. Le modèle

| Donnée | Règle |
|---|---|
| Identifiant | Généré au serveur, stable. La fiche a une adresse stable |
| Sujet, choix | Obligatoires, après nettoyage des blancs |
| Nature | Transitoire, cible, à préciser. Choix explicite à la création, sans valeur initiale. « À préciser » est une réponse |
| Statut | **piste** (non tranchée), **rapportée** (à confirmer), **actée**, **remplacée**, **annulée** |
| Motif, cadre, qui a tranché, réserves, date de la décision | Facultatifs. « Non renseigné » s'ils sont vides. La date et l'auteur de la décision sont indépendants de l'horodatage et du rédacteur |
| Cible | Pour une transitoire : un texte, ou la marque explicite « Cible à définir ». Aucun produit ni scénario requis |
| Réalisation | Inconnue (par défaut), envisagée, en cours, réalisée, abandonnée. On n'en déduit jamais le statut ni l'état du suivi |
| Suivi | Pilote (texte libre au lot 1 : une personne, une équipe ou une instance, avec ou sans compte ; « sans pilote » si le texte est vide après nettoyage des blancs), « Quand y revenir » (texte), date de revue, condition de sortie, signalé « à réexaminer », état (ouvert ou clos), justification de clôture |
| Liens | Zéro ou plusieurs objets et projets, par identifiant. Documents par `DocumentLinks` (032 §1), **sans** la case « visible dans les vues exportées » |
| Traçabilité | Créé et modifié par, horodatages du serveur, `Version`, successeur, historique des actions (chacune avec son auteur, sa date et son commentaire) |

### 3. Les règles du cœur

1. **Une piste n'est jamais présentée comme actée.**
2. **Toute décision rapportée entre dans « À confirmer »**, quelle que soit sa nature (revue de Camille, ratifiée).
3. **Acter, c'est consigner un arbitrage qui a eu lieu.**
   - Celui qui acte l'atteste explicitement : « J'atteste que cet arbitrage a eu lieu ».
   - Ce n'est pas un circuit d'approbation, et il n'y a pas de seconde signature.
   - Acter ouvre le suivi d'une transitoire. Pour les autres natures, le suivi est facultatif.
4. **À réexaminer** :
   - **Ce qui y entre** : les suivis ouverts dont la date de revue est antérieure ou égale à aujourd'hui, et ceux
     signalés à la main.
   - **Les dates** : des dates civiles, comparées sur une horloge qu'on peut remplacer dans les tests, au fuseau
     Europe/Paris.
   - **Une date inconnue ne vaut jamais retard** : elle range la décision dans « Sans date de revue ».
   - **Le texte de « Quand y revenir »** est un rappel pour un humain. Rien ne le détecte.
5. **Maintenir** exige un motif et un nouveau repère, une date future ou un événement. Sans date, la décision reste
   dans « Sans date de revue ».
6. **Clôturer le suivi** exige une justification ou un lien vers la preuve. La décision et ses réexamens restent
   consultables.
7. **Remplacer** désigne une décision actée, différente de celle qu'on remplace et sans former de cycle. Le suivi
   ouvert est repris par le successeur ou clos avec justification, dans la même transaction.
8. **Annuler** exige un motif et traite le suivi ouvert dans la même transaction. Une opération refusée ne laisse
   aucune écriture partielle.
9. **Corriger** une erreur matérielle est permis, avec l'avant et l'après dans l'historique. Changer un choix déjà
   acté passe par un remplacement.
10. **Aucune suppression physique** dans ce lot : on annule. Archiver un objet lié ne touche pas la décision, qui
    montre le lien comme « archivé ».
11. **Une solution transitoire réalisée peut garder son suivi ouvert.** L'existence d'une cible ou d'un projet ne clôt
    rien.

Ces règles sont dans le cœur (`AeTool.Core`), testées sans l'API.

### 4. Droits et fermeture

Les rôles existants suffisent :

| Geste | Rôle minimal |
|---|---|
| Lire le registre, une fiche, la section « Décisions » d'une fiche | Contributeur |
| Consigner, corriger, lier, ajouter un document, signaler « à réexaminer » | Contributeur |
| Acter, maintenir, remplacer, annuler, clôturer | Valideur |

« Maintenir » relève du valideur : maintenir un choix transitoire, c'est le décider à nouveau. Un bouton qu'on ne peut
pas utiliser n'est pas affiché, plutôt que désactivé.

**La fermeture, pièce par pièce** (recette D08) :
1. **Les routes `/api/decisions*`** exigent le rôle Contributeur (`AccessRules`). Un lecteur reçoit 403, même avec un
   identifiant.
2. **Dans une vue**, aperçu compris, ces routes répondent par `ScopeClosedException` (403), même pour l'administrateur
   en aperçu.
3. **La réponse d'un objet ne contient jamais ses décisions.** La section « Décisions » de la fiche fait son propre
   appel, `GET /api/decisions?objectId=…`. La route d'un objet est un instantané du manifeste d'export (029) : si elle
   portait les décisions, l'export les emporterait.
4. **La recherche d'objets ne renvoie aucune décision.** La recherche du registre est `GET /api/decisions?q=…`. Elle
   ignore la casse et les accents (`Text.Plain`), et porte sur le sujet, le choix, la cible et le nom des objets liés.
5. **L'historique d'une décision est rangé dans la décision**, et servi sur sa fiche seulement. Le journal général
   reçoit une ligne par action, avec la nature « décision », l'identifiant et l'action, **sans aucun texte libre** :
   ni sujet, ni choix, ni commentaire. Il est lisible par le valideur, et vide dans une vue (la projection ne le
   recopie pas).
6. **Les écritures portent sur l'état courant** : 400 si la requête porte `?etat=`.
7. **La sauvegarde JSON complète** (administrateur) contient les décisions.

### 5. Concurrence et double enregistrement

- **Chaque décision a sa `Version`**, un entier. C'est la première version de concurrence de l'outil.
  - Toute écriture et toute action envoient la version lue. Une version périmée reçoit un 409, sans rien écrire.
  - Le formulaire garde alors la saisie et propose de relire la décision.
- **Le POST de création porte un jeton** fourni par le formulaire. Un second envoi avec le même jeton rend la décision
  déjà créée, au lieu d'en créer une seconde.

### 6. Les écrans (revue de Camille)

**Les mots.**

| Pour | On écrit | Jamais |
|---|---|---|
| Le statut « proposition » | « piste, non tranchée », et « piste » dans les listes, en gris italique | « Proposition », trop voisin de « Proposé » |
| Le statut rapporté | « Rapportée, à confirmer », et « à confirmer » dans les listes | |
| Le statut acté | « Actée le 12/12/2026 », en texte. Le bouton est « Acter… » | la pastille verte ou la bannière de « Validé » ; le mot « Valider » |
| La liste et l'action de réexamen | « À réexaminer », « Réexaminer » | « À revoir », « Revoir » : « revu » reste aux objets (032 §2) |
| Qui relance | « Pilote », avec en aide « qui relance le sujet » | deux libellés pour un même champ |
| Quitter la saisie | « Annuler » | « Abandonner la saisie » |

**Un axe de moins sur la fiche.** Elle dit la nature, le statut et le suivi en une phrase sous le sujet, par exemple
« Transitoire · actée le 12/12/2026 · suivi ouvert, à réexaminer au cadrage… ». La réalisation va dans « Compte rendu
et suivi », replié. Elle ne s'affiche jamais à côté du statut, pour qu'« abandonnée » ne se lise pas comme
« annulée ».

**Le formulaire de saisie.** Un seul formulaire, sans assistant à étapes, utilisable au clavier.
- **Quatre gestes obligatoires** : le sujet, le choix, la nature, et la cible ou « Cible à définir ».
- **Pas de choix du statut.** Le statut suit le bouton :
  - « Enregistrer » donne « rapportée » ;
  - « Enregistrer et acter… » est affiché seulement à qui peut acter, et demande l'attestation ;
  - le lien « Ce n'est encore qu'une piste » fait de la saisie une piste, et la question devient « Que propose-t-on ? ».
- **Champs.**
  - Le facultatif est marqué en gris, sans astérisque.
  - Le motif tient sur une ligne qui s'agrandit à la frappe.
  - « Quand y revenir ? [texte] ou le [date] » se remplit sur une ligne.
  - « Éléments concernés » reprend la recherche d'objets existante. Depuis une fiche, l'objet est posé et se retire
    par ×.
  - « Ajouter un document » est un simple lien.
  - « Compte rendu et suivi » est replié, et rien n'y bloque l'enregistrement.
- **Comportement.**
  - En cas d'erreur, la saisie est gardée et le curseur va au premier champ invalide.
  - Si l'on change de nature, la cible saisie n'est jamais effacée : elle est repliée, avec « cible saisie,
    conservée ».

**La fiche d'un objet ou d'un projet.**
- Une section « Décisions (N) » suit « Documents ». Les choix en vigueur et les suivis ouverts viennent d'abord. Les
  décisions remplacées ou annulées sont repliées.
- « Consigner une décision » est un lien en tête de la section, pas un bouton de plus. Il n'est affiché qu'à qui peut
  saisir.
- Dans une vue, un aperçu ou un dossier exporté, la section n'existe pas, et rien ne signale son absence (§4).

**La fiche d'une décision.**
- Dans l'ordre :
  1. le titre et la phrase de statut ;
  2. le choix, le motif, la cible et « Quand y revenir » ;
  3. les éléments liés et les documents ;
  4. « Compte rendu et suivi », replié ;
  5. l'historique des réexamens.
- « Copier le lien » est un lien discret.
- **Après une action, pas de « Défaire ».** Une action attestée se corrige par une nouvelle action, que l'historique
  garde.

**Le réexamen** (maquette 3 du document du PO).
- Aucune action n'est présélectionnée.
- Les champs suivent l'action choisie, et les conséquences sont annoncées avant la confirmation.
- « Remplacer » cherche la décision qui remplace l'ancienne sans quitter la page.

**Le registre.**
- **Accès** : « Décider › Décisions », qui devient la quatrième entrée du groupe.
- **Bouton** : « + Consigner une décision » est le seul bouton plein.
- **Questions** : les vues rapides ne forment pas une partition. Ce sont des questions, comme dans la liste
  Applications (U21) : « Lesquelles sont à confirmer ? », « à réexaminer », « sans pilote », « sans date de revue »,
  « cible à préciser ». La question ouverte s'affiche en pastille, et les filtres posés sont amovibles.
- **Colonnes** : sujet, choix en vigueur (avec nature et statut dans la cellule), cible, prochain examen, et
  « Réexaminer » pour qui le peut. Une rapportée affiche « à confirmer » à la place du choix en vigueur.
- **Liste vide** : « Aucune décision ne correspond à ces critères · Effacer les filtres ».

**« À traiter »** (032 §2).
- Deux groupes : « Décisions à confirmer (N) » et « Décisions à réexaminer (N) ».
- Une ligne « Décisions incomplètes : … sans pilote · … sans date de revue · … cible à préciser · voir ».
- Aucun ⚠. Le total de l'Accueil ne compte pas les incomplètes.
- Chaque « voir » ouvre le registre avec la même question. **Un seul calcul** : les groupes, les compteurs et les
  listes appellent les mêmes fonctions du cœur (032 §2 point 6).

### 7. Stockage, migration et retour arrière

- **Le schéma passe de 12 à 13.** `Decisions` s'ajoute, vide par défaut. Il n'y a pas de transformation : un ancien
  fichier se relit avec un registre vide, et se réécrit en 13 (D10).
- **Garde contre un schéma plus récent.**
  - **Constat** : aujourd'hui, rien ne refuse un fichier écrit par une version plus récente. Un exe plus ancien
    ignorerait les décisions, puis les effacerait à la première écriture.
  - **Règle** : dès ce lot, un référentiel dont le schéma dépasse celui de l'exe s'ouvre en lecture seule. Un bandeau
    le dit, et toute écriture est refusée, en un seul point du chemin d'écriture de `Workspace`.
  - **Ce qui reste permis en lecture seule** : les lectures, la sauvegarde complète par l'administrateur (un
    téléchargement), les sauvegardes quotidiennes (une copie du fichier), et **la restauration d'une sauvegarde dont
    le schéma ne dépasse pas celui de l'exe**, puisque c'est la procédure de retour arrière elle-même.
- **Le retour vers 0.22 n'a pas cette garde.** La procédure est écrite dans la note de livraison et dans le guide :
  restaurer la sauvegarde faite avant la mise à niveau. Les décisions saisies depuis sont perdues, et la note le dit
  en toutes lettres.

### 8. Données de démonstration

- **Les décisions d'Hydréane arrivent par un fichier de « Tout importer »**, comme les trajectoires (031, précision 2).
  - Format : celui du référentiel.
  - Un second chargement remplace les décisions du fichier, sans les doubler.
  - Rien n'est injecté au démarrage.
- **Les cas réels du document du PO ne figurent nulle part**, ni leurs mots : pas de « SSO », d'« IAM », d'« OT », ni de
  produit réel. Le jeu porte, selon la revue de Camille :
  - la supervision industrielle (HYDROVISION), authentifiée temporairement sur l'Annuaire central, avec pour cible un
    annuaire du réseau industriel. Elle est sans pilote ;
  - les courriels du Centre de services IT, envoyés par le relais interne, avec pour cible la Messagerie collaborative.
    Elle est liée à PRJ-ITSM, et sa date de revue est passée ;
  - une décision rapportée de nature cible : « FINEO fait foi pour le Référentiel fournisseurs ». Elle montre qu'une
    décision ne change pas le modèle, puisque le rôle de maître (EV-23) reste à désigner sur la donnée ;
  - une décision remplacée avec son successeur, une piste et une annulée.

  Les cinq statuts se voient ainsi.
- **Les deux minutes se mesurent en recette, par le PO**, chronomètre en main, depuis la fiche d'HYDROVISION. Aucun
  test automatisé ne les mesure.

### 9. Les scénarios : 031b, puis le lot 2

- **Dans 031b (voie a)** :
  - la frise suit les feuilles retenues, c'est-à-dire les scénarios retenus sans variante retenue, quel que soit leur
    rôle ;
  - un tel scénario s'affiche « cible déduite, à confirmer », jamais « cible » seul.

  La déduction de la 031 §1 est gardée : seul son mot change.
- **Au lot 2 du registre** : l'intention explicite du scénario. Elle se pose par l'action de verdict d'une décision,
  qui est habilitée et motivée, avec « scénario retenu par cette décision » (recette T01 à T03). Cette saisie
  **modifiera** la 031 §1, qui dit que le rôle se déduit et ne se saisit pas. Le lot 2 aura sa propre décision.

Le PO avait ratifié « l'intention explicite dans 031b ». La consolidation de Haussman (32aaab5) la place au lot 2, et
met dans 031b la seule voie (a), qui suffit pour que la page ne dessine pas sur une règle fausse.

## Hors de ce lot

L'intention des scénarios (lot 2), les études, les fournisseurs, la veille, les données et l'IA. La décision « en
vigueur » au Métier, qui demanderait une valeur réduite (025). L'indicateur de dette dans les tableaux de bord : il
pourra aller à l'onglet Architecture, qui n'est pas exporté, jamais au Portefeuille exporté tant que le registre est
restreint.

## Coût

| Pièce | Tokens |
|---|---|
| Cœur : modèle, statuts, suivi, six actions en transaction, cycles, horloge ; tests | 10 à 14 k |
| Stockage : schéma 13, garde, `Version` et 409, jeton de création | 4 à 6 k |
| API : cinq routes, droits, fermeture dans les vues, recherche, 400 sur état projeté | 6 à 8 k |
| Formulaire de saisie | 10 à 14 k |
| Réexamen, fiche, registre, section de la fiche d'objet | 10 à 13 k |
| « À traiter » : deux groupes et la ligne des incomplètes | 2 à 3 k |
| Fichier de démonstration | 2 à 3 k |
| **Code** | **44 à 61 k** |
| Outillage, recette D01 à D10 et F01 à F04, reprises (+30 %) | 36 à 47 k |
| **Total** | **≈ 80 à 108 k** |

## Conséquences

- **L'outil consigne un arbitrage sans fabriquer de consensus.** Une décision rapportée reste « à confirmer » tant
  qu'un valideur ne l'a pas actée.
- **La dette se lit sans saisie de plus.** Les décisions transitoires actées dont le suivi reste ouvert forment son
  inventaire.
- **Rouges attendus**, en plus de la recette :
  - un lecteur reçoit 403 par identifiant, par recherche et par `objectId` ;
  - une vue ou un aperçu répond 403, même pour l'administrateur ;
  - la réponse d'un objet ne contient aucune décision, et un export de vue n'en contient aucune trace (fouille sur
    le sujet d'une décision) ;
  - une version périmée reçoit un 409 sans écriture ;
  - un remplacement en cycle est refusé sans écriture partielle ;
  - une date de revue vide ne compte jamais dans « À réexaminer » ;
  - un schéma 14 s'ouvre en lecture seule ;
  - une rapportée de nature cible est dans « À confirmer ».
- **Risque.** Les textes libres peuvent tout contenir, adresses internes comprises. Ils ne sortent pas tant que le
  registre est restreint. L'ouvrir à une vue demandera une valeur réduite, jamais le texte.
