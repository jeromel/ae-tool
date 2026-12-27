# Travail en cours sur cette branche

État provisoire, réécrit à chaque livraison. La méthode pour le lire et le vérifier est dans [le guide de reprise](reprise.md). Le [suivi](avancement.md) reste la seule référence des jalons et des compteurs.

## Jalon en cours · 2d

Constaté en simulation sur données fictives. Aucun raccordement réel. Le jalon reste « À vérifier ».

| Sujet | État |
|---|---|
| Import, rejeu, modification et conflit entre sources par API | Fonctionne |
| Projets par le client générique, avec le type `projet` | Fonctionne, test automatisé à ajouter |
| Lecture incomplète signalée, disparus dits non fiables | Livré, trois cas restants ci-dessous |
| Réponse interrompue ou total mal formé, message clair | Livré |
| Application liée au rapport affiché, sinon 409 | Livré |
| Connexion directe aux sources, sans proxy (019, précision) | Livré, proxy Windows non essayé |
| Avis d'architecture, EF-24, et comparaison planifiée | Cadrage urbaniste commencé, puis architecte et securite, ADR 039 prévue |

Derniers tests sur les corrections, Linux et .NET 10 : 775/775 serveur, 266/266 interface. Contre-vérification par un agent qualite distinct du dev, livraison acceptée avec réserve sur la lecture incomplète.

## Prochaine action

1. Lecture avec des lignes répétées entre pages : `fetched` compte les répétitions dans `RestSourceClient.cs`, la lecture passe pour complète.
2. « Tout importer » n'indique pas qu'une source a été lue en partie (`ImportAll.cs`).
3. Page plafonnée par la source sous la taille demandée, sans total ni lien : passe pour complète. Arbitrage ci-dessous.
4. Après un 409 sur une source fichier, choisir un fichier masque « Relire le rapport » (`reconcile.ts`).

## Fichiers réservés

Équipe Claude, sur la branche qui porte cette note, le 2026-12-27, pour les quatre points ci-dessus : `RestSourceClient.cs`, `ImportAll.cs`, `frontend/src/app/pages/source/`, l'écran de « Tout importer » et leurs tests. Les autres fichiers sont libres.

Un point de sécurité instruit pendant ce lot est corrigé par la connexion directe.

Intégrateur : à désigner par le propriétaire.

## Arbitrages attendus du propriétaire

1. Page plafonnée : un appel de plus par lecture pour vérifier la fin (recommandé) ou limite documentée.
2. Comparaison planifiée : comparer seulement (recommandé, conforme à la [décision 005](decisions/005-sources-externes.md)) ou aussi appliquer.
3. Avis d'architecture : préparé par un agent architecte selon le propriétaire. Confirmer qu'une personne le valide.
4. Raccordement réel de l'outil de projet : accès et authentification.
5. Registre des décisions sans écran : le noter ou non comme écart de 4b.
