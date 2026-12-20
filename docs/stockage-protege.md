# Pilote de stockage protégé sur poste individuel

**Données fictives uniquement.** Ce pilote de la [décision 038](decisions/038-confidentialite-poste.md) est facultatif. Il ne convertit aucun dossier existant. L’installation standard conserve son fonctionnement et ses fichiers lisibles. Un seul processus peut écrire dans le dossier.

## Périmètre

| Support | Traitement |
|---|---|
| referentiel.ae | Instantané authentifié et chiffré du graphe et du journal réunis |
| Sauvegardes .json.gz.ae | Compression en mémoire puis protection liée au nom du fichier. Garder son nom lors du téléchargement |
| Temporaires de ces écritures | Seul le contenu déjà protégé passe par le remplacement atomique |
| Données annexes | Comptes, profils et résultats de sources, configuration et rapports de lots, ateliers et historiques de dessin sont protégés par fichier. Leurs noms, tailles et dates restent visibles. |
| Hors dossier | Les fichiers échangés, les publications, les traces externes et les fichiers d’import restent à sécuriser séparément. |

Le pilote utilise ASP.NET Core Data Protection avec une finalité distincte pour les sauvegardes. Le trousseau dédié doit rester hors du dossier de données et hors de toute racine web ou synchronisation. Sous Windows, DPAPI le lie au compte. Hors Windows, les clés sur disque restent en clair et dépendent des permissions et du chiffrement du volume. La copie des clés et du dossier ensemble peut suffire à lire les données. Un processus exécuté sous le compte autorisé peut accéder au contenu.

## Premier essai

Sur un volume chiffré, préparer deux répertoires locaux vides, disjoints et privés, sans liens symboliques. Restreindre les deux au compte d’exécution (sous Unix, mode 700). Utiliser un profil de lancement dédié, une écoute locale et l’authentification nominative habituelle. Exemple de paramètres pour Windows, à ajouter à la commande de démarrage de l’API.

```text
--DataPath=C:\AE-Test\donnees\referentiel.ae
--Storage:KeyDirectory=C:\AE-Test\cles-pilote
--Storage:InitializeProtected=true
```

Le premier code d’installation en mode local est affiché sur la console interactive uniquement. Ne pas rediriger la sortie de cette première exécution. Le dossier contient un marqueur v2. Le précédent pilote v1 est refusé pour éviter de confondre des fichiers annexes lisibles avec des fichiers protégés.

Dès le deuxième démarrage, retirer le dernier paramètre. Conserver les deux chemins absolus. Ne jamais réinitialiser pour contourner une erreur. Vérifier la mention « Pilote sur données fictives » dans **Sauvegardes**. Ajouter un objet fictif, sauvegarder, relancer et restaurer. Le contenu métier des échanges autorisés reste dans les formats habituels. Les exports sont à protéger séparément.

## Reprise et limites

- Conserver une copie cohérente hors ligne, application arrêtée, avec le marqueur caché `.ae-protected`, le fichier principal et les sauvegardes. Sécuriser le trousseau séparément. Prévoir aussi les autres données de l’application selon le [guide d’exploitation](exploitation.md).
- Un fichier principal absent, altéré ou de schéma incompatible bloque l’ouverture. Après interruption, préserver tous les fichiers, y compris les temporaires. Reprendre une copie complète vérifiée dans un autre dossier isolé. Le pilote ne promeut pas automatiquement un temporaire et ne sait pas recréer le dossier à partir du seul téléchargement.
- Un inventaire authentifié dans le dossier des clés contrôle les fichiers actifs au redémarrage. Remplacer un fichier par une ancienne copie valide sans remettre aussi l’inventaire bloque l’ouverture. Restaurer simultanément les deux dossiers à une date antérieure reste indétectable sans témoin indépendant. Une interruption entre écriture et mise à jour de l’inventaire peut imposer une reprise du dossier complet. L’historique est authentifié en bloc. Chaque ajout réécrit le graphe et le journal, y compris lors des connexions.
- Le trousseau se crée uniquement à l’initialisation. La rotation automatique est désactivée à la réouverture. Le secours indépendant du compte Windows, la rotation et les migrations restent à concevoir et éprouver. Aucun engagement de récupération après perte du compte ou des clés.
- Avant déploiement, exécuter la recette complète de la décision 038, dont la reprise sur un second poste et les mesures de mémoire et de latence à 6 et 50 Mo. Les essais dans deux répertoires d’une même machine ne couvrent pas ces situations.
