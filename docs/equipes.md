# Travailler à plusieurs équipes sur un même jalon

Le [suivi](avancement.md) est la référence commune. Chaque équipe peut utiliser son propre fournisseur et ses propres modèles. La coordination passe par des branches Git, des contrats de rôle versionnés et des preuves rejouables. Les équipes n’ont pas besoin de partager leurs sessions.

Pour le lot technique de maintenance A2, utiliser [les huit actions et leur mandat](maintenance.md) avec la [carte du code](carte-du-code.md).

Pour le pilote CSV de consolidation A2, consulter [le périmètre et les critères de fin](consolidation-a2.md) avant de réserver les fichiers.

## Démarrer depuis un dépôt à jour

Dans un clone dédié à l’équipe, trouver la branche d’intégration avec [le guide de reprise](reprise.md), puis la récupérer et ouvrir une branche de travail. Exemple pour une contre-vérification de 2d avec Git et Python 3.11 ou plus récent. Sous Windows, remplacer `python3` par `py -3.11` si nécessaire.

```sh
git fetch origin BRANCHE_INTEGRATION
git switch -c equipe-b/2d-recette FETCH_HEAD
python3 outils/mission.py
python3 outils/mission.py 2d --mode recette
```

La commande sans argument liste les jalons ouverts. Pour développer, utiliser `--mode realisation`. Transmettre la mission produite au coordinateur du fournisseur choisi. Il vérifie que `git rev-parse HEAD` correspond à la révision indiquée. Si les équipes démarrent à des moments différents, repartir du même commit communiqué par l’intégrateur. Ne pas reprendre un répertoire de travail utilisé par une autre équipe.

## Se répartir les fichiers avant de coder

Inscrire dans le canal de coordination autorisé ou la description d’une demande de fusion les éléments suivants. Éviter les données de l’entreprise et les détails de sécurité dans les espaces publics.

| Champ | Exemple de répartition pour 2d |
|---|---|
| Jalon et base | 2d, empreinte complète donnée par la commande |
| Équipe A | Réalisation sur branche dédiée, code des connecteurs et tests internes |
| Équipe B | Recette indépendante sur `equipe-b/2d-recette`, nouveaux fichiers `outils/recette-2d-*.py` et `docs/recette-2d.md` uniquement |
| Contrat entre équipes | Scénarios fictifs, comportement observable, formats et erreurs attendues. Distinguer une simulation d’une connexion réelle |
| Intégrateur unique | Responsable désigné de la branche d’intégration, des fichiers communs et du suivi |
| Retour | Commit, chemins modifiés, commandes et résultats, écarts, hypothèses et décisions en attente |

Cette répartition est une proposition. La valider entre coordinateurs avant les écritures. En cas de chevauchement, réserver le fichier à une équipe ou séquencer les changements. Pour comparer deux implémentations concurrentes, les isoler et choisir une seule version avant intégration. Le propriétaire du produit tranche les désaccords de fond.

## SOFIA et confidentialité

Lire [AGENTS.md](../AGENTS.md), le [routage](../sofia/sofia.md) et les [conventions](../sofia/shared/conventions.md). Chaque rôle reçoit son contrat `sofia/<rôle>/AGENTS.md` et les références indiquées. Adapter les modèles aux capacités du fournisseur. Compter les coordinateurs dans le plafond SOFIA pour une même mission, répartir les créneaux entre équipes ou séquencer. Signaler les limites de délégation et les revues non réalisées.

Les échanges privés restent dans le clone de chaque équipe. Ne jamais ajouter de force les fichiers ignorés. Partager uniquement la demande expurgée, les preuves reproductibles et les décisions structurantes. Utiliser des exemples fictifs. Aucun jeton, trousseau, fichier de production ni export réel dans les instructions ou les commits. Les droits Git et l’autorisation d’utiliser un fournisseur sont gérés séparément par le propriétaire.

## Intégrer une seule fois

Après publication autorisée des branches, l’intégrateur récupère les deux références. Exemple avec deux branches de travail sur le même dépôt.

```sh
git fetch origin
python3 outils/mission.py --comparer origin/equipe-a/2d-realisation origin/equipe-b/2d-recette
```

La comparaison locale porte sur les chemins modifiés dans les commits depuis l’ancêtre commun. Elle renvoie 0 si les chemins sont disjoints, 1 si des chemins sont communs et 2 en cas d’erreur. Elle ne réserve aucun fichier, ne voit pas les travaux non publiés de l’autre équipe et ne détecte pas les incompatibilités fonctionnelles.

Relire les deux diffs, intégrer sur une branche de validation, puis rejouer les tests de chaque équipe sur le résultat combiné. Vérifier `git diff --check`, `python3 outils/verifier-sofia.py` et `python3 outils/verifier-avancement.py`. Chaque coordinateur vérifie localement ses missions déléguées avec `--mission SUJET` du vérificateur SOFIA. Seul l’intégrateur met à jour le suivi et son historique après validation. Aucun jalon supplémentaire par équipe.
