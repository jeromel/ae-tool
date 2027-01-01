# 045 · Un pack d’intervention unique et référence R2

**État : direction produit acceptée par le propriétaire du produit ; cadrage architectural en attente.** Cette décision consigne les principes ratifiés, sans valoir revue urbaniste, avis sécurité, recette UX ou validation qualité.

## Contexte

Le besoin est de proposer une architecture, d’emporter le périmètre qui change, d’intervenir sur site, d’amender la copie et de rapporter le réalisé. L’export Dossier est en lecture seule et l’aller-retour 041 n’expose actuellement que des champs limités : ni l’un ni l’autre ne couvre ce besoin. Deux exports proches pour un même usage rendent le parcours difficile à comprendre.

## Direction produit acceptée

1. **Un point d’entrée.** Le pack d’intervention part du Dossier. L’export statique devient une sortie secondaire de consultation, pas un second aller-retour à choisir.
2. **Consigner puis valider.** Une intervention peut être consignée sans comité préalable dans un brouillon. Le plan et l’existant restent intacts jusqu’à une validation séparée ; la publication n’est jamais déclarée par le seul fichier.
3. **Une intervention identifiée.** Le nom de l’auteur et la date d’intervention sont obligatoires. Hors ligne, l’auteur est déclaré et non vérifié ; cette déclaration ne donne aucun droit.
4. **Une nouvelle référence.** R2 compte un jalon de réception par lot, R2-A à R2-D, et démarre à 0/4. R1 est archivée avec ses compteurs historiques et sa correspondance. Les compteurs transverses A et S sont repris à l’identique, sans valider le nouveau périmètre. La maintenance A2 reste distincte.

## Besoin cible à faire cadrer

- Le pack doit contenir le prévu en lecture et une copie modifiable « Constat terrain » : objets, propriétés, relations, flux, vues et positions nécessaires, avec identifiants stables et provenance. Le cas de réception est le passage de deux à trois serveurs.
- Le retour doit créer un brouillon de constat lié au scénario et à l’export d’origine, sans écrasement. La comparaison « Prévu », « Constaté sur site » et « Existant actuel » doit distinguer les lignes conformes, modifiées, ajoutées, retirées, déjà présentes, en conflit ou impossibles. Rien n’est coché d’avance et les conflits sont arbitrés individuellement.
- Ces exigences décrivent le résultat attendu, pas une conception technique validée. Le modèle de provenance, le format du pack, les droits, le chiffrement, les conflits et la publication restent à instruire.

## Limites et décisions encore ouvertes

- La navigation cible et la vue simple sont à prototyper avec l’UX, puis à faire recetter à 1920 × 1080 par des personnes non architectes.
- Avant R2-C/D, l’urbaniste doit être consulté seul en premier, ses orientations transmises, puis la sécurité et les revues indépendantes réellement organisées.
- Les données réelles restent exclues jusqu’à l’avis du RSSI. S3 et S4 restent ouverts ; des tests automatisés ne remplacent pas leurs qualifications.
- Les limites de champs et de contenu de 041 décrivent l’existant. Leur remplacement technique est à instruire ; les règles de constat et de publication de 042 ne sont pas affaiblies.

## Conséquences

R2-A peut terminer les messages d’écran, les libellés des exports et la recette utilisateur. R2-B attend un prototype. R2-C/D ne commencent pas leur conception technique sur la seule base de cet accord. Aucun jalon R2 n’est fermé par la démonstration Hydréane, les tests automatisés ou la présente ADR.
