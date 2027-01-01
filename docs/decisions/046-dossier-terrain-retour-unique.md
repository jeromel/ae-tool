# 046 · Dossier de terrain chiffré enrichi et retour à usage unique

**État : direction technique acceptée par le PO le 1er janvier 2027 pour des données fictives ; implémentation réalisée dans `fa90fc8` et `5aa3333`, revue qualité indépendante non réalisée et recette humaine à faire.** Les avis urbaniste, architecte, sécurité et UX ont été rendus séparément avec `mistral-large-latest`, après lecture des personas SOFIA. Trois tentatives de revue qualité sur `fa90fc8` ont échoué avec `bad gateway`, sans produire de bilan ; aucune revue n’a été simulée. Le canal du mot de passe avec le RSSI et le passage aux données réelles restent ouverts.

## Contexte

Le besoin est un aller-retour unique : proposer dans le Dossier, emporter le périmètre utile, modifier sur site objets, propriétés, flux, vues et identités, puis rapporter le réalisé. L'extrait 041 est trop limité et le ZIP Projet est en lecture seule. Les reviews ont confirmé le besoin tout en demandant des arbitrages sur le périmètre, le rejeu, les libellés et le format.

## Décisions du PO

1. **Périmètre minimal.** Le fichier contient les objets et relations modifiés, leurs voisins directs nécessaires à la compréhension, les vues et positions utiles, avec identifiants stables, valeurs d'avant et provenance. Il ne contient jamais tout le référentiel. La projection et les droits sont recalculés côté serveur.
2. **Format existant enrichi.** Le fichier chiffré actuel est étendu par des ajouts versionnés, sans second format. Les anciens fichiers restent lisibles. La provenance terrain est distincte de `StartScenarioId`, qui conserve son rôle d'héritage de variante.
3. **Retour à usage unique.** L'empreinte du retour est enregistrée et toute réutilisation est refusée, même avant l'échéance de 30 jours. Le sceau ne donne aucun droit.
4. **Constat lié et comparaison.** Le retour crée un brouillon lié au scénario et à l'export d'origine. Il compare Prévu / Constaté sur site / Existant actuel. Rien n'est coché d'avance ; les conflits sont arbitrés individuellement. Plan et existant restent intacts jusqu'à validation séparée.
5. **Identité et libellés.** Auteur et date d'intervention sont obligatoires ; l'auteur hors ligne reste déclaré et non vérifié. Les sections sont Options, Calendrier, Cartographie, Changements et Points à vérifier. Les actions lisent « Exporter en lecture seule (ZIP) » et « Emporter le dossier de terrain ». Avis reste à sa place.

## Précisions d’implémentation

- Les routes 041 et leur contrat sont conservés. La version 2 utilise la même enveloppe `ae-tool-retour`, le même AES-256-GCM, PBKDF2 à 600 000 itérations et le même sceau DataProtection. Le panneau reconnaît un ancien fichier et affiche son comportement historique ; les nouveaux exports utilisent tous la version 2.
- L’export est ouvert aux scénarios **Brouillon, Proposé, En instruction et Retenu**, sur une étape prévue d’un projet actif. Les scénarios écartés ou réalisés se copient d’abord. Le contributeur exporte et rapporte ; le valideur publie séparément.
- Le schéma de stockage passe à **18**. `FieldReturnProvenance` porte le scénario et l’étape d’origine, la marque d’export, l’auteur, la date d’intervention et l’empreinte du fichier brut. `FieldReturnReceipts` conserve les empreintes après suppression du brouillon, annulation, remise à zéro ou restauration. Le scénario d’origine cité ne peut pas être supprimé.
- Les objets, descriptions, propriétés et relations sont projetés par les changements de scénario existants. Les vues utilisent `PlannedView`, partagé par la projection et la publication : formes, traits, positions et documentation ne sont jamais écrits directement dans l’existant pendant le retour.
- Une sélection incomplète, un jeton périmé, une valeur hors métamodèle ou une erreur de projection refuse tout le retour sans créer de brouillon partiel. Une absence dans le JSON ne vaut pas suppression : les retraits ont un marqueur explicite et leurs dépendances sont arbitrées.
- Limites conservées : retour à 30 jours, fichier chiffré de 4 Mio, requête de 5 Mio, 2 000 éléments et les longueurs de champs 041. La page autonome n’envoie aucune requête et révoque l’URL de téléchargement après 10 secondes.

## Exigences conservées

- Droits côté serveur sur export, lecture, retour, comparaison, compteurs et publication ; aucune agrégation d'une donnée exclue.
- Fichiers temporaires contrôlés, rejeu refusé, erreurs distinguées de « non calculé » et refus atomiques sans mutation.
- Données fictives uniquement jusqu'à l'avis du RSSI. S3 et S4 restent ouverts.

## Vérification

Preuves exécutées sous Linux avec .NET 10.0.405 sur données fictives :

- suite backend complète **899/899** dans `5aa3333` ;
- ciblage `Terrain,InterventionDataset` **11/11** : proposé → export → trois serveurs, propriété, flux et vue → nouveau brouillon lié ; auteur/date, plafond du fichier, expiration, conflits, dépendances, rejeu après suppression **et après annulation**, capture filtrée et publication séparée d’une vue ;
- `InterventionDataset` 5/5 : S0 emporte exactement VM-FACT-01 et VM-FIN-01, leur flux et des vues à positions modifiables ; S1/T1 et le rejeu d’import restent cohérents ;
- frontend **287/287**, contrôles d’architecture **8/8**, compilation Angular et regroupement statique réussis ; bundle initial **503,21 ko**, avertissement inchangé de **3,21 ko**, `statique/app.js` **1 670 943 octets** ;
- `node --check` sur `terrain.js` et `extrait.js`, et `git diff --check` : réussis.

La revue qualité indépendante sur un commit exact n’a pas abouti : trois appels ont répondu `bad gateway`, sans bilan exploitable. Aucun navigateur ou Playwright n’était disponible dans le sandbox. **La revue qualité à replanifier et la recette humaine à 1920 × 1080 restent requises avant de modifier les compteurs R2.** Le guide de recette est [`exemples/hydreane/demo-scenarios.md`](../../exemples/hydreane/demo-scenarios.md).
