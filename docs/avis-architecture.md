# Avis d’architecture · API du dossier projet

La [décision 039](decisions/039-avis-d-architecture-et-comparaison-planifiee.md) distingue l’avis de la décision du comité. L’API intervient sur l’existant. Les routes sont fermées aux lecteurs, aux aperçus et aux vues métier. La préparation est accessible dès le rôle contributeur. Le rendu et le maintien exigent un valideur identifié hors mode ouvert.

## Préparer puis relire

Envoyer un brouillon avec `POST /api/avis`. Exemple fictif à adapter aux identifiants du référentiel.

```json
{
  "projectId": "projet-test",
  "text": {
    "alignment": "Partiel",
    "justification": "La reprise sur incident reste à vérifier.",
    "risks": "Interruption de service lors de la bascule.",
    "verdict": "reserves",
    "reservations": [
      {"condition":"Tester le retour arrière","responsible":"Exploitation","deadline":"2027-03-15"}
    ],
    "agentAssisted": false
  }
}
```

Omettre `scenarioId` pour le projet entier. Pour modifier un brouillon, reprendre tout le contenu avec son `id` et sa `version`. Le serveur renvoie l’identifiant. Relire avec `GET /api/avis?projectId=projet-test` et ajouter le même `scenarioId` si nécessaire. Pour abandonner un brouillon, envoyer sa version à `POST /api/avis/{id}/abandonner`.

## Rendre ou maintenir

Le valideur relit le dossier et l’avis. Il envoie `version`, `token` et `attested: true` à `POST /api/avis/{id}/rendre`. Une réponse 409 impose de relire le dossier, notamment après redémarrage du serveur. Aucun rejeu automatique. Le rendu remplace le précédent avis rendu sur le même périmètre et conserve son historique.

| Verdict | Condition au rendu |
|---|---|
| favorable | Aucune réserve |
| reserves | Au moins une réserve complète |
| defavorable | Motif dans `reason` |
| indetermine | Pièces manquantes dans `missing` |

L’alignement et sa justification sont requis. Afficher la mention de cumul si `samePerson` vaut vrai et la provenance déclarée selon `agentAssisted`. Le tableau `changed` énumère uniquement les sections modifiées. Les points d’attention ne sont calculés que pour un scénario retenu explicitement choisi. Pour maintenir un avis rendu, envoyer les mêmes champs et un motif `reason` à `POST /api/avis/{id}/maintenir`. Le maintien actualise la référence du dossier et conserve le texte rendu.

## Conservation

Le schéma 16 ajoute un registre vide à la lecture des anciens fichiers JSON. Les avis et leur historique sont dans les sauvegardes internes. L’export JSON d’échange les exclut et ne permet donc pas une restauration complète. Lire les [précautions du pilote protégé](stockage-protege.md) avant mise à jour. Utiliser uniquement des données fictives pour la recette.
