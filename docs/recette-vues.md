# S4 · Échanger une vue avec Archi ou draw.io

Utiliser un référentiel fictif isolé. Le XML et le fichier draw.io sont lisibles en clair. Avant échange réel, faire valider le destinataire, le canal, les droits sur les copies, le délai de suppression et le responsable avec le RSSI. Ne pas déposer de modèles internes dans un éditeur en ligne.

## Contrôle reproductible dans AE Tool

Depuis la racine avec .NET 10, exécuter `dotnet run --project backend/tests/AeTool.Tests -c Release -- --domaine Export,Drawio,Layout,Scope,Composition,Catalogue,ArchiPending`. Les tests S4 examinent les contenus et leurs références après relecture. Le domaine Scope contrôle aussi les restrictions du compte métier. La réussite de ces tests internes ne qualifie pas les logiciels tiers.

## Recette sur poste avec les éditeurs

1. Préparer deux projets fictifs sous un parent commun. Placer des textes témoins distincts dans le nom et la description du parent et du projet exclu, ainsi que sur une application absente de la vue. Choisir une vue composée avec deux applications reliées. Consigner leurs identifiants et celui du flux.
2. **Archi.** Exporter la vue seule au format d’échange ArchiMate. Vérifier l’absence du bloc `organizations` et de tous les témoins. Le fichier complet sert de contrôle positif pour les dossiers Archi. Le nom du modèle, les libellés, les textes libres et les propriétés des éléments inclus peuvent rester visibles. Contrôler aussi les associations d’impact entre objets retenus.
3. Importer le XML dans un modèle Archi de test vierge. Vérifier les occurrences, le sens du flux et la disposition. Déplacer une occurrence, réexporter au format d’échange puis relire dans un référentiel AE Tool vierge dédié au test. Comparer les identifiants, la position et les liens. Rejouer ensuite sur une copie de test préremplie, sans cocher le remplacement du classement. Vérifier que les vues, objets et relations étrangers restent actifs et que les dossiers sont inchangés. Pour la simulation locale sans éditeur, exécuter `python3 outils/recette-retour-archi.py` après compilation de l’API et de l’interface avec les prérequis de la [recette CMDB](recette-cmdb.md).
4. **draw.io.** Depuis une vue draw.io active, télécharger la copie de mise en page. Rechercher tous les témoins de l’étape 1 et refuser le fichier si un seul apparaît. Vérifier les libellés, les références `aeRef` et les liens. Les noms et les conditions sur les flux peuvent être lisibles. Dans l’éditeur local, déplacer une forme et enregistrer sans changer l’identifiant de page. Dans AE Tool, examiner le retour sur la même installation et avec le même compte. Appliquer le déplacement et vérifier que les autres formes et les données métier restent inchangées.
5. Pour chaque outil, consigner version, système, date, nombre de formes et de liens attendus et observés, résultat et écarts sans données métier. Refuser le transfert en cas de témoin inattendu. Supprimer les copies après contrôle selon la règle convenue.

## Retour partiel après rapprochement et « Tout importer »

Lancer `dotnet run --project backend/tests/AeTool.Tests -c Release -- --domaine ImportAll`. Les deux tests S4 utilisent un modèle fictif avec deux projets et rejouent le même scénario avec et sans dossier dans l’extrait.

- Le premier lancement groupé bloque sur un homonyme. La vue BI reste inchangée.
- Dans l’import classique, l’administrateur rattache l’objet entrant à la fiche locale existante. La vue BI reprend cette référence.
- Le lancement groupé suivant importe le nouveau titre et la nouvelle position de la forme sans recréer de fiche. Le projet ITSM, les liens témoins, sa vue, ses impacts et le classement restent inchangés.

Le test passe par les API d’AE Tool. Il simule la retouche du fichier XML et ne qualifie pas la réécriture par un éditeur tiers.
