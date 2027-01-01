# Vérifier un export ponctuel vers une CMDB

L’export produit un fichier en clair. Il ne modifie aucune CMDB. Le flux régulier reste dirigé de la CMDB vers AE Tool.

## Contrôle local sur données fictives

Après compilation Release de l’API et des tests, puis construction de l’interface, exécuter `python3 outils/recette-csv-cmdb.py` avec .NET 10, Chromium et Playwright Python. Le script utilise un dossier temporaire, une session locale et un profil fictif. Il compare le fichier aux lignes visibles du projet Hydréane et vérifie que les colonnes hors sélection sont absentes.

## Recette avec le gestionnaire de chaque CMDB

1. Sur une instance de test, convenir du gabarit et des droits. Préparer un objet connu et un nouvel objet fictif. Conserver un relevé initial pour contrôler les doublons.
2. Dans Sources externes, ouvrir **Exporter un CSV pour la CMDB**. Vérifier le profil et son identifiant. Choisir les objets ou le projet. Pour une création, ajouter le nom et les champs exigés par le destinataire. Le mode écarts ajoute une colonne Changement et ne transmet pas les relations.
3. Vérifier les avertissements, les catégories et les identifiants manquants. Les transformations ne sont pas automatiquement inversées. Une propriété répétée bloque sa colonne sur tout le périmètre, même après les 20 premières lignes. La décocher ou corriger la fiche avant de relancer.
4. Télécharger dans un dossier protégé. Tester l’import en simulation si disponible, avec UTF-8 et séparateur point-virgule. Vérifier que le code existant retrouve la bonne fiche, que le nouvel objet est créé une seule fois et qu’aucun champ absent ne disparaît. Contrôler les accents, les zéros initiaux et les valeurs neutralisées pour tableur.
5. Consigner produit, version, gabarit, date, nombres attendus et obtenus et verdict sans données métier. Supprimer les copies aux deux extrémités selon la durée convenue avec le RSSI.

Avant toute donnée réelle, faire valider le destinataire, le canal de transfert, le stockage et la durée de conservation. Une recette locale seule ne qualifie ni EasyVista, ni GLPI, ni iTop.
