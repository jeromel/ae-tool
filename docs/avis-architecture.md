# Avis d’architecture · API du dossier projet

La [décision 039](decisions/039-avis-d-architecture-et-comparaison-planifiee.md) distingue l’avis de la décision du comité. L’API intervient sur l’existant. Les routes sont fermées aux lecteurs, aux aperçus et aux vues métier. La préparation est accessible dès le rôle contributeur. Le rendu et le maintien exigent un valideur identifié hors mode ouvert.

## Essayer sur Hydréane

Dans **Projets**, ouvrir « 2027-Outil de gestion des services IT en SaaS » puis **Avis**. Le lecteur ne voit pas cet onglet. Un contributeur peut choisir le projet entier ou un scénario, cliquer sur **Nouvel avis** et enregistrer un brouillon. Une réserve mentionne la condition, le responsable et la date prévue.

1. Proposer un avis défavorable pour absence de test de retour arrière. Indiquer l’alignement, la justification et le motif.
2. Avec un compte de valideur, relire le dossier et confirmer le rendu. Le serveur refuse un dossier devenu périmé. Le cumul des rôles est signalé si la même personne prépare et rend.
3. Choisir **Consigner la décision du comité**. Par exemple, autoriser uniquement un site pilote. Indiquer l’instance et la date si connues. Confirmer que l’arbitrage a eu lieu. Le choix reste indépendant du verdict et rejoint le registre sous la nature « à préciser ».
4. Rouvrir le projet pour retrouver la décision auprès de l’avis. **Imprimer l’avis** produit une sortie restreinte sans la décision. Le porteur contrôle les copies et leur diffusion.

![Essai sur dossier fictif Hydréane](avis-hydreane.png)

La décision appartient au registre. L’export JSON inclut son texte mais exclut les avis, les identifiants de citation et leurs modifications dans l’historique. Éviter de recopier les informations de l’avis dans le texte de la décision.

Après les deux compilations, lancer `python3 outils/recette-avis.py` avec Chromium, Playwright et pdftotext disponibles. Cette recette démarre un serveur temporaire et crée trois comptes locaux fictifs. Un chemin PNG facultatif conserve une capture du dossier de démonstration.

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
