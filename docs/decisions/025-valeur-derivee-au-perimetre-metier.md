# 025 — Une valeur tirée de l'infrastructure peut traverser le périmètre « métier », réduite et nommée : l'échéance de support

**État : Acceptée** (ratifiée par le PO le 03/12/2026, forme à quatre états ; proposée le 02/12/2026, EV-22 critère B6 ; complète les décisions 012 et 024).

## Contexte

- La décision 012 retire l'infrastructure au périmètre « métier » par une projection, et « une analyse vue au
  périmètre métier s'arrête où commence l'infrastructure ». La 024 retire aussi les valeurs des propriétés
  d'infrastructure posées ailleurs.
- EV-22 calcule l'échéance de support d'une application à partir des **socles** (logiciels système, couche technique)
  qui la portent. Calculée sur la projection, elle vaudrait « échéance inconnue » partout au « métier ».
- Le PO a retenu l'objectif O7 (voir les risques que porte le SI). Le responsable métier d'une application a besoin de
  savoir qu'elle tombe hors support, et quand. Il n'a pas besoin de savoir sur quel socle (Haussman, 02/12).
- C'est la **première valeur dérivée de données cachées** qui serait rendue au « métier ». Sans règle, la suivante se
  fera au cas par cas, et la projection cessera d'être la seule frontière.

## Décision

1. **Règle générale.** Une valeur calculée à partir de l'infrastructure ne traverse le périmètre « métier » que si elle
   est **nommée dans une décision**, avec son contenu exact. Toute autre valeur est calculée sur la projection.
2. **Seule valeur nommée à ce jour : l'échéance de support d'une application** (EV-22). Le « métier » en reçoit deux
   choses :
   - l'état : **hors support**, **dans 12 mois**, **plus tard** ou **échéance inconnue** (forme de Camille, 03/12) ;
   - la date de la fin de support la plus proche, **sauf quand l'état est « échéance inconnue »** : la date est alors
     vide, même si un socle est daté.

   L'état suit la règle « le pire connu gagne » :
   - une date connue, passée ou dans les 12 mois, donne l'état « hors support » ou « dans 12 mois » ;
   - sinon, s'il reste un socle sans date, ou aucun socle, l'état est « échéance inconnue » ;
   - « plus tard » veut dire que tous les socles sont datés, et loin.

   Précision du 11/12/2026 (EV-22, 0.20.0) : la date retenue est celle des socles qui portent le pire état. Pour
   « hors support », c'est la plus ancienne, qui dit depuis quand ; pour « dans 12 mois » et « plus tard », la plus
   proche. Les clés de la forme réduite sont `echeance-socles` et `echeance-socles.date`, réservées à la projection.

   « Échéance inconnue » ne dit pas s'il existe un socle, et la date vide évite d'en déduire « un socle daté et un sans
   date ». La raison (« aucun socle connu », « 1 socle sans date ») ne s'affiche qu'au périmètre « tout ».

   Le « métier » ne reçoit **jamais** :
   - le nom, la version ou l'identifiant d'un socle ;
   - le nombre de socles ;
   - le chemin (serveur, logiciel système) ;
   - la source de la date (`fin-support.source`).
2 bis. **Deuxième valeur nommée : l'accès à distance d'un point d'accès** (EV-20, A9 ; 023, point 11 ; proposé le
   03/12/2026, ratifié par le PO le 04/12/2026). Le « métier » en reçoit **un seul état** :
   - « par l'accès privé » si `acces-prive` vaut « publié » ;
   - « non accessible à distance » dans tous les autres cas, dont « à publier », « non concerné » et la valeur vide.

   Il ne reçoit **jamais** l'état « à publier », ni la solution, ni la date de vérification. Un point d'accès exposé
   sur internet ne reçoit pas cette ligne. La forme réduite est un type à un seul champ, avec le même test de structure
   que pour l'échéance.

   **Correction du 11/12/2026** (Haussman, recette d'U21 ; contrôle de fuite par Colbert). Elle modifie la ligne
   ratifiée le 04/12 : la valeur vide ne tombe plus dans « non accessible à distance ». Ce serait dire sain ce qu'on
   ignore, la même faute que l'échéance « inconnue, jamais saine ». Le « métier » reçoit donc **trois états** :
   - « par l'accès privé » si `acces-prive` vaut « publié » ;
   - « non accessible à distance » si `acces-prive` vaut « à publier » ou « non concerné » ;
   - « non renseigné » dans tous les autres cas : valeur vide, ou valeur hors de la liste.

   **Contrôle de fuite.** Le troisième état ne dit qu'une chose : personne n'a renseigné l'accès privé de ce point
   d'accès. C'est un fait sur le référentiel, pas sur l'infrastructure.
   - « À publier » reste confondu avec « non concerné ». Le « métier » ne peut toujours pas isoler un accès à publier,
     ce qui était la raison de la réduction.
   - Le point d'accès figure déjà dans la vue. Le troisième état n'apprend donc pas son existence.
   - La forme reste un type à un seul champ : le test de structure ne change pas, seule la liste des valeurs change.

   Les tests suivent :
   - un point « à publier » donne « non accessible à distance », jamais « non renseigné » ;
   - un point vide donne « non renseigné » ;
   - au Portefeuille, I3 compte ces points dans sa barre grise, et la liste ouverte compte le même nombre ;
   - la fouille ne refuse pas l'export à cause du mot « non renseigné ».
3. **Calcul.**
   - Un service du cœur calcule l'échéance **sur le référentiel complet**, puis la réduit à cette forme **avant** de la
     joindre à la lecture « métier ».
   - La réduction est un type à part (date et état), qui n'a pas de champ pour le reste. C'est la forme qui empêche la
     fuite, pas la discipline de chaque route.
   - Au périmètre « tout », la même route rend la forme complète, chemin compris (B1).
4. **Les lectures transverses restent fermées** au « métier », comme pour EV-20 : la liste de **tous** les socles hors
   support, l'import des cycles de vie, l'impact depuis un socle. Le « métier » voit l'échéance **de ses applications**,
   application par application, sur la fiche, dans le portefeuille et dans la liste par échéance limitée aux
   applications.

## Conséquences

- Tests de fuite, dans la suite de ceux de la 012 et de la 024 :
  - au « métier », la date et l'état de l'application témoin sont présents ;
  - au « métier », un état « échéance inconnue » a une date vide, même avec un socle daté « plus tard » ;
  - aucun nom, aucune version ni aucun identifiant de socle n'apparaît dans aucune réponse ;
  - le test est rouge si l'on rend la forme complète.
- Un test de structure vérifie que la forme réduite n'a que deux champs. Ajouter un champ fait échouer le test et
  renvoie à une décision.
- Une nouvelle valeur dérivée (par exemple « exposée sur internet », EV-20, si le PO la voulait au « métier ») demande
  sa propre ligne dans une décision. Elle ne s'ajoute pas en silence.
- Coût : compris dans EV-22 (« exception métier », 8 à 12 k).

## Écarté

- **Calculer sur la projection** : « échéance inconnue » partout au « métier ». C'est sans fuite, mais inutile pour O7.
- **Rendre la forme complète au « métier »** : c'est la liste des logiciels et de leurs versions, application par
  application, le premier matériau d'un attaquant.
- **Une marque « dérivée autorisée » dans le métamodèle**, sur le modèle de la 024 : une valeur dérivée est du code, pas
  une donnée. La laisser ouvrir par réglage, ce serait laisser ouvrir une fuite sans revue.
