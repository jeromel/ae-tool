# 017 — L'outil est maître de son référentiel ; Archi devient une transposition parmi d'autres

**État : Acceptée sur le principe** (décision du PO du 30/11/2026, `shared/features/feature-metamodele-propre-et-transposition.md`,
EV-12). Les points 2 et 7 attendent les réponses du PO aux questions 1 et 3 de la fiche, mais la décision ne change
pas de forme selon ces réponses (voir « Ce qui dépend du PO »).

**Remplace la [001](001-metamodele-propre.md).** **Remplace la [014](014-maitre-juge-objet-par-objet.md)** (maître
d'un objet) et **le point 1 de la [015](015-relation-revenue-d-archi.md)** (maître d'une relation). Les points 3 et 4 de
la 015 restent valables, avec le sens que leur donne le point 6 ci-dessous.

## Contexte

La 001 a déjà fait du métamodèle de l'outil la référence, avec une matrice de transcodification vers ArchiMate. Dans
les faits, trois choses gardent pourtant Archi maître (code lu sur `main`, `50441f3`) :

- **Le métamodèle par défaut est ArchiMate renommé.** `MetamodelDefault` crée un type par concept (une soixantaine), et
  les notions de la méthode n'y sont pas des types. « Zone / quartier » est un seul type : la différence entre une zone
  et un quartier n'est portée que par `pos.niveau`, une propriété de dessin. Créer un quartier oblige donc à choisir un
  type technique, puis à remplir une propriété : c'est ce que le PO ne veut plus.
- **Archi fait foi sur ses objets** (014, 015). Le nom, la description et les propriétés d'un objet venu d'Archi sont
  verrouillés ici, le réimport les écrase et archive ce qui manque au fichier, en dehors du circuit de validation.
- **Une seule transcodification existe, et elle est vers Archi.** `Metamodel.Transcoding` est unique, et le nom Archi
  d'une propriété est un champ de la propriété (`ArchiPropertyName`). Une seconde correspondance demanderait du code.

La mécanique de correspondance, elle, existe déjà et couvre la moitié du tableau de la fiche (`Transcoding.cs` ; faits
d'Emmett, `shared/notes/note-faits-ev12-emmett.md`) :

| Cas de la fiche | Déjà dans le code |
|---|---|
| Type à type | `ElementRule` simple ✓ |
| Type + propriété → type | `ElementRule.WhenProperty` / `WhenValue` ✓ |
| Type → type + propriété (export) | `ExportElement` rend le discriminant (`ExportChoice.Extra`) ✓ |
| Relation à relation selon les types reliés | `RelationRule.SourceTypeKey` / `TargetTypeKey`, la plus contrainte gagne ✓ |
| Verbe selon les types reliés | le verbe appartient au type de relation de l'outil : un verbe de plus, c'est un type de relation de plus et une règle contrainte ✓ |
| Plusieurs concepts vers un type, aller-retour sans perte | `ArchObject.ArchimateType` garde le concept d'origine ✓ |
| Type sans équivalent | concept de repli et marqueur `ae.type` (ex-`ae:type`, point 8) ✓ |
| Changer les règles sans retyper en silence | `Reclassify` avec simulation ✓ |
| Propriété à propriété | renommage seulement (`ArchiPropertyName`) ; aucune conversion de valeur |
| Type selon sa position ou ses relations | absent |
| Relation ↔ propriété, un vers plusieurs | absents |
| Pertes listées avant d'appliquer | en partie (`Check`, simulation de `Reclassify`) ; pas objet par objet à l'import ni à l'export |

## Décision

### 1. L'outil est maître de tout ce qu'il contient

Le référentiel de l'outil fait foi, quel que soit l'endroit d'où vient un objet ou une relation. Plus rien n'est
verrouillé ici parce qu'il vient d'Archi. Seules restent maîtrisées ailleurs les propriétés tenues par une source de la
005 déclarée « fait foi » (catalogue, CMDB). Ce sont des sources de données, pas des métamodèles.

`Source` devient une **provenance** : elle dit d'où l'objet est entré, elle ne dit plus qui le maîtrise.

### 2. Le métamodèle par défaut parle la langue de la méthode

- **Les notions de la méthode sont des types** : zone, quartier, bloc fonctionnel, capacité, chaîne de valeur (ses
  étapes sont des chaînes qu'elle compose), processus, application, serveur, donnée, projet. Le flux est un type de
  relation. Chaque type a sa clé, son libellé, ses rôles (002) et ses couples de relations permis.
- **Une notion devient un type quand elle a ses propres règles** : elle a ses parents, ses relations permises ou un
  écran qui lui est propre. C'est le cas de zone, quartier et bloc : un quartier est dans une zone, un bloc est dans un
  quartier. Une notion qui ne diffère que par une valeur reste un **sous-type par propriété** (009), mais **la création
  la propose comme un type** : « machine virtuelle » crée un serveur avec `asset.subtype = VM` déjà posé. L'utilisateur
  ne remplit rien pour dire ce qu'est l'objet (M1). Le comptage de la CMDB, qui lit `asset.subtype`, ne change pas.
- **Les autres concepts d'ArchiMate restent des types**, rangés sous « Autres types ». La création en deux gestes ne les
  propose pas, l'import et les écrans les gardent. Hydréane ne perd rien (M2).
- Un champ `Method` (booléen) sur `ObjectType` et `RelationshipType` dit ce que la création propose en premier. C'est une
  donnée, modifiable dans l'outil.

### 3. Une transposition est une donnée nommée, rangée dans le métamodèle

`Metamodel.Transcoding` (unique) devient `Metamodel.Transpositions` (une liste). Une transposition contient :

- une **clé** et un **libellé** (« Archi, conventions du PO », « ArchiMate sans conventions ») et le **format** qu'elle
  lit et écrit (`archimate` aujourd'hui, le seul codé) ;
- des **règles d'objets** : concept externe, plus au plus une condition (propriété = valeur), vers type de l'outil. Dans
  l'autre sens, le type de l'outil donne le concept, plus la propriété de la condition. C'est l'`ElementRule` actuelle ;
- des **règles de relations** : concept externe, plus le type de la source et le type de la cible, chacun facultatif,
  vers type de relation de l'outil. La règle la plus contrainte gagne. C'est la `RelationRule` actuelle. Le verbe affiché
  (« réalise ») est celui du type de relation de l'outil : il ne dépend pas de la transposition ;
- des **règles de propriétés** : nom externe ↔ clé de l'outil, plus une **table de valeurs** facultative (valeur
  externe ↔ valeur de l'outil). Une valeur absente de la table passe telle quelle et figure dans les pertes. Le champ
  `PropertyDefinition.ArchiPropertyName` quitte la propriété pour cette table ;
- le **repli** : le concept de repli, le marqueur de type (`ae.type`, point 8) et les types « non classé ».

Une transposition se décrit, s'exporte et s'importe avec le métamodèle, sans code (M5). Une seconde transposition au
format `archimate` ne demande aucune ligne de code. Un nouveau format en demande, sous la forme d'un adaptateur comme
dans la 005. Un verbe qui change selon les types reliés est un type de relation de plus, avec sa règle contrainte :
aucun mécanisme nouveau.

### 4. Ce qu'une transposition ne fait pas

- ⚡ **Pas de type déduit de la position ni des relations.** Le type d'un objet dépend de l'élément lui-même (son
  concept et ses propriétés), jamais de ses voisins. Sinon le résultat dépend de l'ordre de lecture, et retyper un objet
  peut en retyper d'autres en chaîne. Sur Hydréane, `ApplicationFunction` → bloc fonctionnel est une règle simple. Un
  bloc rangé hors d'un quartier devient un **contrôle** (un constat de `Check`), pas une règle de type.
- ⚡ **Pas de relation transposée en propriété, ni l'inverse.** `capability.level` reste une propriété ordinaire,
  transposée telle quelle. Les écrans déduisent le niveau de l'arbre de composition (c'est déjà ce que fait la carte des
  capacités). Un écart entre la propriété et l'arbre devient un contrôle.
- ✗ **Pas d'éclatement d'un objet en plusieurs, ni de fusion.** Un objet externe donne un objet de l'outil, et un objet
  de l'outil donne un objet externe. C'est ce qui garde l'identifiant stable (point 6). Plusieurs concepts vers un même
  type restent permis (le concept d'origine est gardé). Aucun cas d'Hydréane ne demande d'éclater un objet.

Chacun de ces trois refus se lève par une nouvelle décision, le jour où un modèle réel le demande.

### 5. Importer et exporter, c'est transposer en deux temps, et les pertes se lisent avant

Comme le rapprochement de la 005 :

1. **Calculer** ne modifie rien. Le résultat est une liste, objet par objet : ce qui entre, ce qui change, ce qui
   disparaît, et **ce qui se perd**. Un concept sans règle devient « non classé ». Une relation peut ne pas être permise
   entre les deux types qu'elle relie. Une propriété peut n'avoir aucune règle, et une valeur peut manquer dans la table.
   À l'export, un type sans équivalent part en concept de repli.
2. **Appliquer** est explicite, et passe par la validation (M6) :
   - au **premier import** d'un modèle, les objets entrent à l'état que fixe le réglage existant
     `Settings.ArchiImportStatus`. Sa valeur par défaut passe de « Validé » à « Proposé », et la validation en lot
     d'EV-11 les fait passer. Un administrateur qui le règle sur « Validé » le décide explicitement, et le journal le
     dit ;
   - au **réimport**, un changement sur un objet validé le renvoie à « Proposé » (`Validation.AfterChange`, l'auteur
     étant l'import). Un changement de relation suit la décision du 29/11 (voie a) ;
   - un objet absent du fichier **n'est plus archivé d'office** : il figure dans la liste « disparaît », et
     l'architecte l'archive ou le garde.

### 6. Les identifiants et « Pas encore dans Archi »

- **L'identifiant de l'outil est l'identité de l'objet.** Il ne change ni au retypage ni au changement de
  transposition. Un objet venu d'Archi garde l'identifiant d'Archi comme identifiant de l'outil, comme aujourd'hui, et un
  objet créé ici part vers Archi avec son identifiant. L'aller-retour avec Archi reste donc sans table de
  correspondance. **Aucune migration d'identifiant.**
- **Pour un format qui n'emploie pas nos identifiants**, le lien est `ExternalRefs[clé de la transposition]`, le
  mécanisme de la 005.
- **« Déjà dans Archi » se lit toujours par `Source = "archi"`** (015, point 3), avec un sens précisé : « Archi le
  connaît », et non plus « Archi le maîtrise ». Un objet revenu d'Archi prend cette provenance, comme aujourd'hui.
  « Pas encore dans Archi » ne change donc pas de règle : objets validés inconnus d'Archi, et relations dont la source
  est validée.
- ⚡ On ne généralise pas « Pas encore dans… » à une autre cible tant qu'aucune autre cible ne sert en aller-retour.
  Ce jour-là, le critère sera `ExternalRefs` renseigné, et `Source = "archi"` y sera repris par une migration.

### 7. Ce qui dépend du PO, et ce qui n'en dépend pas

- **Question 3 (Archi en aller-retour, ou seulement en entrée et en sortie)** : la décision est la même dans les deux
  cas. En aller-retour, chaque réimport arrive par le point 5 : les changements faits dans Archi sont des propositions,
  et l'architecte les valide. Seule la fréquence change. Si le PO dessine encore dans Archi, il faut savoir qu'**un
  changement fait des deux côtés entre deux échanges se tranche à la validation** : le réimport propose la valeur
  d'Archi, et le valideur choisit. Le compte rendu de la 014 (point 3) est remplacé par cette liste.
- **Question 1 (métamodèle modifiable par l'architecte, ou fixé par la méthode)** : le métamodèle est déjà une donnée
  modifiable par un administrateur (001). Si le PO le veut fixé, on retire le droit d'écrire les types à l'architecte,
  ce qui ne touche ni le modèle ni les transpositions.

### 8. Le marqueur de type : `ae.type`, et `ae:type` reste lu (PO, 01/12)

Le marqueur est **la passerelle** : une propriété posée dans Archi avec la **clé** d'un type de l'outil passe avant
toute règle, à l'import des éléments comme des relations. C'est déjà le code (`Transcoder.ElementType`).

- **Nom** : `ae.type`, avec un point comme les autres propriétés. C'est le défaut de `TypeMarkerProperty`. L'import
  draw.io le lit déjà.
- **Lecture des deux** : l'import reconnaît le marqueur configuré et, en plus, une liste fixe d'anciens noms
  (`ae:type`). Aucun des deux n'est jamais gardé comme propriété. L'export n'écrit que le marqueur configuré. Un
  fichier exporté hier se relit donc sans perte, et se réécrit au nouveau nom au prochain export.
- **Référentiels existants** : le métamodèle enregistré porte `ae:type`. Au chargement, une valeur **égale à l'ancien
  défaut** passe à `ae.type`. Un marqueur choisi par un administrateur n'est pas touché.
- **Les deux noms sur un même objet, avec deux valeurs** : le marqueur configuré l'emporte, et la ligne de l'import le
  signale.
- **Clé inconnue** (aucun type ni type de relation de cette clé) : on n'invente pas de type. On applique les règles
  comme sans marqueur, et la ligne de l'import nomme la clé ignorée, dans la liste des pertes du point 5. Aujourd'hui,
  c'est silencieux.
- **Contrôle du métamodèle** : le nom du marqueur ne peut pas être celui d'une propriété définie.
- **Un marqueur posé après coup l'emporte sur le type existant** (écart 3 d'Emmett, 01/12). Aujourd'hui, au
  réimport, un objet ou une relation déjà connu sous le même concept garde son type avant toute lecture du marqueur.
  Désormais : un marqueur **connu** et **différent** du type existant reclasse l'objet ou la relation par le chemin de
  `Reclassify` (rôles, contrôle des couples), et le rapport porte « reclassé de X en Y ». **L'absence de marqueur ne
  défait jamais un type** : sans marqueur, le type existant reste prioritaire, comme aujourd'hui.
  - Avant le temps C, le réimport écrit directement, comme toute valeur venue d'Archi (014), et la ligne du rapport
    rend le changement visible.
  - Au temps C, un changement de type est **une proposition parmi les autres** du point 5 : le valideur l'accepte ou
    la refuse, et l'appliquer passe par `Reclassify`. Aucune file de validation à part.
  - ~ Un fichier ancien réimporté peut proposer de revenir à un type changé depuis dans l'outil. Avant C, la ligne du
    rapport le montre ; au temps C, le valideur refuse.
- **L'export garde le concept d'origine et n'écrit le marqueur que s'il le faut** (écart 4 d'Emmett, 01/12). Même règle
  pour les éléments et les relations :
  - le concept écrit est le **concept d'origine** quand l'objet en a un, même si aucune règle de son type ne porte ce
    concept. Sinon, c'est le concept de la règle principale, ou le repli ;
  - le marqueur est écrit **si et seulement si** l'import de ce concept et de ces propriétés par les règles ne
    redonnerait pas le type. C'est un invariant testable : tout export se réimporte au même type.

  Une Serving marquée `realisation` ressort donc en Serving avec `ae.type = realisation`, au lieu de devenir une
  Realization.
- **Un type fixé n'est jamais défait par la matrice** (écart signalé par Emmett, 01/12). Le marqueur n'est pas gardé.
  Réappliquer la matrice (`Reclassify`) recalcule donc le type à partir du concept et des propriétés, et un partage de
  fichiers marqué redevient un nœud. La saisie a le même défaut : un type choisi dans l'outil est défait de la même
  façon, ce qui contredit le point 1.
  - **Un champ `TypeOrigin`** sur l'objet et sur la relation, à trois valeurs : `regle` (absent = `regle`, ancien JSON
    compris), `marqueur`, `saisie`. Il dit **d'où vient** `TypeKey`, et ne porte pas de second type.
  - **Qui le pose** : l'import pose `marqueur` quand le marqueur a décidé, sinon `regle`. Tout changement de type dans
    l'outil pose `saisie` : fiche, conversion du catalogue, `CreationPlan`. La fusion ou la suppression d'un type par
    l'administrateur garde l'origine.
  - **`Reclassify` ne touche que `regle`.** La simulation nomme à part les objets laissés (« type fixé par marqueur »,
    « type fixé par saisie »), et chaque ligne offre « rendre à la matrice », qui repasse l'objet à `regle`.
  - La garde actuelle (type sans règle, exporté au concept de repli) devient un cas de `marqueur`. Elle reste en place
    pour les objets d'avant ce champ.
  - ✗ **Écarté : garder le type lu dans le marqueur (`MarkedType`).** Ce serait deux types sur un objet, qui divergent
    au premier changement fait dans l'outil, sans couvrir la saisie.

Pour le point 3 : chaque transposition nommée a son marqueur, et il passe avant ses règles d'objets et de relations.
Le marqueur n'est pas une règle de propriétés, et la table de valeurs ne s'y applique pas.

## Conséquences

- **Schéma 7** : `Transcoding` passe dans `Transpositions[0]` (« Archi, conventions actuelles »), et les
  `ArchiPropertyName` passent dans ses règles de propriétés. Copie du fichier avant la reprise, comme pour les schémas
  précédents. Les reprises 5 et 6 s'appliquent aussi à un métamodèle importé (correctif 0.15.49) : la reprise 7 suit la
  même voie.
- **Types de la méthode** : quartier devient un type distinct de zone, avec une règle conditionnelle
  `Grouping` + `pos.niveau = quartier`. La reprise retype les objets existants par `Reclassify`, en simulation d'abord,
  et rend le nombre d'objets retypés. Les autres types de la méthode existent déjà sous d'autres libellés, ou sont des
  sous-types de création.
- **`Mastery`** : le verrou « venu d'Archi » disparaît. Les verrous des sources de la 005 et du catalogue restent.
  L'écran grise moins de champs, sans code propre.
- **`ArchimateExchange`** : l'import se fait en deux temps (calculer, puis appliquer). L'archivage d'office (`ArchiveMissing`)
  devient une proposition. Les règles de la 015 sur la provenance restent.
- **Les écrans et analyses ne changent pas** : ils lisent des rôles (002), jamais des clés de types ni des concepts.
  EV-06, EV-10 et la carte des capacités ne sont pas à reprendre, pourvu que les types de la méthode portent les mêmes
  rôles que les types qu'ils remplacent.
- **Couples permis** : `AllowedPairs` est vide sur tous les types de relations. Le temps A le remplit pour les types de
  la méthode (quartier dans zone, bloc dans quartier, application affectée au bloc, application réalisant une
  capacité). C'est ce qui permet à la création en deux gestes de proposer la bonne relation.
- **Contrôles nouveaux** (`Check`) : bloc hors quartier, quartier hors zone, niveau de capacité en désaccord avec l'arbre.
- **Coût** ≈ 110 à 170 k tokens, en trois temps :

  | Temps | Contenu | Coût |
  |---|---|---|
  | A, avant le code d'EV-11 | types de la méthode, `Method`, sous-types proposés à la création, reprise zone et quartier | ≈ 10 à 15 k |
  | B | schéma 7 (`Transpositions`, règles de propriétés, table de valeurs), seconde transposition « ArchiMate sans conventions » en donnée, recette M2 et M5 | ≈ 35 à 55 k |
  | C | l'outil maître : `Mastery`, import et export en deux temps avec la liste des pertes objet par objet, passage par la validation, écran de lecture d'une transposition, recette M3, M4 et M6 | ≈ 65 à 100 k |

  A suffit à EV-11 : le guide crée dans les types de la méthode, et G8 exporte par la matrice actuelle, qui sait déjà
  écrire `Grouping` + `pos.niveau`. B et C peuvent suivre EV-11 sans que son code soit à reprendre.

## Risques

- ◐ [blind_spot] **Tant que C n'est pas livré, Archi reste maître en pratique** (014 et 015 dans le code). Pendant ce
  temps, un objet créé par le guide puis exporté devient un objet d'Archi au réimport, et se verrouille. C'est le
  comportement actuel, il est connu. Il faut seulement ne pas annoncer « l'outil est maître » avant C.
  - **07/12/2026, refonte (026, 027 §8 point 4)** : le point 1 y est tenu par construction. Une saisie est rejouée à
    chaque construction, donc un réimport d'Archi ne l'écrase plus en silence. Le verrou « venu d'Archi » de
    `Mastery` est retiré **dans la branche de refonte seulement**, et les verrous « fait foi » restent.
  - **Sur `main`, on ne touche pas à `Mastery`.** Sans le rejeu des saisies, retirer le verrou ferait écraser une
    modification au prochain import d'Archi, sans prévenir : c'est le risque que le verrou couvre. `main` garde la
    014 jusqu'à ce que la refonte le remplace.
- Les objets déjà importés d'Archi sont « Validé » (valeur par défaut de `ArchiImportStatus`). Ils n'ont donc pas à
  être repris : la règle 5 ne s'applique qu'aux imports suivants.
- ~ [contestable] **Le premier import en « Proposé »** charge le valideur de quelque 440 objets (443 éléments sur
  Hydréane). C'est le prix de M6, et la
  validation en lot d'EV-11 le rend supportable. Si le PO préfère qu'un administrateur importe directement à l'état
  « Validé », c'est un réglage de l'import, pas une autre architecture.

## Écarté

- **Garder Archi maître et ajouter seulement des libellés de méthode** (option « non » de la note d'arbitrage) : le PO
  l'a écartée le 30/11.
- **Des types déduits de leurs voisins** : voir le point 4. Cela rend l'import dépendant de l'ordre, et le retypage non
  local.
- ~ **Faire de chaque sous-type un type** (machine virtuelle, grappe, poste…) : le mécanisme le permet sans code
  (règle `Node` + `asset.subtype`), mais cela défait la 009 et multiplie les types de l'infrastructure pour aucune
  règle propre. Ce que l'utilisateur voit (M1) s'obtient par la création. Un sous-type qui gagne des règles propres
  devient un type par simple réglage.
- **Une table d'identifiants par transposition dès maintenant** : Archi partage nos identifiants, et aucun autre
  format ne sert en aller-retour. On paierait une migration pour un besoin qui n'existe pas encore.
- **Une transposition écrite en code** (une classe par métamodèle) : M5 exige qu'elle se décrive sans code, et la
  forme de la 001 le permet déjà.

### Application du §5 · S4 · Retours partiels Archi

L’identifiant du modèle et la présence de dossiers ne prouvent pas que le XML est exhaustif. L’import classique et « Tout importer » préservent les objets, relations et vues absents. Utiliser le retour contrôlé pour décider des archivages individuellement. Les règles de mise à jour des éléments présents restent en vigueur.

Le premier classement Archi est accepté. Le remplacement d’un classement Archi existant exige un choix explicite de l’administrateur sur un modèle de même identifiant. Le client transmet `replaceFolders=true` pour ce seul fichier et conserve le choix pendant le rapprochement des identités. L’import groupé ne le demande jamais. L’absence de dossiers dans le XML ne vide pas l’arbre. Le changement de classement peut retirer des impacts déduits non qualifiés. Il incombe à l’administrateur de vérifier la complétude avant confirmation. Aucun XML supplémentaire n’est conservé pour cette décision.
