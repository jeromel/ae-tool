# Démonstration guidée — scénarios et dossier de terrain

Ce parcours utilise uniquement les données fictives d’Hydréane. Il sert à comprendre les scénarios, à faire un aller-retour terrain de **deux à trois serveurs** et à recetter la simplification demandée dans [la proposition de lots](../../docs/proposition-simplification-scenarios.md).

Deux projets sont utilisés :

- **PRJ-ITSM** pour comprendre les scénarios écartés, proposés et retenus, la frise, les impacts et les points d’attention ;
- **PRJ-FAC** pour comprendre les statuts avec S1 et T1, puis faire le dossier de terrain avec **S0**, qui part d’exactement deux serveurs.

## 1. Charger le pack de démonstration

Sur une instance vide, ouvrir **Tenir à jour › Sources › Fichiers de « Tout importer »** et déclarer les fichiers dans cet ordre. Les chemins doivent être accessibles depuis la machine qui exécute l’application, pas seulement depuis le navigateur.

| Ordre | Fichier | Nature à choisir |
|---:|---|---|
| 1 | `hydreane-referentiel.xml` | Modèle Archi |
| 2 | `hydreane-referentiel-urbanisation.xlsx` | Classeur d’urbanisation |
| 3 | `hydreane-catalogue-donnees-flux.xlsx` | Catalogue des données et des flux |
| 4 | `trajectoires-prj-itsm.json` | Trajectoires des projets |
| 5 | `trajectoires-prj-fac.json` | Trajectoires des projets |
| 6 | `decisions-hydreane.json` | Décisions d’architecture, facultatif |

Enregistrer la liste puis ouvrir **Tenir à jour › Imports et exports › Tout importer**. Si le catalogue demande des arbitrages, les traiter avant de comparer les compteurs détaillés.

Après le classeur d’urbanisation, **38 applications** sont notées. Les deux fichiers de trajectoires sont rejouables : le second chargement remplace les scénarios de **leur propre projet**, sans doublon et sans retirer ceux de l’autre projet.

> **Limite de gouvernance.** S0, S1 et T1 sont des exemples fictifs. Leur import ne vaut ni constat 4d, ni décision de comité, ni publication. T1 matérialise un ancien résultat attendu ; **S0 est le point de départ du nouvel aller-retour**.

## 2. Parcours A — comprendre Architecture par jalon avec PRJ-ITSM

1. Ouvrir **Décider › Projets**, puis **2027-Outil de gestion des services IT en SaaS**.
2. Dans **Dossier et impacts › Trajectoires**, retrouver **S1** écarté, **S2** retenu et **S3** retenu, variante de S2.
3. Ouvrir **Architecture par jalon** et vérifier les résultats suivants. Les rôles provisoire et cible y sont déduits, ils ne sont pas saisis dans la liste des scénarios.

| Écran | Résultat attendu |
|---|---|
| P1 | S2 est provisoire jusqu’à S3 ; S3 est la cible déduite. |
| P2 · Scénarios étudiés | **3 scénarios** : S1, S2 et S3. |
| P3 · Trajectoire | **J1 au 01/03/2027** et **J2 au 30/09/2027**, cette dernière date venant du projet de migration de la messagerie. |
| P4 · Impacts | Les jalons J1 et J2 sont sélectionnables. « Applications et données » est cochée par défaut ; les autres couches sont un choix de lecture, pas une saisie. |
| P5 · Changements | **8 lignes** : 6 à J1 et 2 à J2, scénarios retenus seulement. |
| P6 · Points d’attention | Des contrôles calculés sont présents ; leur nombre dépend des données et de la date de lecture. |

Pour lire sans interpréter le dessin, utiliser d’abord **P5**, puis ouvrir les objets cités. Dans P4, les signes ont un sens textuel : `+` ajouté, `~` modifié, `−` retiré, gris inchangé et pointillé couche non cochée.

Le bouton **Exporter en lecture seule (ZIP)** produit un **ZIP de consultation statique** du projet et du périmètre calculé. Il ne permet ni modification hors ligne ni retour terrain. Ce n’est pas le dossier de terrain modifiable.

## 3. Parcours B — comprendre les statuts avec S1 et T1

Ouvrir **2027-Facturation en SaaS › Dossier et impacts › Trajectoires**. Trois scénarios sont présents :

| Scénario | Rôle dans la démonstration | Statut | Projection |
|---|---|---|---|
| **S0 · Préparer l’intervention sur les deux serveurs** | Point de départ du dossier de terrain | **Proposé** | VM-FACT-01 et VM-FIN-01, soit **deux serveurs** ; leur flux SQL est à confirmer |
| **S1 · Ajouter VM-FACT-02 à la facturation** | Exemple de proposition avec un serveur prévu | **Proposé** | Les deux existants plus VM-FACT-02, adresse fictive 192.0.2.20 |
| **T1 · Copie terrain fictive · VM-FACT-03** | Ancien exemple de résultat, autonome | **Brouillon** | Les deux existants plus VM-FACT-03, adresse fictive 192.0.2.21 et port TCP 1433 |

S1 et T1 ne se rejouent pas entre eux : T1 n’est pas une variante héréditaire de S1. Dans chaque scénario, **Voir le SI à cette étape** montre le résultat projeté ; **Existant** ne contient ni VM-FACT-02 ni VM-FACT-03.

### Résultat attendu dans Architecture par jalon

Aucun scénario de PRJ-FAC n’est retenu :

- **P2** montre **S0 et S1** avec le statut « proposé » ; T1, en brouillon, n’y apparaît pas ;
- **P3**, **P4**, **P5** et **P6** affichent « non calculé : aucun scénario n’est retenu », sans faux choix de jalon, sans compteur zéro trompeur et sans contrôle « Vérifié, sans point » ;
- l’en-tête indique la prochaine action : proposer un scénario dans Trajectoires, puis le faire retenir par un valideur ou un administrateur ;
- l’export statique reste limité au **projet lui-même**, faute de scénario retenu qui touche des objets et leurs voisins. Ce résultat limité n’est pas une architecture complète à emporter.

## 4. Parcours C — faire le dossier de terrain de deux à trois serveurs avec S0

### 4.1 Emporter

1. Dans **PRJ-FAC › Dossier et impacts › Trajectoires**, repérer **S0**, proposé. Choisir **J1 · Vérifier les deux serveurs sur site**.
2. Cliquer sur **Emporter le dossier de terrain**. Le fichier contient les éléments modifiés et leurs voisins directs : ici les deux serveurs, leur flux et les vues utiles, pas tout le référentiel.
3. Noter le mot de passe affiché une seule fois et le transmettre par un canal différent du fichier. Enregistrer la page HTML puis l’ouvrir dans un navigateur à jour, sans serveur.

### 4.2 Modifier sur site

Dans la page autonome, suivre les cinq sections :

1. **Options** : saisir le nom de l’intervenant et la date fictive du **16/04/2027**. Ces deux informations sont obligatoires. Le nom reste déclaré, non vérifié.
2. **Calendrier** : si nécessaire, préciser la description de l’étape ou une note. Une valeur laissée absente n’est pas supprimée.
3. **Changements** :
   - ajouter un objet **VM-FACT-03**, de type **noeud** ;
   - lui donner les propriétés fictives `asset.subtype = VM` et `adresse-ip = 192.0.2.21` ;
   - ajouter un **flux** de VM-FACT-03 vers **VM-FIN-01**, nommé « Transmission des écritures à SQL Server » ;
   - compléter ce flux avec `connect.protocol = SQL direct` et `flow.destination-port = TCP 1433`.
4. **Cartographie** : choisir une vue qui montre les deux serveurs. Déplacer une forme, ajouter la forme de VM-FACT-03 et, si les deux formes nécessaires sont présentes, ajouter le trait du nouveau flux. Les positions sont des pixels ; les autres formes de la vue restent inchangées.
5. **Points à vérifier** : corriger les dépendances signalées. Pour un nouveau flux, sélectionner aussi son objet et ses deux extrémités. Enregistrer le **JSON chiffré de retour**.

La page n’envoie rien et ne conserve rien après fermeture. Supprimer le HTML, le JSON et leurs copies après la recette.

### 4.3 Rapporter et arbitrer

1. Revenir sur **S0 › Trajectoires** et cliquer sur **Rapporter un dossier de terrain**. Choisir le JSON.
2. Lire les colonnes **Prévu**, **Constaté sur site** et **Existant actuel**. Les conflits sont montrés en premier. **Rien n’est coché d’avance.**
3. Choisir d’abord **VM-FACT-03**, puis les relations, formes et traits qui en dépendent, puis les autres lignes utiles. Une sélection incomplète est refusée sans créer de brouillon partiel.
4. Cliquer sur **Créer le brouillon avec…**. Un **nouveau brouillon lié à S0** apparaît et reçoit le focus. Son nom se termine par « constat terrain » et sa provenance indique S0, l’auteur et la date.
5. Ouvrir la dernière étape **Constat terrain** du nouveau brouillon : la projection contient **trois serveurs**, VM-FACT-01, VM-FIN-01 et VM-FACT-03, avec les propriétés, le flux et les positions choisis.
6. Vérifier que **S0 est inchangé** et que **VM-FACT-03 n’existe pas dans Existant**. Rapporter une seconde fois le même JSON est refusé, même après suppression du brouillon créé : le reçu d’usage unique est conservé.

Un ancien fichier 041 est reconnu à l’ouverture avec un avertissement : il garde son ancien comportement dans le brouillon courant. Il n’y a qu’un seul bouton pour les **nouveaux** exports.

### 4.4 Publier séparément, seulement hors recette

Le retour ne publie rien. Pour écrire dans l’existant, il faut ensuite faire proposer puis retenir le nouveau brouillon selon le parcours de comité, et laisser un **valideur** constater chaque étape dans l’ordre. Une vue se publie « comme prévu » ou « non réalisée ». **Ne pas faire cette publication pendant la recette** : elle écrit dans l’existant.

## 5. Créer et faire avancer son propre scénario

1. Dans **Dossier et impacts › Trajectoires**, cliquer sur **Nouveau scénario**.
2. Cliquer sur **Modifier**, renommer l’étape, lui donner une date et ajouter de vrais changements : objet, relation, propriété, retrait ou remplacement. Une date seule ne remplit pas P4 ou P5.
3. Choisir **Proposé**, puis **Terminer**. Le scénario apparaît dans **P2** ; P3 à P6 restent « non calculé » tant que rien n’est retenu.
4. Avec un compte **valideur ou administrateur**, cliquer sur **Consigner la décision du comité**. Choisir **Retenu**, saisir un motif, attester puis enregistrer.
5. Rouvrir **Architecture par jalon** : les jalons datés et les changements du scénario retenu alimentent P3 à P6.

Si P2 reste vide alors que le scénario est bien **Proposé**, signaler le défaut. Ne pas cliquer sur **Constater et publier** pour ce seul essai de lecture.

## 6. Ce qui est démontré et ce qui reste à recetter

| Besoin | Preuve technique disponible | Reste à faire |
|---|---|---|
| Comparer des scénarios et projeter leur architecture | Disponible dans l’application | Recette utilisateur |
| Distinguer « non calculé », zéro calculé et résultat présent | Messages et tests livrés | Recette utilisateur R2-A |
| Emporter un périmètre utile à modifier | S0 exporte deux serveurs, leur flux et des vues | Recette sur poste et navigateur cible |
| Modifier propriétés, flux, identités, vues et positions hors ligne | Page autonome chiffrée et tests deux → trois serveurs | Recette utilisateur R2-C |
| Créer un brouillon lié sans toucher à l’origine | Provenance persistée et reçu à usage unique | Recette utilisateur R2-D |
| Comparer prévu, constaté et existant actuel | Trois colonnes, conflits individuels et refus atomiques testés | Recette utilisateur R2-D |
| Publier dans l’existant | Parcours valideur distinct, vues comprises | Ne pas confondre avec le retour terrain |

La navigation simplifiée et son utilisation par des personnes non architectes restent à recetter à **1920 × 1080**. La revue qualité indépendante demandée sur `fa90fc8` n’a pas abouti après trois erreurs `bad gateway` : elle reste à replanifier et n’a pas été simulée. Les compteurs R2 ne sont pas changés par les seuls tests automatiques.

## 7. Contrôles automatiques du jeu

Depuis la racine du dépôt :

```bash
dotnet run --project backend/tests/AeTool.Tests -c Release -- --domaine InterventionDataset,Terrain,HorsLigne,Trajectory,Realise,Publication
```

- `InterventionDataset` vérifie le rejeu sans doublon, S0 à deux serveurs, les vues emportées, les anciens cas S1/T1 et l’existant intact.
- `Terrain` vérifie le fichier chiffré, l’auteur et la date, le passage à trois serveurs, les propriétés, les flux, les positions, les trois colonnes, les conflits, les refus atomiques, l’expiration et le rejeu après suppression **ou annulation** du brouillon.
- `HorsLigne` vérifie que l’ancien format 041 reste lisible et que son ancien contrat n’a pas changé.
- `Realise` et `Publication` vérifient que la publication reste une opération valideur séparée.

## 8. Recette utilisateur à réaliser

Cette checklist doit être exécutée par une personne qui découvre le parcours, idéalement à **1920 × 1080**, au clavier et avec le navigateur cible. Les tests automatiques ne cochent pas ces cases à sa place.

### R2-A · Comprendre

- [ ] Sur **PRJ-FAC › Architecture par jalon**, retrouver S0 et S1 « proposés », comprendre que T1 est absent de P2 et lire la prochaine action.
- [ ] Lire dans P3, P4, P5 et P6 la raison « non calculé », sans compteur zéro trompeur ni « Vérifié, sans point ».
- [ ] Expliquer avec ses propres mots la différence entre **Exporter en lecture seule (ZIP)** et **Emporter le dossier de terrain**.
- [ ] Recommencer dans **Choix et calendrier** et sur **PRJ-ITSM**, où les scénarios retenus alimentent P3 à P6.

### R2-B · Simplifier

- [ ] Trouver S0, l’étape à emporter, le bouton d’export et le bouton de retour sans aide.
- [ ] Suivre les cinq sections dans l’ordre et revenir en arrière sans perdre le contexte.
- [ ] Lire les noms, les boutons, les états vides et les messages d’erreur ; noter tout vocabulaire technique ou toute action ambiguë.

### R2-C · Intervenir

- [ ] Ouvrir le HTML avec le mot de passe, renseigner son nom et la date, ajouter VM-FACT-03, ses propriétés et son flux.
- [ ] Modifier une position et ajouter une forme et un trait dans une vue.
- [ ] Corriger une dépendance signalée dans **Points à vérifier**, puis enregistrer le JSON.

### R2-D · Consolider

- [ ] Retrouver les trois colonnes et expliquer chaque valeur avec ses propres mots.
- [ ] Constater qu’aucune ligne n’est cochée, choisir les dépendances dans l’ordre et créer le brouillon lié.
- [ ] Vérifier que S0 et Existant n’ont pas changé, que la projection du nouveau brouillon a trois serveurs et que le même JSON est refusé au second essai.
- [ ] Expliquer pourquoi la publication valideur est une action séparée.

Consigner la personne, la date, le navigateur, la résolution, les réussites et les difficultés. **R2-A reste partiel et R2-B/C/D restent à vérifier tant que cette recette, la revue qualité à replanifier et le traitement de leurs écarts bloquants ne sont pas faits.**
