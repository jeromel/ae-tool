# 035 — Le référentiel comme point de départ

**Statut** — Direction produit demandée par le PO. Mise en œuvre pilote à évaluer avec les utilisateurs.

## Règle métier

Une application, un processus ou une donnée possède une identité, une fiche, des relations et une provenance. On doit pouvoir les retrouver même sans dessin associé. Une cartographie présente une sélection de ces éléments. Supprimer un dessin ne constitue pas une décision de retrait du SI.

Archi reste une source et un outil de représentation. Respecter les champs qu’il maîtrise et les règles de rapprochement à l’import. Contribuer directement sur les données locales, suivre leur validation et rendre les inconnues visibles. Pour une nouvelle restitution, préciser l’objet source, la règle de calcul, les données manquantes et l’action que le lecteur peut entreprendre. Ne jamais déduire une absence d’impact d’un schéma incomplet.

## Parcours et présentation

- Le menu principal mène aux objets, aux domaines, aux analyses et aux activités de mise à jour. Réserver les actions propres à un objet à sa fiche. Éviter les routes en double et conserver les URL existantes.
- Depuis une liste, le nom ouvre la fiche. Une action secondaire nomme sa destination. Au retour, retrouver le périmètre, la question et les filtres. Garder les paramètres utiles dans l’adresse, sans secret. La pile de navigation reste locale à la session.
- Dans un projet, garder le même ordre de navigation entre pilotage, dossier et impacts, architecture par jalon et fiche. Les phases A et E sont deux lectures du pilotage.
- Utiliser la typographie, les contrôles et les espacements communs de styles.css. Réserver les couleurs de signal aux états. À 1 920 × 1 080, faire apparaître en priorité le titre, le contexte, les chiffres et les actions. Une liste longue défile dans son cadre. Autoriser le défilement pour les détails, les écrans étroits et les grands dessins. Conserver les règles d’impression.
- N’afficher que les destinations disponibles dans le périmètre courant. Une publication statique n’offre pas toutes les recherches de l’instance active. Le serveur reste garant des droits.

## Vérification

Sur Hydréane avec les trajectoires ITSM, lancer `python3 outils/recette-navigation.py` en mode ouvert local. Contrôler aussi les pages longues, le clavier, les profils métier et les publications statiques avant livraison. Les tests de parcours n’établissent pas l’exhaustivité des données.

## Lecture guidée d’un projet

Le lecteur part de la situation vécue, identifie les acteurs, le besoin, le résultat attendu et les contraintes, puis consulte les objets à vérifier. Les liens ouvrent les fiches du référentiel. La succession des questions guide la lecture et ne crée aucune dépendance entre objets.

Le pilotage distingue une solution provisoire d’une cible à confirmer. Les dates, les contrôles et les projets à coordonner sont accessibles avant le détail des scénarios. Un livrable lié n’atteste pas qu’une vérification a été effectuée. Les termes de méthode restent dans les documents spécialisés. Voir le [parcours Hydréane](../../exemples/hydreane/README.md#démonstration-guidée-du-changement-doutil-de-support).
