# 041 · Emporter un scénario, le modifier hors ligne et trier le retour

Construite pour le jalon 4c, sur données fictives. Les choix de rôle, de champs, de protection et de durée attendent la confirmation du propriétaire.

## Contexte

Un chef de projet doit travailler sur un poste sans accès à l'outil, puis rapporter ses changements. L'export ZIP de la vue Projet (029, 031) reste en lecture. Il écarte les brouillons et emporte les voisins : il ne convient pas.

## Décision

1. **Objet.** Un scénario en brouillon, et lui seul. Un scénario proposé ou décidé se copie d'abord. Un contributeur emporte, un contributeur rapporte.
2. **Champs.** Date et description d'une étape prévue, nom et description d'un objet envisagé, note d'un changement. Ajouter ou retirer un objet ou un flux se demande dans une note. Une date qui dépend d'un autre projet ne se modifie pas.
3. **Contenu.** Le nom du projet, le scénario, le nom et le type des éléments qu'il cite. Aucune fiche, aucun voisin, aucune propriété, aucune valeur d'avant, aucun autre projet nommé par l'outil, même cité par un changement. Un texte libre peut en citer un : la personne qui emporte le relit.
4. **Extrait.** Une page HTML qui s'ouvre sans serveur. Son contenu est chiffré (AES-256-GCM, clé dérivée du mot de passe). Le serveur tire le mot de passe et le montre une fois. La page n'envoie rien et ne garde rien.
5. **Retour.** Un fichier chiffré, avec un sceau que seul ce référentiel sait lire. Le sceau porte les valeurs de départ et l'échéance, 30 jours. Il prouve l'origine et ne donne aucun droit. Le serveur ne garde aucune copie.
6. **Tri.** Chaque ligne est applicable, en conflit, déjà faite, impossible ou non valide. Une valeur non valide s'écarte seule. Rien n'est coché d'avance. Le serveur refait tout le contrôle à l'écriture. Seul le brouillon change.
7. **Trace.** Le journal relie le départ et le retour par une empreinte courte. Le nom de l'auteur hors ligne est déclaré, non vérifié.

## Conséquences

- Le modèle de la page est incorporé aux deux publications, serveur et portable. C'est la seule exception à 022, et il ne contient aucune donnée.
- L'exigence de 038 est satisfaite en partie. Le fichier seul est illisible, mais il est protégé pour qui a le mot de passe, pas pour une personne nommée.
- Un extrait ne se rappelle pas. L'échéance ferme le retour, pas la lecture.
- Le fichier et le mot de passe suivent deux canaux différents. Une messagerie peut bloquer une page chiffrée : le canal est à fixer avec le RSSI.
- Les données réelles restent exclues jusqu'à l'avis du RSSI.
- Constater le réalisé, traiter les écarts de flux et publier dans l'existant relèvent de 4d.
