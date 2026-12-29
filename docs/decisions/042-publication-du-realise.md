# 042 · Constater le réalisé et le publier dans l'existant

**État : Acceptée sur ses trois arbitrages le 29 décembre 2026, données fictives seulement.** Jalon 4d.

## Question

Le projet est terminé. Qu'est-ce qui a vraiment été fait, et que doit montrer le référentiel demain ?

## Décision

1. **Décider.** Un valideur marque un scénario proposé « Retenu » ou « Écarté ». Il donne le motif et atteste que le comité a décidé. L'administrateur a aussi ce droit. Un scénario qui part d'un autre ne se retient qu'après lui.
2. **Constater.** Pour chaque changement d'une étape retenue, le valideur répond « comme prévu », « autrement » ou « non réalisé ». Un écart demande un motif. Le plan ne change jamais, le constat est gardé à côté. Un flux jamais prévu s'ajoute avec une explication.
3. **Voir avant d'écrire.** L'aperçu liste chaque écriture, avec les valeurs avant et après. La publication refait le même calcul et refuse si quelque chose a bougé depuis.
4. **Ne pas écrire chez les autres.** Un champ ou un lien tenu par Archi, le catalogue ou une source observée devient une correction à porter chez son maître. Elle est « portée » dès que l'existant la montre. En attendant, les étapes suivantes continuent de la projeter et le lecteur voit seulement « Mise à jour attendue ». Quand rien ne dit si Archi porte un champ, la valeur s'écrit ici et reste suivie. Elle redevient « à porter » si un import la remplace.
5. **Entrer sous une identité stable.** Un objet créé garde l'identifiant du plan et entre « Validé ». Si une fiche active a le même nom et le même type, l'outil demande si c'est le même objet. Un retrait archive et ne supprime pas. Une fiche saisie ici qui porte encore un lien tenu ailleurs attend le retrait de ce lien.
6. **Une étape se publie une fois.** Les étapes précédentes d'abord, sauf si elles sont vides. Si rien n'a été réalisé, l'étape est annulée. Le reste se replanifie dans une copie, qui ne reprend que ce qui n'a pas été fait.
7. **Garder l'historique.** Chaque fiche touchée reçoit une entrée avant et après. Les motifs vont au journal du scénario, réservé aux valideurs. Une sauvegarde précède l'écriture.

## Conséquences

- Le fichier passe au schéma 17. Un ancien exécutable l'ouvre en lecture seule. Revenir à une version antérieure du code passe donc par la sauvegarde prise avant la montée.
- Un scénario déjà décidé peut venir d'un fichier. Le journal l'inscrit alors comme décision reprise, sans attestation dans l'outil.
- Un fichier de trajectoires ne peut ni déclarer une étape livrée, ni apporter un constat, ni remplacer un scénario publié.
- Le constat ne figure ni dans les vues, ni dans l'extrait hors ligne, ni dans les exports d'une vue. L'export JSON de l'administrateur et les sauvegardes le contiennent.
- Le scénario garde « Retenu » après sa dernière publication. L'état se lit sur chaque étape.
- La décision du comité et le registre des décisions (033) restent indépendants.

## Limites

- « Annuler » vise une étape ou une décision nommée. Il vaut pour la même personne, encore valideur, tant que rien n'a été écrit depuis. Ensuite, seule une restauration par l'administrateur revient en arrière, et elle efface aussi le travail fait entre-temps.
- La même personne peut rédiger, retenir et publier. L'outil le signale et l'inscrit au journal, il ne l'empêche pas.
- Une valeur écrite ici sur une fiche d'Archi est suivie pendant tous les imports de fichiers et les synchronisations CMDB. Si l'un d'eux la remplace, la correction redevient à faire, dans l'outil qui l'a remplacée. Une saisie manuelle faite après la publication met fin à ce suivi.
- La règle du maître suit le code actuel (014). La décision 017 la changera à plusieurs endroits et devra reprendre les demandes déjà enregistrées pour Archi.
- Si le remplaçant a déjà un flux du même type vers la même application sous un autre nom, la projection n'en montre qu'un et la publication garde les deux. L'aperçu les montre. Arbitrage attendu.
- Aucune donnée réelle avant l'avis du RSSI. Archi et une CMDB réelle restent à essayer (S4).

## Limites acceptées par le propriétaire

Le 29 décembre 2026, quatre points sont acceptés.

- Une copie de scénario faite par un contributeur laisse voir les lignes non réalisées, sans motif ni valeur.
- Le remplacement d'une valeur écrite ici sur une fiche d'Archi n'est pas toujours signalé. Depuis, draw.io et la CMDB sont suivis aussi. Reste la saisie manuelle, voir Limites.
- Une publication bloque les autres écritures environ 4 secondes sur un référentiel de 53 Mo.
- Une même personne peut rédiger, retenir et publier. L'outil l'inscrit au journal.

**Relectures après livraison.** L'architecte, la sécurité et l'UX ont relu le code livré le 29 décembre 2026. La décision est gardée. Leurs corrections sont intégrées.
