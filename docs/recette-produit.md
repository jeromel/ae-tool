# Recette produit

Une case cochée correspond à une vérification effectuée. Les cas ouverts restent à démontrer.

## P0 — Stockage protégé sur poste

- [x] [Pilote isolé](stockage-protege.md) du référentiel, journal et sauvegardes. Essais de mauvaise clé, altération, restauration et téléchargement.
- [x] Protéger les annexes internes et refuser un ancien instantané face à un inventaire récent. Le téléchargement de sauvegarde reste limité au graphe et au journal.
- [x] Transfert hors ligne, rotation par copie, refus de cible incomplète, reprise X.509 entre profils Linux et [mesures synthétiques](stockage-protege.md).
- [ ] Avant données sensibles, éprouver le secours sur un autre PC, détecter un retour simultané du dossier et du trousseau, mesurer sur poste témoin et vérifier les échanges tiers selon [038](decisions/038-confidentialite-poste.md).

## P0 — Une seule fiche par serveur

Avant correction, le chargement du serveur CMDB MAT-01 puis de l’objet Archi id-srv produisait deux fiches SRV-APP-01 au lieu d’une.

- [x] Suspendre l’import XML classique avant d’écrire les objets quand une fiche correspond. Exiger une décision explicite.
- [x] Relier les deux identités. Recharger le XML puis relire le CSV. Conserver une fiche serveur et son code matériel, huit objets au total dans le modèle de test.
- [x] Retrouver id-srv sur l’élément et dans les relations de l’export XML.
- [x] Permettre deux homonymes distincts et bloquer une collision d’identifiants ou un rattachement devenu incompatible.
- [x] Qualité du référentiel — détecter les noms ou alias communs de même type, comparer les références et les liens. Recherche par code matériel et ouverture de fiche vérifiées dans Chromium à 1 920 × 1 080 sur une copie Hydréane avec un homonyme ajouté.
- [x] Fusion Archi et source tabulaire unique après aperçu administrateur. Test automatisé des relations, vues, propriétés, conflits, aperçu périmé et réimport. Confirmation, rechargement et annulation via API vérifiés sur une copie Hydréane dans Chromium.
- [x] Rediriger les impacts et changements prévus dans un scénario indépendant en brouillon. Projection du nouveau nom et du flux vérifiée par test. Sur copie Hydréane avec scénario de test, vérifier dans Chromium la liste des usages de SRV-DC-01 et la confirmation, puis contrôler les identifiants dans l’export JSON et annuler via API.
- [x] Trois instances, noms divergents sans alias, report, choix explicite entre deux impacts, conservation des références et annulation. Recette API et parcours Chromium sur données fictives.
- [x] Recette API draw.io et import en masse. Une version ambiguë reste à décider. Refus de reprendre une autre ligne, un fichier modifié ou un lot périmé. Chromium a ouvert le fichier initial, puis affiché le refus 409 après rejeu du lot sans changer le dessin.

Preuves reproductibles dans les tests [du connecteur](../backend/tests/AeTool.Tests/ArchiPendingTests.cs), [de l’API](../backend/tests/AeTool.Tests/SourcesApiTests.cs) et [des décisions côté interface](../frontend/tests/archi-identity.test.ts). Parcours également joué dans Chromium sur une base isolée. Aucun test sur une CMDB de production.

## P1 — Parcours Hydréane à vérifier en 1920 × 1080

- [ ] Direction et chef de projet — partir d’un objectif, comparer les options et identifier la décision attendue.
- [ ] Métier — suivre une donnée du processus aux applications et retrouver son responsable.
- [ ] RSSI — partir d’un service exposé et retrouver les processus concernés et les personnes à prévenir.
- [ ] Exploitation — dupliquer un serveur dans un scénario, contrôler les applications et les ports sur les flux.
- [ ] Architecte — réconcilier le retour terrain, vérifier les écarts et retrouver l’historique.
- [ ] Architecture backend — vérifier les dépendances entre domaine, cas d’usage et adaptateurs sur ces parcours.

## P2 — Livraison

- [ ] Rejouer la suite complète, vérifier sauvegarde et restauration, documenter les limites de la version.
