# 032 — Liens vers des documents, page « À traiter » et tableaux de bord (tranche 1)

**État : Acceptée** (plan de lots ratifié par le PO le 10/12/2026, tranche 1). Elle consolide en une décision ce que le
PO a validé par notes le même jour :
- `shared/notes/note-liens-documents-colbert.md` ;
- `note-cas-d-usage-manquants-haussman.md` (arbitrages) ;
- `review/review-cas-d-usage-manquants-camille.md` ;
- `note-chiffrage-a-r-u16-colbert.md` ;
- `note-ev20-et-annuaire-colbert.md` ;
- `note-chiffrage-u21-colbert.md` ;
- `review/review-tableaux-de-bord-u21-camille.md`.

Elle s'appuie sur les points de vue de la 029. EV-20 suit la 023, avec son chemin juste. R, U16 et le reste d'U21
(tranche 3) feront l'objet d'une décision à part.

## Ordre de la tranche 1

L, puis EV-20 (023), puis A, puis U21 réduit à I1 à I4. Chaque lot ajoute au jeu Hydréane ce que sa scène de
démonstration demande.

## 1. L · Liens vers des documents, et réglages du métamodèle

1. **Un type de propriété « lien »** s'ajoute à texte, nombre, date et booléen (`PropertyTypes`). Il se pose par mise
   à niveau (`Upgrade`).
   - Une propriété peut porter plusieurs liens, chacun avec un libellé facultatif.
   - Vers Archi, il part comme un texte.
2. **Seuls `https://` et `http://` sont cliquables.**
   - Tout autre schéma est refusé à la saisie et à l'import (`javascript:`, `data:`…).
   - L'ouverture se fait dans un nouvel onglet, avec `rel="noopener noreferrer"`.
3. **Un chemin local ou réseau** (`C:\…`, `\\serveur\…`) est accepté.
   - Il s'affiche comme un chemin, avec « Copier le chemin ». Il n'est jamais cliquable.
   - **L'outil ne sert jamais un fichier du disque.** L'option « ouvrir sur le poste » n'est pas faite.
4. **Export** : une case par lien, « visible dans les vues exportées », décochée par défaut.
   - Cochée, le lien sort avec son adresse complète.
   - Un chemin local ou réseau ne sort jamais, et la fouille le traite comme une fuite.
5. **Placement** (forme de Camille) : une section « Documents » sur la fiche, et une ligne en P1 de la vue projet
   (031).
6. **Réglages du métamodèle.** Ce sont des données livrées et posées par mise à niveau, sans code :
   - les valeurs « développement métier » et « script » de l'origine d'une application ;
   - les propriétés de données et de souveraineté demandées par les scènes de démonstration ;
   - **la liste du protocole d'un flux** : Kerberos, NTLM, LDAP, LDAPS, SAML, OIDC et autre. Une valeur venue d'Archi
     hors de la liste est gardée et signalée, jamais refusée ;
   - une marque **« annuaire »** sur une application (l'AD, le SSO interne), pour I4.

## 2. A · Page « À traiter »

1. **Une page de travail, pour qui peut modifier.**
   - Elle s'annonce par une ligne en tête de l'Accueil.
   - Elle est absente des vues exportées et de l'aperçu d'un point de vue qui n'est pas celui du PO.
   - Elle ne recopie rien : chaque groupe renvoie à son écran.
2. **Les groupes** sont ceux de Camille :
   - fins de support ;
   - applications arrêtées mais encore hébergées ;
   - à décider après import ;
   - à reporter dans Archi ;
   - pas revus depuis 12 mois, par domaine ;
   - preuves périmées de l'évaluation du portefeuille (`Evidence`, datée).

   Le groupe « Projets » viendra avec R.
3. **« Revu le » est un champ à part**, et non `UpdatedAt`, qu'un import modifie.
   - Il ne bouge que sur une modification faite à la main, ou sur « Marquer revu », à l'unité ou en groupe.
   - Il est vide au départ, et la page le dit en une ligne.
4. **Le domaine d'un objet se déduit.** C'est la capacité de premier niveau qu'il sert, directement ou par son
   application. Une technologie prend le domaine de ce qu'elle héberge. Sinon, l'objet est « sans domaine ».
   On ne saisit pas de propriété.
5. **« Départ du référent »** est une propriété datée de l'application, donnée du métamodèle. Elle est seconde cause
   d'arrêt dans I1.
6. **Un seul calcul.** Les groupes sont calculés côté serveur, par des fonctions que les tableaux de bord appellent
   aussi. Deux nombres ne peuvent pas diverger.

## 3. U21 · Tableaux de bord (tranche 1 : I1 à I4)

1. **Une route par point de vue renvoie les cartes.**
   - Chaque carte a sa question, sa phrase réponse (calculée côté serveur), ses séries avec la part « inconnu », et le
     filtre de la liste à ouvrir.
   - La route lit par la vue (029). Au Métier, aucune case ne compte d'infrastructure, sans filtre carte par carte.
2. **Les graphiques sont dessinés en SVG par l'interface, sans bibliothèque.** Ce sont les formes de Camille, sans
   camembert.
   - L'export les montre avec leurs nombres écrits et leur tableau déplié.
   - La route est un instantané du manifeste, donc la fouille voit la phrase réponse et les libellés.
3. **La barre grise et la carte absente.**
   - Une donnée qui existe dans le modèle mais n'est pas renseignée est une barre grise, comptée dans le total.
   - Une carte dont la propriété n'existe pas encore n'est pas affichée.
4. **Placement.**
   - Les cartes du directeur vont au point de vue **Portefeuille**.
   - **Architecture** est un onglet du PO dans l'application, sans export.
   - La liste des cinq points de vue de la 029 ne change pas.
5. **Correction du 11/12/2026** : I1 (fins de support) et le groupe « Fins de support » d'« À traiter » dépendent
   d'**EV-22** (fins de support des socles, propagées aux applications ; 025). EV-22 n'est pas construit, et ne figurait pas
   au plan du 10/12. Tant qu'il ne l'est pas, le groupe est absent, et I1 ne porte que le départ du référent. Sa place
   dans le plan est soumise au PO.
6. **Pas de tendance dans le temps** : il n'y a pas d'instantanés datés (backlog).

## Coût (recalé ×3 le 10/12, après le réel du 029 lot 3)

| Lot | Tokens, de bout en bout |
|---|---|
| L, avec les réglages du métamodèle | ~15 à 27 k |
| EV-20, chemin juste (023) | ~55 à 90 k |
| A, avec le départ du référent et les preuves périmées | ~45 à 70 k |
| U21, I1 à I4 | ~60 à 95 k |
| **Tranche 1** | **≈ 175 à 280 k** |

Le chiffre compte la recette de bout en bout et l'outillage de test, qui font environ la moitié du coût réel.

## Conséquences

- Un document reste dans son outil (SharePoint, Excel). L'outil n'en garde que l'adresse.
- Le référentiel gagne une liste de travail pour le PO et un état lisible pour un lecteur, à partir d'un même calcul.
- **Risque** : les premières semaines, « pas revu » et « départ du référent » seront presque tout gris. C'est voulu :
  c'est la mesure de ce qu'on ne sait pas.
