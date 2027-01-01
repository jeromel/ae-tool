# AE Tool · Avancement de la version

**Référence active · R2**, créée sur accord explicite du propriétaire du produit et consignée dans [la décision 045](decisions/045-pack-intervention-reference-r2.md), précisée pour le dossier de terrain par [la décision 046](decisions/046-dossier-terrain-retour-unique.md). [R1 est archivée](archives/avancement-r1.md) avec ses compteurs historiques : produit 16/16, architecture 3/3, sécurité 2/4. Chaque lot R2 compte pour **un jalon de réception**, repris de la preuve de réception de la proposition approuvée ; aucun sous-jalon n’est créé.

| Périmètre | Jalons vérifiés | Prochaine preuve attendue |
|---|---:|---|
| R2-A · Comprendre | 0/1 | Faire recetter par un utilisateur les messages de statut, la prochaine action et la distinction des exports livrés dans `a719747` |
| R2-B · Simplifier | 0/1 | Faire réussir la navigation livrée à 1920 × 1080 par des personnes non architectes |
| R2-C · Intervenir | 0/1 | Faire réaliser la revue qualité, traiter ses écarts et recetter le dossier hors ligne deux → trois serveurs |
| R2-D · Consolider | 0/1 | Faire réaliser la revue qualité puis recetter la comparaison à trois colonnes, la provenance et les refus sans mutation |
| A · Architecture initiale reprise | 3/3 | Maintenir les dépendances et la navigation en non-régression ; organiser les revues requises par R2-C/D |
| S · Sécurité ajoutée reprise | 2/4 | Qualifier S3 sur deux postes Windows et S4 avec les outils tiers réels autorisés |

**Produit · 0/4 jalons vérifiés, 0/4 lots entièrement clos (référence R2).** R2-A est partiel ; R2-B, R2-C et R2-D sont à vérifier. Les compteurs A et S sont repris à l’identique de R1 : ils ne valent pas validation du nouveau périmètre R2.

**Jalon en cours · R2-A.** Le jeu Hydréane, les messages « non calculé », les libellés des exports, les tests et le guide sont livrés dans [la PR #5](https://github.com/jeromel/ae-tool/pull/5), avec le correctif du faux « Vérifié, sans point » dans `a719747`. Les implémentations techniques R2-B/C/D sont ajoutées dans `fa90fc8` et `5aa3333` sans changer les compteurs avant recette. Reste la recette par un utilisateur, décrite dans [le guide](../exemples/hydreane/demo-scenarios.md#8-recette-utilisateur-à-réaliser), et une revue qualité à replanifier après trois échecs `bad gateway`. La maintenance A2 reste à 5/8, avec l’action 6 comme première action non vérifiée. S3 et S4 restent ouverts.

## Règles de lecture

- **Vérifié** signifie que le résultat défini est démontré sur le périmètre indiqué. **Partiel** indique un résultat utilisable avec un écart connu. **À vérifier** signale une preuve manquante. Seul « Vérifié » compte.
- Un lot R2 ferme quand son unique critère de réception est vérifié. La clôture de la version exige aussi le traitement des qualifications transverses ouvertes et des revues requises. Une dérogation doit être explicite et tracée.
- Les résultats R1 restent un historique et des preuves de non-régression. Ils ne ferment aucun jalon R2. Un défaut rouvrant un jalon fait baisser son compteur.
- Découper une tâche, ajouter un test ou améliorer une performance ne crée aucun jalon. Aucune échéance ni estimation en jours n’est déduite des compteurs.

## Critères de fin R2

| ID | Résultat attendu | État | Preuve disponible ou écart restant |
|---|---|---|---|
| R2-A | Retrouver seul les scénarios, leur statut, la prochaine action et le contenu de chaque export | Partiel | [PR #5](https://github.com/jeromel/ae-tool/pull/5), `a719747` puis dossier de terrain : jeu PRJ-FAC complété par S0, messages « non calculé », libellés des exports et guide. Huit faux contrôles « Vérifié » sans scénario retenu supprimés. Reste la recette par un utilisateur |
| R2-B | Suivre le projet avec une navigation et une lecture simplifiées, à 1920 × 1080, clavier et retour conservés | À vérifier | Export unique, cinq sections et retour à trois colonnes implémentés ; recette à 1920 × 1080 par des personnes non architectes encore requise |
| R2-C | Emporter le périmètre nécessaire, consulter et amender hors ligne propriétés, flux, vues et identités, puis créer un brouillon de retour | À vérifier | S0 et tests deux → trois serveurs disponibles dans [le guide](../exemples/hydreane/demo-scenarios.md) et le domaine `Terrain` (`fa90fc8`) ; revue qualité non réalisée après trois erreurs de passerelle et recette utilisateur restantes |
| R2-D | Comparer prévu, constaté et existant actuel, arbitrer les conflits et ne publier qu’après validation | À vérifier | Provenance, reçus à usage unique, trois colonnes, droits et refus atomiques testés (`fa90fc8`, `5aa3333`), y compris après annulation ; revue qualité non réalisée et recette utilisateur restantes |
| A1 | Maintenir les dépendances orientées vers le domaine et démontrer une commande via un port transactionnel | Vérifié | Résultat R1 repris à l’identique ; [archive](archives/avancement-r1.md) et tests de dépendances en non-régression |
| A2 | Appliquer les principes hexagonaux, Onion et DDD aux parcours engagés | Vérifié | Résultat R1 repris à l’identique. La maintenance A2 est un suivi distinct, toujours à 5/8 avec l’action 6 à reprendre |
| A3 | Uniformiser la navigation et les composants réutilisables, avec lisibilité à 1920 × 1080 | Vérifié | Résultat R1 repris pour son ancien périmètre. Il ne ferme pas R2-B, qui exige une nouvelle recette utilisateur |
| S1 | Protéger les fichiers internes, le journal, les annexes et les sauvegardes | Vérifié | Résultat R1 repris à l’identique ; qualifications à maintenir lors des nouveaux échanges R2-C/D |
| S2 | Détecter la remise simultanée d’un ancien dossier et de son ancien trousseau | Vérifié | Résultat R1 repris à l’identique ; [archive](archives/avancement-r1.md) |
| S3 | Qualifier Windows sur le poste témoin et reprendre après rotation sur un second poste | Partiel | Repris sans changement : banc Linux et reprise locale vérifiés ; Windows, seuils et second poste à éprouver |
| S4 | Vérifier avec les outils tiers les échanges autorisés et l’absence de données hors périmètre | Partiel | Repris sans changement : essais réels, raccordement CMDB et ouverture Archi à qualifier avant données réelles |

## Correspondance R1 → R2

| Anciens jalons R1 | Traitement dans R2 |
|---|---|
| 1a, 1b, 1c, 1d | Socle R1 archivé. Non-régression dans R2-A ; aucun nouveau jalon et aucun compteur repris dans le produit R2 |
| 2a, 2b, 2c, 2d | Socle R1 archivé. Non-régression dans R2-A et R2-D selon le sujet ; raccordements réels toujours suivis par S4 |
| 3a, 3b, 3c, 3d | Socle R1 archivé. Non-régression dans R2-A et R2-B ; les échanges tiers restent suivis par S4 |
| 4a | R2-B pour la comparaison simplifiée et R2-C pour le cas serveur. L’ancien résultat vérifié ne ferme pas les nouveaux critères |
| 4b | R2-B pour la navigation de décision et R2-D pour la validation séparée de la publication |
| 4c | R2-C pour le pack unique enrichi. L’aller-retour 041 limité reste un historique, pas la preuve du nouveau critère |
| 4d | R2-D pour la provenance, la comparaison à trois colonnes et la publication après validation |
| A1, A2, A3 | Repris dans les compteurs transverses à l’identique. A3 alimente R2-B sans le fermer ; la maintenance A2 reste séparée à 5/8 |
| S1, S2 | Repris dans les compteurs transverses à l’identique |
| S3, S4 | Repris à l’identique avec leurs états partiels et leurs preuves manquantes ; ils restent ouverts dans R2 |

## Gestion des changements

Depuis la racine, contrôler la référence active et l’archive avec `python3 outils/verifier-avancement.py` ou `py -3 outils/verifier-avancement.py` sous Windows.

R2 fixe les quatre identifiants R2-A à R2-D, leurs critères de réception et le jalon unique par lot. Pour changer ce périmètre, présenter l’écart, son motif et son effet sur le décompte au propriétaire du produit. Après son accord explicite seulement, archiver la référence courante avec ses compteurs et créer la suivante avec sa correspondance. Les demandes nouvelles restent hors décompte en attendant cette décision.

## Historique des points de contrôle

| Référence du code | Mouvement | Produit | Architecture | Sécurité |
|---|---|---|---|---|
| 69dd1da (base de code) | Activation documentaire de R2 sur accord explicite du PO · [R1 archivée](archives/avancement-r1.md) avec 16/16, 3/3 et 2/4. À cette référence de code, jeu PRJ-FAC, guide et proposition livrés dans [la PR #5](https://github.com/jeromel/ae-tool/pull/5) ; R2-A partiel, autres lots à vérifier. Construction 892/892 backend et 282/282 frontend sous Linux, .NET 10. Maintenance A2 inchangée à 5/8 ; aucune revue indépendante simulée. | 0/4 | 3/3 | 2/4 |
| a719747 | R2-A partiel · P3 à P6 distinguent « non calculé », zéro calculé et résultat présent dans Architecture par jalon et Choix et calendrier. Huit faux contrôles « Vérifié, sans point » sans scénario retenu supprimés. Libellés « Exporter en lecture seule (ZIP) » et « Constat hors ligne — champs limités », guide et recette utilisateur à réaliser. Construction sous Linux, .NET 10 : 892/892 backend, 287/287 frontend, 8/8 architecture, 0 avertissement et 0 erreur de compilation. Bundle 503,21 ko, avertissement inchangé de 3,21 ko ; statique 1 668 204 octets. Recette utilisateur non faite ; compteur inchangé, aucune revue indépendante simulée. | 0/4 | 3/3 | 2/4 |
| `fa90fc8`, `5aa3333` | Implémentation technique R2-B/C/D · dossier de terrain chiffré enrichi, modification hors ligne des objets, propriétés, flux, vues et positions, comparaison à trois colonnes et nouveau brouillon lié sans mutation de l’existant. Hydréane S0 passe de deux à trois serveurs ; ancien format 041 conservé. Preuves sous Linux, .NET 10.0.405 : **899/899 backend**, ciblage **11/11**, **287/287 frontend**, **8/8 architecture** ; bundle 503,21 ko, dépassement inchangé de 3,21 ko, statique 1 670 943 octets. Annulation sans rejeu prouvée dans `5aa3333`. Revue qualité demandée sur `fa90fc8` mais **non réalisée** après trois erreurs `bad gateway` ; aucun navigateur disponible, recette humaine à 1920 × 1080 requise. Compteurs inchangés ; tokens indisponibles. | 0/4 | 3/3 | 2/4 |

L’historique complet de R1 est conservé dans [son archive](archives/avancement-r1.md).
