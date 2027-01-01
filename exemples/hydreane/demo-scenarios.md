# Démonstration guidée — scénarios et intervention terrain

Ce parcours utilise uniquement les données fictives d’Hydréane. Il sert à recetter les écrans actuels et à matérialiser le besoin de simplification décrit dans [la proposition de lots](../../docs/proposition-simplification-scenarios.md).

Deux projets sont utilisés :

- **PRJ-ITSM** pour comprendre les scénarios écartés, proposés et retenus, la frise, les impacts et les points d’attention ;
- **PRJ-FAC** pour comparer un scénario prévu et une copie terrain fictive, sans comité et sans publication.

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

> **Limite de gouvernance.** `T1 · Copie terrain fictive · VM-FACT-03` matérialise le résultat attendu d’un futur retour terrain. Son import ne vaut ni constat 4d, ni décision de comité, ni publication. Ses étapes restent « Prévue » et son scénario reste « Brouillon ».

## 2. Parcours A — comprendre Architecture par jalon avec PRJ-ITSM

1. Ouvrir **Décider › Projets**, puis **2027-Outil de gestion des services IT en SaaS**.
2. Dans **Dossier et impacts › Trajectoires**, retrouver :
   - **S1**, écarté, avec son motif ;
   - **S2**, retenu ;
   - **S3**, retenu, variante de S2.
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

Le bouton **Exporter** de cette page produit un **ZIP de consultation statique**, en lecture seule. Il ne produit pas le paquet d’intervention modifiable.

## 3. Parcours B — comparer le prévu et la copie terrain avec PRJ-FAC

Ouvrir **2027-Facturation en SaaS › Dossier et impacts › Trajectoires**. Deux scénarios autonomes sont présents.

| Donnée | S1 · Ajouter VM-FACT-02 à la facturation | T1 · Copie terrain fictive · VM-FACT-03 |
|---|---|---|
| Statut | **Proposé** | **Brouillon** |
| Date | 15/04/2027 | 16/04/2027 |
| Serveurs existants conservés | VM-FACT-01 et VM-FIN-01 | VM-FACT-01 et VM-FIN-01 |
| Serveur ajouté dans la projection | VM-FACT-02 | VM-FACT-03 |
| Adresse IP fictive | 192.0.2.20 | 192.0.2.21 |
| Flux vers VM-FIN-01 | SQL direct, port inconnu | SQL direct, **TCP 1433** |
| Comité ou publication | Aucun | Aucun ; ce cas ne vaut pas constat 4d |

Dans chaque scénario, utiliser **Voir le SI à cette étape** ou le sélecteur **SI regardé**. La projection contient **trois serveurs** dans le périmètre choisi. Revenir à **Existant** : VM-FACT-02 et VM-FACT-03 n’y existent pas. T1 ne rejoue pas les identifiants de S1 : c’est une copie autonome, pas une variante héréditaire.

### Résultat actuel dans Architecture par jalon

Ce résultat est volontaire dans le code actuel et montre la limite à simplifier :

- **P2** montre seulement S1, car T1 est un brouillon ;
- **P3** affiche « Aucun jalon daté pour un scénario retenu » ;
- **P4** ne propose aucun jalon ;
- **P5** affiche « Aucun changement » ;
- **P6** peut rester muet, alors qu’un message « non calculé » serait plus clair ;
- côté objets du référentiel, l’export statique se limite au **projet lui-même**, faute de scénario retenu qui touche des objets et leurs voisins.

### Résultat actuel de l’export hors ligne

Sur T1, **Emporter hors ligne** est disponible parce que le scénario est en brouillon. L’extrait 041 permet seulement de modifier :

- la date et la description de l’étape ;
- le nom et la description de l’objet envisagé ;
- les notes des changements.

Il ne permet pas de modifier l’adresse IP, le port, les flux, les propriétés ou les vues. Le nom de l’auteur est actuellement facultatif. Le retour est chiffré, expire après 30 jours et ne modifie que **ce même brouillon**, ligne par ligne après choix explicite. Sur S1, proposé, il faut d’abord faire une copie.

Le bouton **Examiner le retour terrain** de l’application normale est un autre cas, plus étroit : il concerne un **remplacement de serveur** dans un brouillon et exige le rôle valideur. Il n’apparaît pas pour les simples ajouts de T1.

## 4. Créer et faire avancer son propre scénario

1. Dans **Dossier et impacts › Trajectoires**, cliquer sur **Nouveau scénario**.
2. Cliquer sur **Modifier**, renommer l’étape, lui donner une date et ajouter de vrais changements : objet, relation, propriété, retrait ou remplacement. Une date seule ne remplit pas P4 ou P5.
3. Dans le sélecteur **Statut du scénario**, choisir **Proposé**, puis cliquer sur **Terminer**.
4. À ce stade, le scénario doit apparaître dans **P2**. P3 à P6 restent non calculés.
5. Avec un compte **valideur ou administrateur**, cliquer sur **Consigner la décision du comité** sous le scénario proposé. Choisir **Retenu**, saisir un motif, attester la décision puis enregistrer.
6. Rouvrir **Architecture par jalon** : les jalons datés et les changements du scénario retenu alimentent maintenant P3 à P6.

Si P2 reste vide alors que le scénario est bien **Proposé**, signaler le défaut. Ne pas cliquer sur **Constater et publier** pour ce seul essai de lecture : cette action écrit dans l’existant.

## 5. Ce que la démonstration prouve et ce qui reste à construire

| Besoin | État actuel démontré |
|---|---|
| Comparer des scénarios et projeter leur architecture | Disponible dans l’application |
| Consigner un brouillon sans comité | Disponible, mais invisible dans plusieurs analyses et exports |
| Exporter une architecture complète à modifier hors ligne | **Non disponible** |
| Modifier propriétés, flux et vues hors ligne | **Non disponible** |
| Rapporter le réalisé comme une copie liée au scénario initial | **Non disponible** ; le retour 041 modifie le même brouillon |
| Comparer prévu, constaté et existant actuel | **Non disponible** dans un même écran |
| Publier dans l’existant | Parcours 4d distinct, avec droits et validation |

La cible et le découpage proposé sont dans [Proposition de simplification des scénarios](../../docs/proposition-simplification-scenarios.md).

## 6. Contrôles automatiques du jeu

Depuis la racine du dépôt :

```bash
dotnet run --project backend/tests/AeTool.Tests -c Release -- --domaine InterventionDataset,VueProjet,Trajectory,FieldReturn,HorsLigne,Realise
```

Le domaine `InterventionDataset` vérifie le rejeu sans doublon, les trois serveurs projetés, l’existant intact, l’absence de rejeu des identifiants du prévu, le filtrage actuel de la page projet et les champs réellement exposés par l’extrait 041.
