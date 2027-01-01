# 038 — Confidentialité élevée sur poste bureautique et échanges maîtrisés

**Exigence du PO adoptée. Solution technique proposée, à éprouver avant mise en service.**

Chaque décision d’architecture indique la finalité, les données minimales, les lecteurs autorisés, les copies et leurs durées, le responsable, le risque résiduel, le coût sur poste courant et les tests d’interopérabilité. Documenter les écarts et solliciter le RSSI avant arbitrage. Cette exigence s’applique aussi aux démonstrations, aux exports hors ligne et aux journaux.

## Situation de départ

Le stockage de [011](011-stockage-fichier-generalisation.md) charge le référentiel en mémoire. Dans AeTool.Api, Storage/JsonFileStore.cs et JournalFile.cs écrivent du JSON lisible. BackupStore.cs compresse la sauvegarde du référentiel et du journal. Elle ne contient pas tout le dossier de données. Sources/SourceStore.cs protège les secrets de connexion par ASP.NET Core Data Protection. KeyStorage.cs protège ses clés par DPAPI sous Windows, ailleurs par les droits du répertoire.

Dès maintenant, utiliser un volume chiffré, des comptes nominatifs, un dossier accessible au seul compte d’exécution, des sauvegardes protégées et une écoute limitée au poste pour un usage individuel. Réserver le mode ouvert aux tests fictifs. Le chiffrement du volume laisse les copies lisibles une fois extraites. En attendant les preuves ci-dessous, utiliser des données fictives pour qualifier le niveau élevé.

## Option proposée après cadrage urbaniste et revue sécurité

- Chiffrer et authentifier chaque fichier avec une bibliothèque maintenue, au niveau des adaptateurs de stockage. Couvrir référentiel, comptes, sources, qualification, caches persistants, temporaires, copies de migration et sauvegardes. Pour le journal en ajout, prévoir des segments authentifiés et vérifier leur ordre et leur complétude. Conserver les écritures atomiques et la compatibilité des schémas.
- Écarter en première intention le chiffrement par champ ou par ligne. Le graphe entier est chargé, ses liens et sa structure sont sensibles et le découpage augmenterait le nombre de clés et la complexité de la migration. Réexaminer ce choix si plusieurs périmètres exigent des clés indépendantes ou si le stockage change.
- Séparer la clé de données de sa protection locale par le système. Prévoir un secours indépendant du poste et du compte, conservé séparément sous contrôle de l’organisation. Définir détenteur, rotation, révocation, durées et procédure de récupération avant migration. Interdire le retour silencieux au clair, la création d’un référentiel vide faute de clé et le remplacement d’une copie avant vérification.
- Le chiffrement protège notamment contre la copie du dossier. Une session compromise peut lire les données qu’elle est autorisée à ouvrir. Maintenir les droits et projections côté serveur, le verrouillage du poste et la limitation des exports.

## Échanges

Séparer stockage interne et formats d’échange. Projeter les données autorisées avant sérialisation. Pour une CMDB, proposer le CSV minimal compatible. Pour Archi et draw.io, conserver les identifiants, les relations et les propriétés autorisées. Pour un transfert hors ligne, protéger l’extrait pour son destinataire, qui l’ouvre dans un espace protégé avant utilisation par l’outil tiers. Prévoir un canal sécurisé pour les flux directs. Limiter la durée des copies lisibles et informer le destinataire des conditions de suppression. Une publication statique téléchargée ne peut pas être rappelée à distance.

## Preuves attendues avant validation technique

1. Sur un PC bureautique témoin, mesurer ouverture, mémoire, écriture et restauration à 6 et 50 Mo. Fixer avec l’exploitation les seuils acceptables. Vérifier la reprise après interruption de migration et le traitement des anciennes copies en clair.
2. Sur données fictives, copier le dossier hors poste, rechercher les marqueurs sensibles dans toutes les copies et vérifier le refus sans clé ou après altération, sans fuite ni écrasement.
3. Restaurer sur un second poste avec le secours après rotation. Tester séparément la sauvegarde applicative et la reprise complète. Vérifier graphe, journal, comptes et droits. Prévoir la ressaisie des secrets liés au poste.
4. Comparer les résultats lecteur métier et lecteur complet, y compris les liens, totaux et exports statiques. Tester la lecture par chaque outil tiers et le réimport des formats prévus, sans secrets ni données hors périmètre.

La revue documentaire ne vaut ni recette exécutée ni homologation. Voir [l’auto-évaluation](../securite.md).

### S4 · Classement des vues Archi

Seul le modèle complet transporte les dossiers Archi. Un extrait de vues omet le bloc `organizations`, y compris les ancêtres partagés. Les noms et les descriptions de ces dossiers peuvent révéler d’autres projets. Le destinataire perd donc le chemin de classement dans un extrait. Les droits restent inchangés. Cette omission évite de sérialiser l’arborescence et ne nécessite aucun service supplémentaire.

Le propriétaire du référentiel vérifie les textes libres et les propriétés avant remise. L’exploitation et le RSSI précisent les conditions de conservation des copies lisibles. Un retour partiel de même identifiant peut entraîner des archivages lors d’un import complet. Utiliser un référentiel vierge pour la [recette des vues](../recette-vues.md).
