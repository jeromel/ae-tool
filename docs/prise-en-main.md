# Prise en main

Commencez par **Référentiel → Tous les objets**. Recherchez une application ou un projet, ouvrez sa fiche et suivez ses relations. Le lien de retour retrouve la liste filtrée.

Les cartographies présentent les objets du référentiel. Vous pouvez aussi créer une fiche directement si vos droits le permettent. L’import Archi est une source possible.

## 1. Lancer

```powershell
.\lancer.ps1
```

Le script construit l'outil au premier lancement, puis l'ouvre sur http://localhost:5080. Les données vont dans le dossier
`donnees`, à côté du code. Un référentiel créé avec une version antérieure est repris et converti automatiquement ;
l'original est gardé à côté.

Au premier lancement, l'outil demande de créer le compte administrateur. Le code d'installation est affiché dans la
console et dans `donnees\code-installation.txt`.

## 2. Mettre le référentiel

**Administration › Imports** :

1. le modèle Archi, exporté par Fichier › Exporter › Modèle au format d'échange Open Group ;
2. puis le classeur d'urbanisation, rapproché par nom avec les applications.

L’import classique Archi met à jour les éléments retrouvés par identifiant. Les objets, relations et vues absents restent actifs, même avec « Tout importer ». Pour choisir les retraits, utilisez le retour contrôlé. Les valeurs présentes dans le fichier peuvent remplacer des saisies locales. Une sauvegarde précède l’import.

Le premier classement Archi est chargé avec le modèle. Ensuite, le classement existant est conservé. Pour le remplacer, cochez **Modèle complet uniquement** avant de choisir le XML, puis confirmez. Vérifiez auprès de l’émetteur que le modèle est complet. L’identifiant doit correspondre au modèle courant, mais ne garantit pas la complétude. Un autre classement peut modifier les impacts projet déduits. La case se décoche après sélection.

### Les dessins draw.io

**Contribuer › Importer un dessin** (dès le rôle contributeur) : choisissez un fichier .drawio, .xml ou .drawio.svg
(« SVG modifiable »). L'outil propose, forme par forme, avant d'écrire quoi que ce soit :

| Ce que porte la forme | Proposition |
|---|---|
| donnée `ae.id` (Modifier les données dans draw.io) | lier à cet objet |
| forme de la bibliothèque ArchiMate de draw.io | lier à l'objet du même nom et du même type, sinon le créer avec le type que donne la matrice de transcodification |
| donnée `archimate.type` (un concept ArchiMate ou un type de l'outil) | même chose, avec ce type |
| forme ordinaire (rectangle, note…) | lier à l'objet du même nom s'il est seul à le porter, sinon garder comme dessin |

Les liens suivent la même logique : un lien entre deux objets se rattache à leur relation existante, ou crée la relation
quand son tracé est celui d'une relation ArchiMate (flux en tirets, réalisation, composition…). Une flèche ordinaire
reste un trait de dessin, sauf si une seule relation relie déjà les deux objets. Deux objets du même nom ne sont jamais
départagés au hasard : la ligne attend votre choix.

**Schémas BPMN.** L'outil reconnaît un processus BPMN, dessiné avec la bibliothèque BPMN de draw.io ou avec des formes
ordinaires : une pool est un couloir qui contient des couloirs, une forme posée dans un couloir est une tâche, un losange
une passerelle, un petit cercle un événement. Il ne relie au référentiel que ce qui y existe déjà, pour ne pas le
charger du détail d'un BPMN :

| Forme BPMN | ArchiMate | Proposition par défaut |
|---|---|---|
| pool | processus ou acteur | lier à celui du même nom, sinon dessin |
| couloir | rôle | lier au rôle ou à l'acteur du même nom, sinon créer le rôle |
| tâche | processus | lier au processus du même nom, sinon dessin |
| passerelle (losange) | jonction | toujours dessin : elle oriente le déroulement, ce n'est pas un objet |
| événement | événement métier | lier à celui du même nom ; sans nom, dessin |
| flèche entre deux tâches liées | déclenchement | créer la relation |
| tâche liée posée dans un couloir lié | affectation du rôle au processus | créer la relation |

Les noms laissés par draw.io (« Pool », « Lane 3 ») ne sont rapprochés de rien. Le schéma garde ses formes (cercles,
losanges) et ses tracés à angles droits dans la vue.

Chaque page devient une vue, rangée dans **Vues › Schémas draw.io**. Les objets créés partent en validation. Réimporter
le même fichier met à jour ses vues sans doublon, même si un objet a été renommé entre-temps ; une page retirée du
fichier archive sa vue. L'export Archi complet n'emporte pas ces vues (Archi reste maître des siennes) ; le bouton
« Exporter vers Archi » d'une vue draw.io l'y fait passer.

### Comparer le contenu et la disposition au retour de draw.io

Dans **Vues**, ouvrir une vue issue de draw.io en tant qu’administrateur du référentiel complet, sur l’existant. Déplier **Retour draw.io · contenu et mise en page**.

1. Cliquer sur **Exporter la copie .drawio**. Cette copie reconstruit une page avec ses formes, ses groupes et ses liens. Les styles sont simplifiés. Conserver le BPMN original pour continuer la modélisation.
2. Ouvrir la copie dans draw.io et déplacer ou redimensionner les formes. Enregistrer en XML UTF-8, compressé ou non, sans changer l’identifiant de la page ou des formes.
3. Revenir sur la même vue avec le même compte, choisir le fichier et cliquer sur **Comparer sans modifier**. Comparer la version exportée, le référentiel actuel et les valeurs de retour. Pour les positions, chaque colonne donne les coordonnées de la page (X, Y) puis la largeur et la hauteur en pixels.
4. Cocher les positions à reprendre. Une position modifiée différemment des deux côtés exige un choix individuel. Lorsqu’un groupe et ses enfants sont déplacés ensemble, les sélectionner ensemble. La validation met à jour la disposition de cette vue et laisse les autres positions intactes.

5. Examiner les lignes de contenu individuellement. Les noms et les propriétés des fiches liées sont communs à toutes leurs vues. La sélection groupée ne coche que des positions et tailles sans conflit. Une autorité définie sur un champ ou des sources en désaccord le protègent.
6. Cocher les créations nécessaires aux liens. Les nouvelles formes reconnues peuvent être liées à une fiche existante ou créer un objet proposé à la validation. Une relation ne peut être retenue sans ses deux extrémités. En cas de sélection incomplète, corriger les choix avant de réessayer.

**Propriétés**. Dans les données d’une forme liée, ajouter une entrée nommée `ae.prop.<clé>` avec la clé exacte du métamodèle. Par exemple, pour une propriété texte déclarée sous la clé `suivi`, utiliser `ae.prop.suivi`. Les valeurs initiales restent côté serveur. Les propriétés inconnues, réservées au catalogue, les liens documentaires et les valeurs incompatibles ne sont pas repris. L’absence de valeur dans le dessin ne supprime aucune propriété.

**Séquences BPMN**. Pour une séquence identifiée comme telle dans la vue, modifier le libellé de la flèche pour proposer une condition ou la rattacher à une autre étape. Une relation partagée ou modifiée localement peut bloquer cette opération. Un retrait dans la copie ne provoque aucun archivage. Pour revoir les suppressions, les affectations déduites des couloirs et les cas ambigus, passer par l’import et la qualification du BPMN original.

Les versions initiales sont compressées dans le sous-dossier `drawio-exports` des données, par compte, modèle et vue. Deux exports identiques réutilisent la même copie. Protéger ce dossier comme le référentiel. En mode ouvert, tous les utilisateurs partagent le compte anonyme.

Pour essayer avec Hydréane, importer `facturation-cible.drawio` puis déplacer la note sur la reprise de l’historique dans la copie exportée. Vérifier qu’une seule ligne est proposée. Pour essayer les créations, ajouter deux tâches BPMN nommées « Contrôler la facture » et « Valider le montant » avec une flèche de séquence « Conforme ». Vérifier les trois propositions de contenu avant de les valider.

### Reprendre les modifications d’un dessin Archi sans réimporter tout le modèle

Dans **Administration › Imports › Retour contrôlé d’un modèle Archi**, cliquer sur **Exporter pour Archi**. Le serveur conserve une copie compressée du XML téléchargé. Le début du nom de fichier et la date permettent de retrouver cette version. Le lien d’export classique reste un téléchargement simple. Importer le fichier dans Archi, modifier le modèle puis exporter un second XML Open Exchange en UTF-8. Conserver les identifiants du modèle et des éléments.

1. Sélectionner la version initiale enregistrée et charger uniquement le XML de retour. Pour un ancien export, choisir **Charger un XML initial…** et fournir les deux fichiers. Cliquer sur **Comparer sans modifier**.
2. Comparer les trois valeurs de chaque ligne. Si seul le référentiel a changé, sa valeur est conservée. Si les deux outils ont abouti à la même valeur, il n’y a rien à traiter.
3. Sélectionner les modifications souhaitées. Les conflits et les suppressions se cochent individuellement. Les champs protégés, notamment ceux dont une source fait foi ou dont les sources se contredisent, restent inchangés.
4. Cliquer sur **Appliquer la sélection**. Si les écarts ont changé entre-temps, relancer la comparaison. Les modifications sont journalisées par objet.

Les copies sont réservées aux administrateurs et classées par compte et modèle. En mode ouvert, tous les utilisateurs partagent le compte anonyme. Elles restent dans le sous-dossier `archi-exports` des données, hors des sauvegardes internes du référentiel. Protéger ce dossier comme le référentiel. Utiliser **Supprimer la copie** lorsque le retour est terminé. Cette action laisse le référentiel et les fichiers téléchargés intacts.

Les noms et propriétés des objets actifs communs de type stable se traitent champ par champ. Les changements de type et de description de ces objets restent hors du retour contrôlé.

**Changements de structure**. Chaque création ou archivage d’objet, chaque création, remplacement ou archivage de relation ou de vue se coche individuellement. La sélection groupée des champs les laisse de côté. Une absence dans le fichier de retour ne suffit jamais à archiver un élément. Utiliser un modèle complet et vérifier les retraits avant validation.

Par exemple, pour une application ajoutée dans une nouvelle vue, cocher l’application et la vue ensemble ou intégrer l’application en premier. Pour déplacer une relation vers une autre application, vérifier aussi les vues qui dessinent cette relation. Une sélection qui laisserait une dépendance manquante ou une connexion incohérente est refusée en entier.

Les changements de structure concurrents et les dispositions locales sont protégés. Examiner le motif affiché sur la ligne. Pour qualifier de nouveaux éléments, lever un doute sur un doublon ou préciser le type, utiliser l’assistant de qualification. Les relations et les vues sont remplacées en bloc, sans fusion fine des formes ou des propriétés. Les dossiers de classement ne sont pas repris.

L’import classique peut écraser des valeurs présentes dans le XML. Il conserve les éléments absents.

### Rapporter dans le modèle Archi ce qui a été créé ici

Archi ne permet pas de copier-coller un objet d'un modèle à l'autre. Pour faire entrer dans le modèle maître les objets
créés dans l'outil (depuis un dessin, une saisie ou un classeur), on passe par un modèle intermédiaire, qui ne contient
que ce qui n'est pas encore dans Archi.

**À valider › Pas encore dans Archi** (valideur et administrateur) liste les objets validés créés ici et absents du
dernier import du modèle Archi, avec les relations qui les accompagnent. Ce qui en est exclu :
- les objets proposés ou brouillons, et les relations qui les touchent : on valide d'abord ;
- les vues : Archi reste maître de ses vues. Les objets et les relations qu'elles contiennent partent ;
- les dossiers : Archi range les nouveaux objets dans les dossiers par défaut de leur type.

Un objet d'Archi relié à un objet nouveau figure dans le fichier par son identifiant, son type et son nom seulement : la
fusion ne touche pas ses valeurs.

1. **Dans l'outil**, **Télécharger pour Archi**.
2. **Dans Archi**, *Fichier › Importer › Open Exchange XML Model* : le fichier s'ouvre comme un nouveau modèle.
   **Enregistrer** ce modèle en `.archimate`.
3. **Ouvrir le modèle maître**, le sélectionner, puis *Fichier › Importer › Another Model into Selected Model* et choisir
   le `.archimate` de l'étape 2. **Cocher « Update existing objects and folders »**, **décocher « Update model
   information and top-level folders »**.
4. **Ranger les nouveaux objets**, qu'Archi a posés dans les dossiers par défaut de leur type.

Ensuite, réimporter le modèle maître dans l'outil (§ 2) : ce qui vient d'y entrer passe sous la maîtrise d'Archi, et la
liste se vide. Si on oublie, rien n'est perdu : la liste reste pleine, et un nouveau téléchargement ne contient toujours
que ce qui manque à Archi.

Archi reconnaît chaque objet à son identifiant, qui ne change pas sur ce trajet : la fusion ajoute les nouveaux objets
sans dupliquer les autres, et un réimport du modèle maître dans l'outil ne crée pas de doublon. Après le trajet, les
flux venus du catalogue des données et des flux sont des relations d'Archi, comme le reste. Une absence dans Archi
ne suffit plus à les archiver au réimport. Leur code et leurs caractéristiques
restent tenus par le catalogue : modifiez-les dans le catalogue, pas dans Archi.

L'export complet (**Administration › Imports › Exports › Référentiel au format d'échange ArchiMate**) reste disponible
pour un premier passage, quand aucun modèle Archi n'a encore été importé. Il recrée toute l'arborescence des dossiers et
réécrit les valeurs du modèle maître : ne pas l'utiliser pour ce trajet.

Pour essayer l'outil sans données réelles, le dossier [`exemples/hydreane`](../exemples/hydreane/README.md) contient un
jeu complet d'une entreprise fictive : modèle Archi, classeur d'urbanisation, dessin draw.io et présentation de la méthode.

## 3. Régler le métamodèle

**Administration › Métamodèle.** C'est le cœur de l'outil : les types d'objets, de relations et de propriétés sont les
vôtres, pas ceux d'ArchiMate. ArchiMate n'est plus qu'un format d'échange, relié au métamodèle par une matrice.

| Onglet | Ce qu'on y règle |
|---|---|
| Types d'objets | libellé, couche, rôles, visuel ; créer, archiver, fusionner |
| Relations | libellé, lecture inverse, rôles, trait ; couples source → cible autorisés |
| Propriétés | type de donnée (texte, nombre, date, oui/non, liste), valeurs permises, types concernés, obligatoire |
| Couches | libellés et ordre |
| Transcodification ArchiMate | la matrice : quel concept ArchiMate correspond à quel type |
| Notation | grille et seuils du portefeuille |
| Réglages | état de validation des objets importés d'Archi |

### Les rôles : ce qui relie un type aux écrans

Un écran ne lit jamais un type par son nom : il lit les types qui portent un **rôle**. Vous pouvez donc renommer un type,
en créer, en fusionner, sans casser un écran.

| Rôle | Ce qu'il active |
|---|---|
| Application | espace Applications, portefeuille, matrices, reprise du classeur d'urbanisation |
| Capacité | carte des capacités, rattachement des applications |
| Projet | liste des projets, impacts et adhérences |
| Donnée | espace Données |
| Support de donnée | artefact (fichier, base, message) qui matérialise une donnée |
| Infrastructure | espace Infrastructure, socle technique d'une application |
| Fond de carte | présent dans une vue projet, il ne vaut pas impact |
| Flux (relation) | espace Flux, pastille sur les vues, matrice émetteurs × récepteurs |
| Décomposition (relation) | arbre des capacités |

### La matrice de transcodification, par l'exemple

Dans Archi, zones, quartiers et îlots du plan d'occupation des sols sont tous des `Grouping`, que le type par défaut
« Zone / quartier » reçoit en bloc. Vous voulez des types distincts. Il suffit qu'une propriété les distingue dans Archi,
par exemple `pos.niveau` valant `zone`, `quartier` ou `îlot`.

1. **Types d'objets** : « Nouveau type », libellé « Quartier », couche fonctionnelle, « Créer ». La clé (`quartier`) est
   créée par l'outil. Dans son détail, donnez-lui les **rôles** que portait le type d'origine si les mêmes écrans doivent
   continuer à le lire (ici « Fond de carte », que porte « Zone / quartier »).
2. **Transcodification ArchiMate › Objets** : sur la ligne « Quartier », « Ajouter une règle » : concept `Grouping`,
   discriminant `pos.niveau`, valeur `quartier`, règle principale.
3. **« Enregistrer la matrice ».** Rien n'est envoyé avant : les modifications restent en brouillon dans la page, et les
   incohérences sont signalées près des règles concernées.
4. **« Simuler la réapplication »** : l'outil dit combien d'objets changeraient de type, d'où vers où, sans rien modifier.
   Il avertit si le nouveau type ne porte pas un rôle du type de départ : ces objets sortiraient de l'écran correspondant.
5. **« Réappliquer la matrice »** : les objets déjà importés prennent leur nouveau type. Une sauvegarde est prise juste avant.

Ce que fait la matrice ensuite :

- **À l'import**, pour chaque élément ou relation Archi, dans l'ordre : le type inscrit dans la propriété marqueur
  `ae.type` s'il y en a une ; sinon une règle dont le discriminant correspond ; sinon la règle simple du concept ;
  sinon le type « Autre (non classé) ». L'ancien nom `ae:type` est encore lu : un fichier exporté avant reste reconnu,
  et il est réécrit en `ae.type` au prochain export. Une clé qui ne désigne aucun type est ignorée, et le rapport
  d'import la nomme (« marqueur inconnu ») ; deux marqueurs aux valeurs différentes sont signalés, et `ae.type`
  l'emporte.
- **À l'export**, un objet ou une relation venu d'Archi ressort avec son concept d'origine, même si son type a changé
  dans l'outil : l'aller-retour ne perd rien. Un objet créé dans l'outil sort avec le concept de la règle principale de
  son type. La propriété `ae.type` n'est écrite que si les règles ne redonneraient pas le type : tout export se
  réimporte au même type.
- **Un type sans équivalent ArchiMate** (« Contrat », « Site industriel »…) n'a pas besoin de règle : il est exporté
  dans le concept de repli (`Grouping`) avec la propriété `ae.type`, et retrouve son type au réimport.
- **Changer le type d'un objet à la main** est permis, y compris pour un objet venu d'Archi : le choix survit aux
  réimports tant que son concept ArchiMate ne change pas dans Archi. Inversement, poser `ae.type` dans Archi sur un
  élément déjà importé le reclasse au réimport, et le rapport l'annonce (« reclassé de X en Y ») ; retirer ensuite la
  propriété ne défait pas ce type.

Le bandeau en tête de l'onglet résume l'état de la matrice : concepts transcodés, types sans règle, anomalies.

### Propriétés

Une propriété déclarée « liste » avec ses valeurs permises devient une liste déroulante à la saisie ; une propriété
« obligatoire » pour un type est signalée sur la fiche tant qu'elle manque, et comptée dans **Qualité ›
Conformité au métamodèle**. Cocher « Calque sur les vues » la propose en pastille et en couleur sur les diagrammes.

## 4. Saisir dans l'outil

- **Créer** : « Nouvel objet » dans Tous les objets, ou le bouton de création d'un espace (« Nouvelle application »…).
- **Modifier** : « Modifier » sur la fiche. Les champs suivent le métamodèle du type.
- **Relier** : « Ajouter une relation » sur la fiche. Seuls les types de relation et les objets permis par les couples
  autorisés sont proposés.
- **Archiver** plutôt que supprimer : rien n'est jamais effacé.

**Une donnée a un seul maître.** Le nom, la description et les propriétés d'un objet venu d'Archi se modifient dans
Archi ; ce qui vient d'une source externe se modifie dans cette source. L'outil l'indique sur chaque champ en lecture
seule. On peut toujours, dans l'outil, changer le type d'un tel objet, lui ajouter des propriétés et des relations.

## 5. Valider

| État | Qui | Comment |
|---|---|---|
| Brouillon → Proposé | contributeur | « Enregistrer et proposer à la validation » à l'enregistrement (geste par défaut), « Proposer » dans Mes saisies, ou « Proposer à la validation » sur la fiche |
| Proposé → Validé | valideur | « Valider » sur la fiche, ou en nombre dans **Contribuer › À valider** |
| Proposé → Brouillon | valideur | « Refuser », avec un commentaire obligatoire |
| Validé → Proposé | automatique | dès qu'un contributeur modifie le fond d'un objet validé, ou ajoute, modifie ou retire une relation dont cet objet est la source |

Une relation saisie par un contributeur se valide avec son objet source : elle apparaît dans **À valider** en une phrase (« Relation ajoutée : DICT Express se compose de ATLAS SIG »), et elle ne part pas vers Archi tant que sa source n'est pas revalidée. **Refuser ne défait pas la relation** : l'objet revient en brouillon avec le commentaire, et c'est au contributeur de corriger ou de retirer la relation.

Les objets importés d'Archi entrent validés (réglable), ceux qui viennent du classeur ou d'une source externe entrent
proposés. La fiche de chaque objet montre son **historique** : qui, quand, et pour chaque champ l'avant et l'après.

## 6. Rapprocher la CMDB et les autres sources

**Administration › Sources externes.** Une source est un outil qui maîtrise une partie de ce que le référentiel décrit :
la CMDB pour les serveurs, l'outil de gestion de projet pour les projets.

1. « Nouvelle source » : partir du modèle « Fichier » (un export CSV ou Excel suffit) ou « API REST » (lecture par l'API de la CMDB ; adresse, pagination et noms de champs se règlent dans l'onglet Connexion).
2. **Correspondances** : charger un aperçu, puis indiquer la colonne de l'identifiant, celle du nom, celle de la nature ;
   associer chaque nature à un type du métamodèle ; choisir les colonnes à reprendre comme propriétés.
3. **Rapprochement** : « Lancer le rapprochement ». Le calcul ne modifie rien. Il classe les lignes : liées, proposées
   (même nom), nouvelles, ambiguës (plusieurs objets portent ce nom), ignorées, invalides.
4. Décider ligne à ligne ou en nombre, puis « Appliquer » : un récapitulatif chiffré précède toute écriture.

L'outil ne fait que lire la source. Un objet lié garde l'identifiant de la source : au rapprochement suivant il est
retrouvé même si son nom a changé.

### Compter les postes de travail par profil

Un profil de poste (« PC bureautique », « PC métier exploitation ») est un Device d'Archi portant la propriété
`asset.subtype` = « Profil de poste ». L'outil lui attribue un code `PP-001`, `PP-002`… visible sur sa fiche ; la CMDB le
reprend dans un champ libre de chaque poste. Sur la source de la CMDB, onglet **Postes de travail** : indiquer ce champ
pivot, et ceux du site, de l'entité et du modèle ; éventuellement ne garder que les lignes de la catégorie « poste de
travail ». « Compter » range chaque poste dans son profil. Les postes sans profil ou avec un code inconnu sont listés, avec
un profil proposé d'après leur entité. Seuls des effectifs sont gardés, aucun nom d'utilisateur.

## 6 bis. Le catalogue des données et des flux

**Administration › Imports › Importer le catalogue.** Le classeur décrit les applications, les objets de données (maître, relais,
consommateurs, owner, steward, sensibilité, données personnelles), leurs attributs, les flux applicatifs, les flux
techniques et la traçabilité entre les deux. L'analyse rapproche chaque ligne du référentiel par son code, puis par son
nom, et propose des noms proches quand rien ne correspond : « Factures abonnés » du catalogue peut ainsi être liée à
« Factures émises » d'Archi. Rien n'est écrit avant « Importer ». L'import se rejoue.

Ensuite :

- **le parcours d'une donnée** (lien « Parcours » dans les espaces, « Voir le parcours » sur une fiche) : la donnée, les
  applications et les flux applicatifs entre elles, la chaîne technique du flux choisi (clic sur sa pastille), les serveurs
  et partages où elle est stockée ou transite, les profils de poste qui y accèdent avec leur nombre de postes. Rien n'est
  choisi à l'ouverture. Un clic (ou Entrée) choisit une case ou la pastille d'un flux : ce qui lui est relié reste en plein
  contraste dans toutes les bandes, le reste s'estompe, et le titre de chaque bande dit ce qu'elle montre (« 3 données
  transportées par FA-003 »). Un flux choisi est relié par un trait jaune aux données qu'il transporte ; sa pastille
  porte son code, ou un numéro, et le nombre de données transportées (« FA-003 · 3 », « · ? » si rien n'est renseigné).
  Dans le panneau, les données, applications et flux cités se choisissent d'un clic. Échap ou un clic sur le fond
  efface le choix. Un double clic (ou Maj+Entrée) recentre le parcours sur l'élément (le bus d'intégration : tout ce
  qui s'arrête s'il tombe ; un serveur : ce qui y est stocké). « Constaté seulement » cache ce qui n'est pas vérifié ; « Suivre les données dérivées »
  prolonge vers les données produites à partir de celle-ci. Le parcours se télécharge en image et s'enregistre comme vue,
  exportable vers Archi. Sous le dessin, ce que le parcours ne sait pas dire (hébergement inconnu, chaîne incomplète,
  passage non vérifié) ;
- **Qualité › Cohérence du catalogue** : taux d'information constatée, et les incohérences (émetteur qui
  n'est ni maître ni relais, sensibilité hors liste, chaîne qui n'atteint pas la cible, nœud « Partage… » à reclasser) ;
- **Explorer › Données personnelles** : les données à protéger, leurs flux (frontière IT/OT signalée) et les partages
  de fichiers qui en hébergent.

Un partage de fichiers est un Node portant `asset.subtype` = « Partage de fichiers » ; les fichiers qui y sont déposés
sont des artefacts qui réalisent l'objet de données.

### Lire une vue

Ouvrir une vue lui donne la place : le menu se réduit à un rail (« » » le rouvre) et l'arborescence se replie (le bouton
**Vues** la rouvre). Une vue ne s'ouvre jamais sous 70 % : si elle ne tient pas à l'écran à ce zoom, elle s'ouvre sur son
coin haut gauche, et **Tout voir** (ou un double clic sur le fond) la montre en entier. En rendu lisible, les liens
suivent les couloirs entre les cartes, à angles droits, et ne passent jamais sur une carte qui n'est pas l'une de leurs
extrémités ; plusieurs liens dans un même couloir sont écartés pour rester distincts. Cliquer sur une carte fait
ressortir ses liens au premier plan. Le rendu « Comme dans Archi » garde le tracé et les points de passage d'Archi. Au-delà de 150 éléments,
une note invite à repérer un élément ou à ouvrir une zone.

En rendu lisible, un nom n'est jamais coupé au milieu d'un mot : il passe à la ligne entre deux mots, sur trois lignes au
plus, puis sa police est réduite jusqu'à 11 px ; s'il ne tient toujours pas, il est abrégé par « … » à la fin d'un mot,
et le nom complet s'affiche au survol. Un élément posé dans une zone n'est pas relié à elle par un trait : l'imbrication
suffit. Chaque flux porte une pastille avec son code du catalogue (FA-015), ou à défaut un numéro ; son nom s'affiche
au survol, et sous la pastille quand la place est libre. **Cliquer sur la pastille** ouvre le panneau du flux : ses
extrémités, les données qu'il transporte, son protocole et son chiffrement. Quand un calque est choisi, une légende
rappelle ce que porte la pastille des cartes (par défaut, la criticité métier de 1 à 4).

La vue s'ouvre en rendu lisible, aux couleurs du type d'élément. Les **Réglages avancés**, ouverts à tous, proposent le
rendu « Comme dans Archi », les couleurs d'Archi, le calque et le fond sombre, ainsi que « Exporter vers Archi » ; à
partir du rôle contributeur, ils proposent aussi « Réorganiser ».

### Réorganiser une vue

Dans **Vues**, **Réglages avancés › Réorganiser** (à partir du rôle contributeur) passe la vue en mode édition :

- glisser une forme la déplace, avec tout ce qu'elle contient ; la poignée en bas à droite la redimensionne ;
- **Organiser automatiquement** range la vue : chaque zone garde son contenu ; quand les liens donnent un sens de
  lecture, les cartes sont posées en colonnes de gauche à droite (émetteurs, relais, récepteurs) et les zones en
  rangées de haut en bas, dans l'ordre qui limite les croisements ; sinon (aucun lien, trop de boucles), en grille, les
  cartes reliées côte à côte ; les cartes prennent une taille commune assez large pour leur nom ;
- rien n'est gardé avant **Enregistrer** ; **Annuler** rend la vue telle qu'elle était.

La disposition enregistrée se superpose à celle d'Archi ou de draw.io : elle survit à leurs réimports et part vers
Archi avec « Exporter vers Archi ». **Revenir à la disposition d'origine** l'efface. Chaque enregistrement est inscrit
au journal. Dans toutes les vues, le nom d'un lien qui tomberait sur une carte, une pastille ou un autre nom n'apparaît
que lorsque l'on clique sur l'une de ses deux extrémités ; la pastille d'un flux, elle, reste toujours affichée.

### Étapes et scénarios d'un projet

Sur la fiche d'un projet, la section **Trajectoires** décrit comment le SI évolue (dès le rôle contributeur) :

- un **scénario** est une proposition de solution, non validée ; il part de l'existant ou d'une étape d'un autre scénario
  (une variante) ; on peut le copier pour en proposer une autre ;
- chaque **étape** décrit ce qui change par rapport à la précédente : ajouter un objet (un objet *envisagé*, qui n'existe
  que dans le scénario), ajouter un lien, retirer un objet ou un lien, modifier un nom ou une propriété, remplacer un
  objet par un autre (ses liens passent au remplaçant, il est retiré) ; toutes les couches sont concernées ;
- **Voir le SI à cette étape** ouvre tous les écrans sur le SI projeté : espaces, vues, matrices, qualité, analyse
  d'impact. Un bandeau rappelle l'état regardé et résume ce qui change ; les objets portent une pastille *ajouté*,
  *modifié* ou *retiré* ; dans les vues, un objet remplacé est dessiné sous les traits de son remplaçant. Le sélecteur
  **SI regardé**, en haut de chaque page, permet de passer d'une étape à l'autre ou de revenir à l'existant.

Le SI projeté est en lecture seule : rien de ce qu'on y voit ne modifie le référentiel. Quand l'existant a bougé
depuis la saisie d'un changement (une propriété déjà modifiée, un objet déjà retiré), le changement est signalé sous
l'étape au lieu d'être appliqué en silence. Un lecteur ne voit que les scénarios proposés, pas les brouillons. Les
choix de solution et les échéances se consultent dans le pilotage du projet. La bascule vers l’existant reste distincte.

Dans **Architecture par jalon** et **Choix et calendrier**, seuls les scénarios **retenus** alimentent la trajectoire, les impacts, les changements et les points d’attention. Sans scénario retenu, chaque section affiche « non calculé » et la raison, jamais un faux « Vérifié, sans point ». Avec un scénario retenu, un zéro ou une liste vide est présenté comme un résultat calculé. **Exporter en lecture seule (ZIP)** produit une consultation statique du projet et du périmètre calculé, sans modification hors ligne ni retour terrain.

### Préparer une bascule et enregistrer le constat

1. Dans **Trajectoires**, créez un scénario puis cliquez sur **Modifier**. Sur une étape prévue du brouillon, choisissez **Dupliquer un serveur** et donnez au remplaçant un nom distinct.
2. **Prévoir le remplacement** transfère les liens dans la projection et y retire l’ancien serveur. Pour une coexistence, ajoutez plutôt un objet et ses liens. Le nouveau serveur reçoit une identité neuve. Vérifiez séparément ses propriétés, son code matériel et son adressage. Si une interface technique est liée, traitez d’abord ce lien dans le scénario.
3. **Comparer les serveurs** montre les applications et les flux de l’existant et de l’étape entière. Un port absent reste inconnu, même si une écoute est déclarée.
4. Comme valideur, cliquez sur **Examiner le retour terrain**. Vérifiez le nom. La propriété texte d’infrastructure `adresse-ip` est proposée si le métamodèle l’autorise et si elle est modifiable. Utilisez **Appliquer les écarts au scénario** ou confirmez la conformité. En cas de conflit, rouvrez la comparaison.
5. Le constat daté apparaît dans l’historique du remplacement (50 derniers retours) et le journal. Les corrections s’ajoutent au plan. Cette saisie manuelle ne publie rien dans le SI existant et ne synchronise aucune CMDB.

### Emporter et rapporter un dossier de terrain (046)

Un scénario **brouillon, proposé, en instruction ou retenu** peut être emporté depuis **Trajectoires**, avec le choix d’une étape prévue. **Emporter le dossier de terrain** produit une page HTML chiffrée contenant les éléments modifiés, leurs voisins directs et les vues utiles, jamais tout le référentiel. Le filtre de lecture du projet reste appliqué côté serveur.

1. Notez le mot de passe affiché une seule fois et transmettez-le par un canal différent du fichier. Ouvrez le HTML dans un navigateur à jour, sans serveur.
2. Dans **Options**, saisissez votre nom et la date d’intervention : ils sont obligatoires. Dans **Calendrier**, **Changements** et **Cartographie**, complétez les objets, identités, propriétés, flux, vues, formes et positions. **Points à vérifier** signale les dépendances à corriger avant l’enregistrement du JSON chiffré.
3. Dans le même scénario, cliquez sur **Rapporter un dossier de terrain**. Comparez **Prévu**, **Constaté sur site** et **Existant actuel**. Rien n’est coché d’avance ; choisissez chaque ligne et les dépendances des nouvelles créations.
4. **Créer le brouillon avec…** ajoute un **nouveau brouillon lié** au scénario et à l’export d’origine. Le scénario initial et l’existant ne changent pas. La provenance et l’auteur déclaré, non vérifié, restent visibles.

Le retour expire après 30 jours. Le fichier est limité à 4 Mio et la requête à 5 Mio. Son empreinte est conservée dans un reçu durable : le même fichier est refusé une seconde fois, même après suppression du brouillon, annulation ou restauration. Le scénario d’origine cité par un constat ne peut pas être supprimé.

Un ancien fichier 041 est reconnu avec un avertissement et garde son ancien comportement dans le brouillon courant. Les nouveaux exports utilisent tous le dossier de terrain enrichi. Le [parcours Hydréane](../exemples/hydreane/demo-scenarios.md) montre le cas complet de deux à trois serveurs. Utilisez des données fictives jusqu’à l’avis du RSSI ([046](decisions/046-dossier-terrain-retour-unique.md)).

### Publier ce qui a vraiment été réalisé

Il faut le rôle valideur.

1. Quand le comité a tranché, ouvrez le projet et cliquez sur **Consigner la décision du comité** sous le scénario proposé. Choisissez « Retenu » ou « Écarté » et donnez le motif.
2. Une fois l'étape réalisée, cliquez sur **Constater et publier**. Indiquez la date, puis répondez pour chaque changement : comme prévu, autrement ou non réalisé. Une vue issue d’un dossier de terrain se publie **comme prévu** ou **non réalisée**, sans correction champ par champ.
3. Cliquez sur **Voir l'effet exact**. L'outil montre chaque écriture dans l'existant et ce qui doit être corrigé dans Archi ou dans la CMDB.
4. Cliquez sur **Publier dans l'existant**. L'étape passe à « Livrée ».

Les corrections à faire dans l’outil d’origine restent listées sous **Voir le constat** jusqu'au prochain import qui les montre. Vous pouvez annuler la publication tant que personne n'a rien modifié depuis. [Aperçu avant écriture](publication-apercu.png) et [constat publié](publication-constat.png) sur l'exemple fictif. La règle complète est dans la [décision 042](decisions/042-publication-du-realise.md).

## 7. Se protéger d'une erreur

**Administration › Sauvegardes** : une sauvegarde automatique par jour d'activité et avant chaque opération risquée,
« Sauvegarder maintenant » à la demande, restauration en deux clics, elle-même réversible.
**Administration › Journal** : tout ce qui a été fait, par qui, avec l'avant et l'après.

Une restauration rend au scénario ses valeurs sauvegardées. Les événements plus récents restent au journal.
Pour vérifier une reprise ou protéger aussi les comptes et les sources, consulter le [guide d’exploitation](exploitation.md#3-restaurer).

## 8. Où trouver quoi

| Je veux | Où |
|---|---|
| comprendre une couche du SI | Explorer › Capacités, Applications, Données, Flux, Infrastructure : les questions en tête de page |
| préparer un comité | Décider › Portefeuille, Projets ; l'analyse d'impact depuis la fiche d'un objet |
| savoir ce qui manque au référentiel | Contribuer › Qualité |
| retrouver un dessin d'Archi ou de draw.io | Explorer › Vues |
| importer un dessin draw.io | Contribuer › Importer un dessin |
| voir le SI à une étape d'un projet | Décider › Projets › un projet › Trajectoires, ou le bandeau « SI regardé » |
| changer le métamodèle ou la matrice | Administration › Métamodèle |
| ouvrir l'outil à un collègue | Administration › Utilisateurs |

Pour installer l'outil sur un serveur : [installation.md](installation.md). Pour l'exploiter : [exploitation.md](exploitation.md).

## Préparer une revue de projet

Dans **Projets et adhérences**, ouvrir **Pilotage** sur la ligne voulue. Le bouton **Tableau de bord du projet** est également disponible dans le dossier. Imprimer chaque vue séparément après chargement.

### Vision et impacts — préparation de la phase A

1. Lire avec le commanditaire la finalité du projet. Elle reprend la documentation de sa fiche. Le responsable provient du référentiel.
2. Examiner les objectifs, résultats attendus, parties prenantes, capacités et contraintes. Les cartes utilisent les relations directes visibles dans les deux sens et la correspondance ArchiMate des types. La présence d'un lien ne vaut pas approbation. Pour enrichir la vue, relier les objets au projet dans la source qui les maîtrise.
3. Déplier les barres pour retrouver les objets. Un objet figurant dans une vue peut simplement servir de contexte. Dans le dossier, qualifier son impact ou le marquer hors périmètre. Revenir au tableau de bord pour relire les chiffres.

Le pourcentage indique la part des impacts visibles dont la nature est renseignée, hors objets exclus. Il ne mesure ni l'avancement ni la couverture réelle du SI. Sans objet dans le périmètre, le tableau affiche un tiret.

### Options et trajectoire — préparation de la phase E

Comparer les scénarios hors brouillons et les motifs. Une cible déduite reste à confirmer. Suivre les jalons, les changements et les alertes, puis ouvrir les projets à coordonner pour examiner les objets communs et les liens. Une adhérence suggère une discussion, elle ne prouve pas une dépendance de calendrier. La page détaillée du projet permet de comparer les architectures par jalon.

Cette seconde vue se consulte sur l'existant avec accès à l'infrastructure. Certaines publications peuvent ne pas embarquer toutes les données nécessaires. Les lots, livrables, écarts et états sont des objets directement liés. Le chef de projet doit encore faire valider le périmètre, les bénéfices mesurables, les risques, les coûts, les ressources et les responsabilités avant lancement. Ces synthèses s'inspirent de TOGAF et ne constituent pas une validation complète des phases A et E.

## Retrouver dans Archi un serveur déjà chargé depuis la CMDB

Dans **Imports**, choisissez le fichier XML Archi. Si un objet du même type porte le même nom ou un alias reconnu dans une autre source, l’import classique attend votre décision. Ouvrez la fiche proposée et vérifiez le code matériel. Deux machines peuvent avoir le même nom.

- **Relier** conserve la fiche existante et son identifiant CMDB. Les relations et les vues Archi pointent vers cette fiche.
- **Créer une fiche distincte** convient si les deux objets sont réellement différents.
- **En attente** permet de libérer une fiche déjà sélectionnée. Une fiche ne peut être retenue qu’une fois dans cette revue.

Cliquez sur **Confirmer et importer** une fois toutes les lignes traitées. Si vous avez un doute, annulez. Aucun objet du lot en attente ne sera ajouté. Le rattachement est mémorisé pour les mêmes identifiants de modèle et d’élément Archi. Un changement de type incompatible nécessite une vérification.

## Regrouper deux fiches déjà présentes

Dans **Qualité du référentiel → Doublons possibles**, recherchez le code matériel et comparez les deux fiches. Un administrateur peut choisir **Comparer deux fiches, même sans nom commun**. Sélectionnez d’abord la fiche Archi, puis une fiche externe active du même type. Recherchez par nom ou code matériel. Les deux fiches peuvent déjà être rattachées à plusieurs instances. Vérifiez les références et les provenances puis confirmez explicitement l’identité en cas de noms différents. Vous pouvez aussi maintenir les fiches distinctes avec une trace au journal, ou reporter sans écrire. Vérifiez que le dessin désigne bien cet équipement précis. Un poste générique ne doit pas être fusionné avec un poste individuel.

L’aperçu indique les propriétés supplémentaires, les relations et les occurrences à rediriger. **Confirmer la fusion** conserve l’identifiant Archi, transfère le code externe et la provenance, puis archive la fiche externe. Les deux historiques restent rattachés à leurs identifiants d’origine avec une entrée de renvoi. La fiche consolidée retourne au statut **Proposé**.

Si les valeurs divergent, consultez les sources avant toute correction. Si les données ont changé depuis l’aperçu, relancez l’examen. Dans **Références projet à rediriger**, vérifiez les impacts et les étapes indiquées. Un impact conserve sa qualification et son commentaire. Pour un scénario en brouillon indépendant, une étape prévue peut suivre la fiche conservée pour une modification, un retrait, un remplacement ou les extrémités d’un flux à créer. Les valeurs de référence relevées avant le changement restent intactes.

Si les deux fiches ont un impact sur un même projet, choisissez avec son responsable la qualification à retenir, projet par projet. Les commentaires et les vues sont réunis, le choix est journalisé. Une référence contradictoire pour la même instance, des autorités incompatibles ou un scénario utilisant les deux fiches bloquent la fusion. Elle est aussi bloquée pour une référence dans un scénario sorti du brouillon, un scénario enchaîné par son point de départ ou une étape déjà engagée. Les autres références non prises en charge nécessitent une vérification. Le contrôle conservateur peut aussi repérer un identifiant dans un texte libre.

## Reprendre un import par lot

Dans **Imports**, ouvrez les cas à décider depuis le dernier compte rendu. Pour un dessin ou un catalogue, ce lien désigne une ligne et la version du fichier analysée pendant ce lot. En cas de changement du fichier ou du paramétrage, de nouveau lot ou d’ancien rapport sans jeton, relancez « Tout importer » et utilisez le nouveau compte rendu. Une version draw.io suggérée demande une décision dans l’assistant avant intégration.
