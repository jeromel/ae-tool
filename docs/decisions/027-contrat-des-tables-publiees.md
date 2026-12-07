# 027 — Contrat des tables publiées et correspondance des types du moteur

**État : Proposée** (05/12/2026, lot 0 de la refonte, décision 026). Elle complète le métamodèle fixe

**Restreinte par la [029](029-recentrage-application-et-points-de-vue.md) (07/12/2026)** : les §2 à §4 (correspondances) deviennent le vocabulaire des points de vue, et les §5 à §7 le format des tableaux exportés. Le §8 (fichiers de saisie) s'abandonne.
(`note-metamodele-fixe-haussman.md`, validé par le PO le 05/12/2026) et la relecture
`review-metamodele-fixe-colbert.md`.

## Contexte

- Le moteur porte une soixantaine de types d'objets (`MetamodelDefault`, `CatalogueModel`) et onze types de relations
  ArchiMate. Hydréane en utilise 34.
- Le métamodèle fixe est dans la langue de la méthode. Le lot 0 doit savoir, pour chaque type du moteur, dans quelle
  table il sort, et ce que chaque table contient, pour « tout » et pour « métier ».

## Décision

### 1. Règles générales

1. **Un objet sort dans `objets.csv`** (colonnes communes, point 3), **plus** une ligne dans la table de son type fixe.
2. **Un type du moteur sans équivalent fixe n'est pas perdu.**
   - Il sort dans `autres.csv`, avec `type_source`. C'est le type fixe **Autre** (« hors méthode »).
   - Il est lu sur la fiche, dans l'impact et dans l'exploration, et nulle part ailleurs.
   - C'est ce qui garde l'aller-retour avec Archi.
3. **Marque Infrastructure** :
   - un type fixe marqué est entièrement retiré du « métier » ;
   - un objet « Autre » est marqué si son type d'origine est de la couche technique ou porte le rôle `infrastructure` ;
   - une colonne marquée est retirée de sa table.
4. **Les propriétés sans colonne** vont dans `proprietes-libres.csv`. Au « métier », seules passent celles qui sont
   **classées non infrastructure** (024).
   - C'est plus strict que la 024, où une propriété importée et jamais classée passait en étant signalée. Le site
     statique ne doit rien **contenir** d'incertain (G3).
   - **Accepté** (ratifié par le PO le 05/12/2026) : une propriété libre jamais classée est retirée du « métier » par
     défaut. Elle n'y apparaît qu'une fois classée « visible ».
5. **Les propriétés de dessin** (`pos.*`, `processus.icone`) ne sortent pas. `pos.niveau` sert seulement à classer les
   regroupements, et `pos.order` donne `ordre`.

### 2. Correspondance des types d'objets

Les effectifs sont ceux d'Hydréane. ✱ marque un type fixe marqué Infrastructure.

| Type du moteur (concept ArchiMate) | Type fixe | Table | Règle |
|---|---|---|---|
| `zone` (Grouping), 19 | Zone, Quartier | `zones`, `quartiers` | `pos.niveau` 1 → zone, 2 → quartier ; sans niveau : celui qui contient d'autres regroupements est une zone |
| `bloc-fonctionnel` (ApplicationFunction), 29 | Bloc fonctionnel | `blocs-fonctionnels` | |
| `capacite` (Capability), 73 | Capacité | `capacites` | `capability.level` → `niveau` |
| `chaine-valeur` (ValueStream), 12 | Chaîne de valeur | `chaines-valeur` | |
| `processus` (BusinessProcess), 126 | Processus, Phase, Étape | `processus`, `phases`, `etapes` | Par position : sans parent → processus ; avec parent et des enfants → phase ; feuille → étape (même règle que `StepGrid`). Un processus fils d'une chaîne reste un processus |
| *(propriété `processus.taches`)* | Tâche | `taches` | Une ligne par tâche, dans l'ordre. Identifiant = hachage de l'étape et du rang |
| `evenement-metier` (BusinessEvent), 5 | Événement | `evenements` | Nature : début, fin ou intermédiaire, selon sa place dans l'enchaînement |
| `jonction-et`, `jonction-ou` (And/OrJunction) | Passerelle | `passerelles` | ET → parallèle, OU → exclusive |
| `role` (BusinessRole), 13 | Acteur | `acteurs` | nature = rôle |
| `acteur` (BusinessActor), 8 | Organisation, ou Acteur | `organisations`, `acteurs` | Organisation s'il est décomposé ou possède des applications ; sinon acteur, nature = usager. Une correction se fait dans `reclassements.csv` |
| `objet-metier`, `objet-donnees` (BusinessObject, DataObject), 44 + 27 | Donnée | `donnees` | Fusionnés. Un objet de données qui réalise un objet métier devient un **autre identifiant** de la même donnée (`autres-noms`, `id_source` gardé) |
| *(attributs du catalogue, `DataAttribute`)* | Attribut | `attributs` | |
| `artefact` (Artifact), 9 | Support | `supports` | |
| relation `flux` (Flow) entre applications | Flux | `flux` | **Une relation devient un objet** : elle porte des propriétés et des données |
| `flux-technique` (TechnologyProcess + sous-type) | Flux technique ✱ | `flux-techniques` | |
| `application`, `collaboration-applicative` (ApplicationComponent…), 52 | Application | `applications` | `type_source` garde la nuance |
| `service-applicatif` (ApplicationService), 50 | Service applicatif | `services-applicatifs` | |
| `interface-applicative` (ApplicationInterface), 8 | Point d'accès | `points-acces` | 023 |
| `interface-technique` (TechnologyInterface) avec `adresse-ip` | IP publique ✱ | `ips-publiques` | Sans `adresse-ip` : Autre ✱ |
| `noeud` (Node), 20 | Serveur ✱ | `serveurs` | Le sous-type « Partage de fichiers » → Partage ✱ (`partages-fichiers`) |
| `logiciel-systeme` (SystemSoftware), 11 | Socle ✱ | `socles` | |
| `equipement` (Device), 17 | Équipement ✱ | `equipements` | Le sous-type « Profil de poste » → Profil de poste ✱ (`profils-poste`) |
| `reseau` (CommunicationNetwork), 9 | Zone réseau ✱ | `zones-reseau` | `vlan.id` → `vlan` |
| `equipement-industriel`, `installation`, `reseau-distribution` (Equipment, Facility, DistributionNetwork), 8 + 6 + 2 | Équipement ✱ | `equipements` | `domaine` = OT, `type_source` garde la nuance |
| `lieu` (Location), 9 | Site | `sites` | Non marqué : le nom d'un site n'est pas un plan d'attaque. Ce qui y est installé l'est |
| `projet` (WorkPackage), 8 | Projet | `projets` | |
| *(scénarios du moteur, `Scenario`)* | Scénario | `scenarios` | |
| `jalon` (ImplementationEvent) ; *(étapes de trajectoire, `TrajectoryStep`)* | Jalon | `jalons` | Les étapes de trajectoire **sont** les jalons. Un `jalon` Archi isolé sort en jalon sans scénario |
| *(changements, `TrajectoryChange`)* | Changement | `changements` | ajout → créer ; retrait → retirer ; modification et remplacement → modifier (remplacement : `remplace_par`) ; il vise un objet **ou une relation** |
| `plateau` (Plateau), 2 ; `ecart` (Gap), 1 | Autre | `autres` | Remplacés par les jalons, mais gardés pour Archi |
| *(notation, `Assessment` et `Evidence`)* | Notation, Décision | `notations`, `decisions` | Une ligne de notation par preuve (critère) ; décision = décision retenue et justification |
| *(vues, `Diagram`)* | Vue | `vues`, `vues-elements` | |
| *(mémoire draw.io, `ExternalRefs` `drawio:…`)* | Correspondance | `correspondances` | |
| Motivation (Goal, Principle, Driver, Requirement, Outcome…), 20 | Autre | `autres` | Le métamodèle fixe ne les lit pas |
| `service-metier`, `fonction-metier`, `interaction-metier`, `collaboration-metier`, `interface-metier`, `contrat`, `representation`, `produit`, `ressource`, `plan-action`, `matiere`, `traitement-applicatif`, `interaction-applicative`, `evenement-applicatif`, `livrable`, `autre` | Autre | `autres` | Non marqués |
| `service-technique`, `fonction-technique`, `traitement-technique`, `interaction-technique`, `evenement-technique`, `collaboration-technique`, `chemin` | Autre ✱ | `autres` | Marqués (couche technique) |

**Types fixes sans type du moteur**, contrairement à ce que pensait la demande :
- **phase** : c'est un processus intermédiaire ;
- **événement** : `evenement-metier` ;
- **passerelle** : les jonctions ;
- **point d'accès** et **IP publique** : interfaces (023) ;
- **jalon** et **changement** : les trajectoires.

Ils ont tous un équivalent. Les seuls types **neufs**, sans aucun équivalent, sont **Tâche** (aujourd'hui une liste
dans une propriété) et la distinction **Organisation / Acteur**.

### 3. Colonnes communes

- **`objets.csv`** : `id ; type ; nom ; description ; cycle_de_vie ; statut_info ; source ; id_source ; type_source ;
  date_source ; proprietaire`.
  - Clé : `id`.
  - `type` est le type fixe (`application`, `etape`…).
  - `statut_info` : constaté, à confirmer, à définir, ou vide.
- **`relations.csv`** : `id ; type ; de ; vers ; statut_info ; source ; id_source ; type_source ; date_source`.
  - Clé : `id`.
  - `de` et `vers` désignent `objets.id`.

### 4. Correspondance des relations

Le type fixe d'une relation se lit sur **le type du moteur et les types fixes de ses deux extrémités**. Ce qui ne
correspond à rien sort en `lien`, avec `type_source`.

| Moteur | De → vers (types fixes) | Relation fixe | Table de propriétés |
|---|---|---|---|
| composition, agrégation | zone → quartier, quartier → bloc | `contient` | — |
| composition, agrégation | capacité → capacité ; organisation → organisation | `se-decompose` | — |
| composition, agrégation | processus → phase ou étape ; phase → étape | `se-compose` | — |
| composition, agrégation | chaîne → processus | `enchaine` | — |
| composition, agrégation, affectation | bloc → application | `range` | — |
| composition | application → point d'accès ; application → service | `a-pour-acces`, `expose` | — |
| déclenchement, flux | étape, événement ou passerelle → idem ; processus → processus dans une chaîne | `suit` | `relations-suit.csv` : `id ; condition ; rupture ; rupture_raison ; rupture_nature ; rupture_de ; rupture_vers` |
| accès | application → donnée | `tient` | `relations-tient.csv` : `id ; role` (maître, relais, consommateur ; EV-23) |
| accès | étape → donnée | `lit-produit` | `relations-lit-produit.csv` : `id ; sens` (lecture, écriture, les deux) |
| affectation | acteur ou organisation → étape ou processus | `intervient` | — |
| service | application ou service → étape ou processus | `outil` | — |
| service, réalisation | application ou processus → capacité | `sert` | — |
| réalisation | flux technique → flux ✱ | `realise` | `relations-realise.csv` : `id ; ordre` |
| réalisation | support → donnée | `materialise` | — |
| association | flux → donnée | `porte` | — |
| affectation, réalisation, composition | serveur → application ✱ ; serveur → socle ✱ ; application → socle ✱ ; partage → support ✱ | `heberge`, `porte-socle`, `repose-sur`, `stocke` | — |
| service | IP publique → point d'accès ✱ | `utilise-ip` | — |
| affectation | profil de poste → application ✱ | `accede` | — |
| tout autre cas | | `lien` | — |

✱ : la relation est marquée, puisqu'une de ses extrémités l'est.

**Sens** (lecture du lot 0, ratifiée le 07/12/2026). Chaque relation fixe a **un** sens, celui du tableau. Une source
qui écrit la relation dans l'autre sens (ArchiMate, en particulier) est lue en inversant `de` et `vers`. On n'inverse
jamais `suit` ni `enchaine` : leur sens est l'ordre. Lectures retenues :

| Moteur, de → vers | Relation fixe |
|---|---|
| association, donnée → flux | `porte`, inversée |
| affectation, application → bloc | `range`, inversée |
| réalisation, application → service | `expose` |
| service, socle → application | `repose-sur`, inversée |
| accès, processus ou phase → donnée | `lit-produit` (comme pour l'étape) |
| service, serveur → application | `heberge` |
| agrégation, serveur → socle | `porte-socle` |
| réalisation, objet de données → objet métier fusionné | retirée : elle est devenue l'autre nom |

Trois cas sortaient en `lien`. Ils sont tranchés à la recette du lot 0 (07/12/2026), pour le lot 1 :

| Moteur, de → vers | Devient | Pourquoi |
|---|---|---|
| toute relation, projet → capacité | relation fixe `sert`, projet → capacité | le métamodèle fixe : « un projet sert des capacités » |
| affectation, agrégation ou association, site → serveur, équipement ou partage de fichiers | **propriété** `serveurs.site`, `equipements.site` et `partages-fichiers.site` (nom du site), pas de relation | le site est une propriété du serveur, pas un objet |
| agrégation, composition ou association, zone réseau → serveur ou équipement ✱ | relation fixe `dans-zone`, serveur ou équipement → zone réseau, inversée | l'exposition (023) ; infrastructure, absente du « métier » |

Restent en `lien` pour l'instant : capacité → chaîne, serveur → serveur, acteur → acteur.

### 5. Tables par type, pour « tout »

Pour chacune : la clé est `id`, qui désigne `objets.id`. Une colonne qui désigne un objet est suffixée de son type
seulement en cas d'ambiguïté.
- `zones` : `id ; ordre ; couleur`
- `quartiers` : `id ; zone ; ordre ; couleur`
- `blocs-fonctionnels` : `id ; quartier ; ordre`
- `capacites` : `id ; parent ; niveau ; nature`
- `chaines-valeur` : `id`
- `processus` : `id ; declencheur ; resultat ; automatique`
- `phases` : `id ; processus ; ordre`
- `etapes` : `id ; processus ; phase ; ordre ; automatique ; automatique_libelle`
- `taches` : `id ; etape ; ordre ; nature`. Le texte de la tâche est son `nom` dans `objets.csv` (§1 point 1)
- `evenements` : `id ; processus ; nature ; declencheur`
- `passerelles` : `id ; processus ; nature`
- `acteurs` : `id ; nature ; organisation`
- `organisations` : `id ; parent ; niveau`
- `donnees` : `id ; categorie ; classification ; sensibilite ; personnelles ; duree_conservation ; pivot ; data_owner ;
  data_steward`
- `attributs` (le nom de l'attribut est son `nom` dans `objets.csv`, §1 point 1) : `id ; donnee ; nature ; personnel ; sensibilite ; application_source ; table_source ; champ_source`
- `supports` : `id ; nature`
- `flux` : `id ; de ; vers ; nature ; protocole ; chiffrement ; frequence ; mode ; ordre ; dependances`
- `applications` : `id ; code ; editeur ; origine ; criticite ; domaine ; besoin ; responsable_metier ; responsable_si ;
  support`
- `services-applicatifs` : `id ; application`
- `points-acces` : `id ; application ; adresse ; protocole ; exposition ; pour ; verifie_le ; acces_prive ✱ ;
  acces_prive_solution ✱`
- `sites` : `id`
- `notations` : `id ; application ; critere ; sous_critere ; note ; reference ; qui ; le`
- `decisions` : `id ; application ; verdict ; justification ; enjeu_patrimonial ; besoin ; le`
- `projets` : `id ; code ; statut ; nature ; debut ; fin`
- `scenarios` : `id ; projet ; hypothese ; statut ; part_de_scenario ; part_de_jalon`
- `jalons` : `id ; scenario ; ordre ; date ; statut`
- `changements` : `id ; jalon ; action ; cible_objet ; cible_relation ; remplace_par ; propriete ; valeur ; nom_nouveau ;
  note`. Une ligne par propriété modifiée.
- `vues` : `id ; origine ; fichier ; page ; auteur ; date ; jalon`
- `vues-elements` : `vue ; element ; x ; y ; largeur ; hauteur`. Clé : (`vue`, `element`).
- `correspondances` : `id ; fichier ; page ; forme ; mot ; decision ; objet ; aussi_autre ; par ; le`
- `autres` : `id ; couche_source ; infrastructure`
- Les tables ✱ (marquées en entier) :
  - `flux-techniques` : `id ; etape_technique ; format ; orchestration ; zone ; compte_service ; supervision`
  - `ips-publiques` : `id ; adresse`
  - `serveurs` : `id ; nature ; environnement ; site ; code ; perimetre_run`
  - `socles` : `id ; categorie ; editeur ; produit ; version ; fin_support ; fin_support_source`
  - `partages-fichiers` : `id ; serveur ; site`
  - `profils-poste` : `id ; population ; nombre_postes`
  - `zones-reseau` : `id ; vlan`
  - `equipements` : `id ; nature ; domaine ; site ; code ; sous_type`
- Tables de liens :
  - `autres-noms` : `id ; autre_nom`. Clé : (`id`, `autre_nom`).
  - `proprietes-libres` : `id ; cle ; valeur ; infrastructure`. Clé : (`id`, `cle`).
- Tables calculées (`calcule/`) :
  - `echeances` : `application ; echeance ; etat ; raison ; socles` ;
  - `ecarts` : `regle ; gravite ; objet ; detail ; ligne_a_copier ; fichier_saisie` ;
  - `qualite` : `regle ; gravite ; nombre`.
- `fraicheur` : `source ; fichier ; date_source ; lu_le ; lignes`.
- Chaque table a son contrat dans `contrats/<table>.json` : colonnes, type (texte, entier, date, oui/non, liste de
  valeurs), obligatoire ou non, sens, version.

### 6. Le contrat « métier »

`publie/metier/` a **son propre** jeu de contrats.
- **Tables absentes** : toutes les tables ✱.
- **Lignes absentes** :
  - dans `objets`, `autres` et `autres-noms`, celles des objets marqués ;
  - dans `relations`, les relations marquées, et celles dont une extrémité est absente ;
  - dans `vues-elements`, celles des éléments absents ;
  - dans `changements`, ceux qui visent un objet ou une relation absents ;
  - dans `proprietes-libres`, les clés non classées ou marquées.
- **Colonnes absentes** :
  - `points-acces` : `acces_prive`, `acces_prive_solution`, `verifie_le` ;
  - `autres` et `proprietes-libres` : `infrastructure` (toujours « non ») ;
  - `calcule/echeances` : `raison`, `socles`.
- **Colonnes propres au « métier »**, nommées par la 025 :
  - `points-acces.acces_distance` : « par l'accès privé » ou « non accessible à distance » ; vide pour un point
    exposé sur internet ;
  - `calcule/echeances` : `application ; echeance ; etat`, avec `echeance` vide si l'état est « échéance inconnue ».
- `serveurs.site` n'existe pas au « métier » (la table est absente), et `sites` n'y garde que les noms.
- Le test de fouille G3 (026, point 4) porte sur `publie/metier/` **et** sur le site « métier ».

### 7. Encodage

C'est celui de `review-metamodele-fixe-colbert.md`, §2 :
- UTF-8 avec BOM, séparateur `;`, guillemets à la RFC 4180, fin de ligne LF ;
- lignes triées par clé ;
- dates ISO 8601, `oui` et `non`, vide = inconnu.

### 8. Fichiers de saisie (`saisies/*.csv`)

Ce que les personnes saisissent à la main (objets, relations, propriétés, notations, autres noms, maîtres des données,
correspondances des dessins, reclassements, étapes et tâches, marque « visible au métier ») suit les règles suivantes
(07/12/2026, pour le lot 1) :
1. **Colonnes.** Un fichier de saisie reprend les colonnes de sa table publiée, plus `par ; le ; action`. `action`
   vaut `ajouter`, `modifier` ou `retirer`. `le` est une date ISO 8601.
2. **Désignation.** Un objet est désigné par son `id` ou, à défaut, par `type` et `nom`. Si `type` et `nom` désignent
   plusieurs objets, ou aucun, la ligne est **refusée** : elle va dans `qualite.csv`, avec le fichier et le numéro de
   ligne. On ne devine jamais.
3. **Ordre.** Les lignes s'appliquent par `le`, puis dans l'ordre du fichier. Deux lignes contraires sur le même objet
   à la même date sont refusées toutes les deux.
4. **Source.** Une saisie est une source comme les autres (`source` = `saisie`). Retirer un objet venu d'une autre
   source le masque dans les tables publiées. Il n'est pas supprimé de sa source. Le masquage figure dans
   `qualite.csv`, pour que le propriétaire de la source le reporte.
   - **Une saisie l'emporte sur la source** (017 §1 : l'outil est maître, rien n'est verrouillé parce qu'il vient
     d'Archi). Elle s'applique, avec un avertissement « à reporter dans la source » dans `qualite.csv`. Une
     modification d'une étape d'Archi ou de ses tâches s'applique donc, elle aussi.
   - **Seule exception :** une propriété tenue par une source déclarée « fait foi » (catalogue, CMDB ; 005, 017 §1).
     La saisie y est refusée et signalée, puisque la source la réécrirait au passage suivant.
5. **Le script ne réécrit jamais un fichier de saisie.** (028 : l'outil peut y **ajouter** des lignes, jamais en modifier une.) Il lit, publie et signale. Ce que les personnes ont écrit
   reste tel qu'elles l'ont écrit.
6. **Contrat.** Il y a un contrat par fichier de saisie, dans `contrats/saisies/`, de même forme que ceux des tables
   publiées. Une colonne inconnue refuse le fichier entier, avec un message qui la nomme.
7. **Encodage.** Celui du §7. Un fichier enregistré par Excel sans BOM, ou avec `,` comme séparateur, est accepté à la
   lecture, et le fait est signalé.
8. **Périmètre.** Les fichiers de saisie ne sont **jamais** publiés, ni au « tout », ni au « métier ». Seul leur effet
   l'est.

## Conséquences

- Le lot 0 produit ces tables **à la place** des tables génériques de `calcule/`. Celles-ci restent un état
  intermédiaire, non publié.
- Tests :
  - chaque table publiée respecte son contrat (colonnes, types, clés uniques, références existantes) ;
  - chaque type du moteur a une ligne de correspondance (un nouveau type sans ligne fait échouer le test) ;
  - G3 porte sur les deux jeux de contrats ;
  - deux passages donnent des fichiers identiques à l'octet.
- Coût : compris dans le lot 0 (026). Ces précisions ajoutent ≈ 4 à 6 k au lot, pour les correspondances par position
  et par extrémités et pour les tests de contrat.
