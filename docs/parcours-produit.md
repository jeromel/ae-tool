# À quoi sert AE-Tool ?

[Suivi de la recette produit](recette-produit.md)

**Permettre à chaque équipe de comprendre ce qui dépend du SI, de mesurer les conséquences possibles d’un changement et de savoir avec qui décider.**

Une personne doit pouvoir partir d’une question formulée dans ses mots. Le référentiel apporte les faits visibles, la provenance et les inconnues. L’équipe garde la décision. Les parcours restent utilisables avec des données partielles et sans connaissance de TOGAF ou d’ArchiMate.

## Une question, plusieurs lectures du même référentiel

| Point de départ | Ce que l’écran doit rendre visible | Prochaine action |
|---|---|---|
| Direction numérique | Activités soutenues, solutions en concurrence, échéances et dépendances | Ouvrir les projets à coordonner et préparer un arbitrage |
| Responsable métier | Applications qui soutiennent une activité et couverture connue | Ouvrir une application ou signaler un lien manquant |
| Responsable de données | Applications sources, destinataires, fréquences et responsables connus | Suivre un flux et retrouver la fiche de la donnée |
| RSSI | Exposition, données sensibles, informations manquantes | Examiner les actifs concernés et les contrôles à documenter |
| Exploitation et équipes applicatives | Échanges et dépendances possibles d’un service | Vérifier les conséquences d’une indisponibilité avec les équipes |
| Chef de projet | Besoin, résultat attendu, applications touchées, choix et calendrier | Examiner une exigence et revenir au projet |
| Architecte | Relations déduites, incohérences, périmètres incomplets | Vérifier la source et faire qualifier le lien |

## Règles d’écran

- Montrer le périmètre et une réponse courte en premier. Permettre d’ouvrir les objets qui expliquent chaque nombre et de retrouver la sélection au retour.
- Décrire les relations avec des verbes précis. Une application liée à une donnée n’est pas nécessairement émettrice d’un flux. Une dépendance possible ne prouve pas une panne.
- En vue domaines, la couverture désigne la part des sous-capacités directes soutenues par au moins une application dans leur branche. Une même application ne compte qu’une fois par domaine. Les rattachements déduits d’une carte restent à confirmer.
- Le profil d’accueil choisit des questions. Les droits déterminent les données accessibles. La vue ne doit jamais étendre ces droits.
- Pour toute nouvelle vue, prévoir les cas vide, incomplet et restreint, le clavier et une vérification en 1 920 × 1 080. Le jeu de démonstration est interchangeable.

## Pistes à valider avant réalisation

**Sécurité DICP.** Distinguer disponibilité, intégrité, confidentialité et preuve. Définir avec le RSSI l’échelle de chaque critère, la source, le responsable et la date d’évaluation. Afficher la part non évaluée et ouvrir la liste derrière chaque niveau. Une donnée personnelle n’indique pas à elle seule un niveau de confidentialité.

**Tableaux de bord composables.** Commencer par permettre de choisir les indicateurs existants par rôle. Chaque indicateur doit conserver sa définition, son périmètre, sa date et un accès aux objets comptés. Vérifier les droits à chaque lecture.

**Analyse de panne.** Distinguer les dépendances identifiées des interruptions confirmées. La redondance, les moyens de repli et les délais de reprise doivent être documentés avant de promettre une simulation de disponibilité.

## Documenter les ports d’écoute

Dans **Métamodèle → Réglages**, choisir la propriété texte marquée infrastructure qui décrit les écoutes. Le métamodèle livré propose « Ports d’écoute » pour les types de rôle application. Un administrateur peut choisir une autre propriété et régler ses types dans le métamodèle. La valeur se saisit sur la fiche du récepteur ou provient d’un import. Modifier la clé de lecture ne déplace pas les valeurs existantes.

L’espace **Flux** reprend les écoutes déclarées du récepteur. Ce champ texte peut contenir plusieurs écoutes. Il ne qualifie pas le port utilisé par une communication particulière. Le protocole est lu sur la relation. Les deux filtres utilisent le rôle de flux et les types du métamodèle. La vue entre serveurs exige deux extrémités correspondant au concept Node, hors partages de fichiers. Aucun flux réseau n’est créé à partir d’une simple relation d’hébergement.

### Identifier le port sur une flèche

Dans **Métamodèle → Réglages**, la propriété du port de destination désigne un champ texte technique de la relation. Sur la fiche de l’émetteur ou du récepteur, créer ou modifier une relation de rôle flux. Saisir le numéro de destination (1 à 65535) avec éventuellement TCP ou UDP devant. Pour une relation gérée par Archi, renseigner la propriété dans la source et réimporter.

Le port figure sur la pastille du flux en cartographie lisible et dans le parcours, ainsi que dans la liste des flux. Si le port manque, aucune valeur n’est déduite des écoutes du récepteur ou du protocole. Les accès métier ne reçoivent pas cette propriété technique.

### Reconnaître les objets dans un parcours

Dans **Administration → Métamodèle → Types d’objets**, ouvrir **Détail** puis choisir un pictogramme dans **Rendu dans les vues**. La fiche d’un objet permet aussi de définir une exception dans **Visuel de cet élément**. Le parcours reprend le pictogramme effectif. La liste dépliable donne accès aux échanges sous forme de texte. Le port de destination reste sur la flèche.

Le modèle initial distingue l’objet métier (fiche à bandeau), la donnée (document), l’application (composant), la base (cylindre) et le serveur (baie). Pour reprendre la distinction des bases dans un modèle existant, créer un type « Base de données » de couche applicative, lui donner le rôle Application et le cylindre. Pour les imports ArchiMate, ajouter une règle conditionnelle sur ApplicationComponent avec la propriété asset.subtype égale à « Base de données ». Le nom seul ne détermine jamais le type.

### Reprendre la qualification Archi et intégrer quelques fiches

Dans **Administration → Imports → Préqualifier un modèle Archi**, charger un XML Open Exchange 3 (10 Mo maximum pour la sauvegarde et l’intégration). Retenir les types proposés ou les corriger manuellement. Cocher les fiches du lot et nommer la session. **Enregistrer la session** transmet au serveur le XML complet, les règles ajoutées, la propriété, les choix et les exclusions du lot. Les conditions encore en cours de saisie restent locales. Pour reprendre le travail, utiliser **Sessions enregistrées**.

Le lot accepte entre 1 et 1 000 éléments, objets, relations et vues confondus. Rechercher une relation par nom, extrémité ou identifiant et une vue par nom ou identifiant. Les sélections persistent avec la session. Un lot peut contenir uniquement des relations ou des vues. Utiliser le marqueur de type configuré et la clé exacte d’un type actif. Enregistrer toute modification, puis **Simuler le lot**. Les homonymes et les contenus divergents sont signalés. **Intégrer le lot validé** ajoute les fiches admissibles sans remplacer les fiches déjà présentes. Relancer la simulation pour connaître leur état actuel. Les relations dont une extrémité manque et les vues incomplètes restent en attente. Ajouter les dépendances nécessaires au lot ou les intégrer séparément, puis relancer la simulation. Les dossiers du modèle ne sont pas importés par ce parcours. La copie XML enrichie conserve le modèle entier, y compris les éléments hors lot. L’import complet du modèle reste une opération distincte avec ses propres règles de mise à jour et de retrait.

Les sessions sont réservées au compte administrateur qui les enregistre. En mode ouvert, tous les utilisateurs partagent l’identité anonyme. Protéger le dossier de données et inclure son sous-dossier `qualifications` dans les sauvegardes du serveur. Les sauvegardes intégrées du référentiel ne contiennent pas les sessions. Restaurer un référentiel ne restaure donc pas les choix de qualification.

### Reprendre un dessin draw.io ou BPMN

Dans **Importer un dessin**, charger le dessin puis enregistrer explicitement la session. Le serveur conserve le dessin complet (10 Mo maximum), ses règles ajoutées, les décisions par forme et par lien ainsi que les réponses sur les versions de pages. La saisie d’une condition non ajoutée et les filtres d’affichage restent locaux. Enregistrer ne crée aucune fiche.

Utiliser **Mes sessions de dessin** pour reprendre un travail. La réanalyse tient compte du référentiel actuel. Si une création correspond désormais à une fiche, si une cible a disparu ou si un type est indisponible, examiner les décisions signalées et les liens concernés avant de poursuivre. Une version périmée ne peut pas écraser une sauvegarde plus récente. Le bouton **Importer** reste une opération distincte.

L’accès est réservé au compte qui a enregistré la session, à partir du rôle contributeur. Les sessions Archi restent séparées et réservées aux administrateurs. En mode ouvert, tous les utilisateurs partagent l’identité anonyme. Inclure le dossier de données `qualifications/drawio` dans la sauvegarde du serveur et le protéger comme les dessins sources.
