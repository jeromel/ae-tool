# 023 — Points d'accès des applications : interfaces applicatives pour les adresses, interfaces techniques pour les IP publiques

**État : Acceptée** (ratifiée par le PO le 02/12/2026 ; proposée le même jour, EV-20).

**Réalisation en deux temps (plan de lots du PO, 10/12/2026).** Le chemin « juste » est fait d'abord, après le lot 3 de
la 029. Il comprend les points d'accès (point 1, forme normale de l'hôte du point 3), A8 à A11 et l'import de
l'inventaire du PO : un classeur avec l'adresse, l'application, interne ou internet, et l'accès privé. L'application
y est trouvée par son nom ou un autre nom ; un nom inconnu ou ambigu va dans « à décider ». Les IP publiques (point 2),
la liste de toutes les adresses (A2), la recherche par adresse (A4, point 6) et les signaux (A5) attendent une
demande. Les fermetures « métier » des points 4 et 11 s'appliquent par les points de vue de la 029 : une liste
transverse est fermée dans toute vue qui exclut l'infrastructure. Chiffrage : `shared/notes/note-ev20-et-annuaire-colbert.md`.

## Contexte

- Le PO veut savoir par où l'on atteint chaque application : l'adresse (URL ou nom), le protocole, l'exposition
  (internet, intranet, partenaires) et les IP publiques. Il veut aussi lister toutes les adresses, et partir d'une
  adresse pour retrouver l'application, puis son impact (fiche EV-20, critères A1 à A7).
- Une application a **plusieurs** points d'accès (usagers, agents, administration, API). Une IP publique est
  **partagée** par plusieurs applications, derrière un mandataire ou un pare-feu de bordure.
- Le métamodèle porte déjà les deux notions ArchiMate voisines :
  - `interface-applicative` (ApplicationInterface), couche applicative : c'est le point d'accès par lequel une
    application est offerte à ses utilisateurs ;
  - `interface-technique` (TechnologyInterface), couche technique, rôle `infrastructure` : c'est le point d'accès d'un
    nœud.
- Décision 012 : le périmètre « métier » retire la couche technique et le rôle `infrastructure`, par une projection dans
  `Workspace.Read`. Les lectures transverses sensibles (journal, exports complets) sont fermées à ce périmètre.
- La liste complète des IP publiques, croisée avec la criticité et les signaux (« HTTP seul »), est une **carte de la
  surface d'attaque**.

## Décision

1. **Un point d'accès est un objet `interface-applicative`**, relié à son application par une composition.
   - Propriétés : `adresse` (URL ou nom d'hôte), `protocole` (liste : HTTPS, HTTP, autre), `exposition` (liste :
     internet, intranet, partenaires) et `verifie-le` (date de la dernière vérification par une personne ou un import).
   - Plusieurs points d'accès par application, sans limite.
   - Ce n'est pas une propriété de l'application : une propriété ne porte qu'une valeur, et elle ne se relie à rien.
2. **Une IP publique est un objet `interface-technique`**, une seule fois par adresse, avec une propriété `adresse-ip`.
   - Elle **sert** chacun des points d'accès qu'elle porte : c'est ce qui la partage entre applications.
   - Elle peut être rattachée au nœud qui la porte, le mandataire ou le pare-feu de bordure déjà présents (DMZ).
   - ~ `[contestable]` La validité ArchiMate du couple « interface technique sert interface applicative » est à vérifier
     par un export vers Archi. À défaut, l'IP sert l'application, et le lien à l'adresse précise se perd.
3. **Formes normales**, pour qu'un import ne crée pas de doublon (A6) :
   - l'IP est lue et réécrite par le cadre (`IPAddress`), IPv6 compris ;
   - l'hôte est mis en minuscules et en forme ASCII (`Uri.IdnHost`) ;
   - une IP privée déclarée « publique » est refusée à la saisie et signalée à l'import.
4. **Périmètre de lecture.**
   - **L'IP publique est de l'infrastructure** : couche technique, rôle `infrastructure`. La projection de la 012 la
     retire au périmètre « métier » sans code nouveau, dans la fiche, la recherche, les vues et l'impact.
   - **L'adresse, le protocole et l'exposition d'une application restent lisibles au périmètre « métier »**, sur la
     fiche de l'application : c'est ainsi que ses utilisateurs l'atteignent.
   - **Les vues transverses sont fermées au périmètre « métier »** (403 au serveur, comme le journal) : la liste des
     adresses (A2), la liste des IP (A3), les signaux (A5), la recherche à partir d'une adresse (A4) et leur export.
     L'assemblage fait la carte, pas une adresse isolée.
   - **Précision du 11/12/2026, export d'une vue (029, sortie B)** : un dossier zippé réunit toutes les fiches de la
     vue, c'est-à-dire l'assemblage. Sans l'infrastructure, une adresse exposée sur internet sort donc dans l'export,
     mais une adresse interne n'en sort pas, et la fouille la cherche. Elle reste lisible dans l'application et dans
     l'aperçu. Réalisation au lot A. L'autre option, marquer l'export « diffusion restreinte », est soumise au PO.
5. **Pas de vérification par le réseau.** L'outil n'appelle ni le DNS ni les adresses pour savoir si elles répondent :
   ce serait un appel sortant (souveraineté, 019), et sonder ses propres IP publiques depuis un poste peut déclencher la
   détection d'intrusion. La fraîcheur vient de l'import (export DNS, pare-feu, CMDB) et de `verifie-le`. Une adresse
   non vérifiée depuis plus d'un an est un signal.

## Complément du 03/12/2026 (EV-20, forme de Camille, P1 et P2) : accepté (ratifié par le PO le 03/12/2026)

6. **Recherche par adresse exacte au périmètre « métier »** : un écart au point 4, admis parce qu'il ne rend rien que
   la fiche ne montre déjà.
   - **Correspondance exacte seulement**, sur la forme normale de l'hôte (point 3). Une application au plus par
     recherche. Aucune recherche partielle, ni par préfixe, ni par suffixe : « *.hydreane.com » ne s'énumère pas.
   - **Le résultat ne donne que l'application** (nom, lien vers la fiche et vers l'impact). Il ne donne ni
     l'exposition, ni le protocole, ni les autres adresses, ni l'IP.
   - **La recherche se fait sur la projection « métier »** (012, 024). Une adresse portée par un objet retiré au
     « métier » n'est pas trouvée, et la réponse est la même que pour une adresse inconnue. Une IP n'est jamais
     trouvée, puisqu'elle est de l'infrastructure.
   - **Pourquoi cela ne rouvre pas la carte** : le lecteur « métier » lit déjà l'adresse de chaque application sur sa
     fiche (point 4). Une correspondance exacte ne lui apprend que ce qu'il sait déjà, puisqu'il a collé l'adresse.
     L'assemblage, la liste et le filtre par exposition restent fermés.
   - Tests : au « métier », une URL exacte donne l'application ; un préfixe ou un suffixe ne donne rien ; une IP ne
     donne rien ; une adresse d'un objet retiré donne la même réponse qu'une adresse inconnue ; le résultat ne contient
     ni l'exposition ni l'IP.
7. **« Pour » est une propriété** `pour` de l'interface applicative : une liste (usagers, agents, administration, API),
   facultative, non marquée infrastructure (024).
   - **Le nom est proposé à la création**, à partir de la propriété (« DICT · usagers »). Il reste ensuite un nom libre.
   - **On ne range pas une valeur dans le nom** : un nom ne se filtre pas, il change quand l'application est renommée,
     et un import ne le relit pas de façon sûre. La propriété se filtre (A2), s'exporte, et survit aux renommages.
   - Coût : une définition de propriété dans le métamodèle (des données, pas du code), plus le nom proposé, ≈ 1 à 2 k.

## Complément du 03/12/2026 (EV-20, A8 à A11 : internet ou sur site, accès privé) : accepté (ratifié par le PO le 04/12/2026)

8. **Internet ou sur site (A8)** : c'est la propriété `exposition` du point 1, sans propriété nouvelle. Ses valeurs
   deviennent **internet**, **réseau interne (sur site)** (l'ancien « intranet », repris tel quel) et **réseau partenaire**. L'exposition dit
   d'où l'adresse est joignable, « Pour » (point 7) dit qui l'utilise : « partenaires » y reste une valeur distincte.
9. **Accès privé (A9)** : deux propriétés du point d'accès, des données du métamodèle (pas de code).
   - `acces-prive` : une liste, **publié**, **à publier** ou **non concerné**. Elle n'a de sens que si l'exposition
     n'est pas « internet ».
   - `acces-prive.solution` : la solution d'accès privé, une liste **ouverte**, tenue dans le métamodèle par
     l'administrateur. Elle est vide par défaut, et Hydréane y met sa propre solution. Aucun produit n'est écrit dans
     le code : c'est une valeur parmi d'autres. Si la liste n'a qu'une valeur, elle est posée d'office et le champ ne
     s'affiche pas (forme de Camille, Q7). Plusieurs solutions restent possibles, par exemple un VPN et un service
     d'accès privé.
   - **Pas de date nouvelle** : `verifie-le` (point 1) date la dernière vérification, publication comprise.
   - **Pas de champ « port »** (Q6) : le port fait partie de l'adresse (`https://hote:8443/`), lue en forme normale. Un
     champ à part ferait deux vérités. Sans port écrit, c'est celui du protocole.
   - **Signaux** (A5) : une valeur d'accès privé posée sur un point « internet » ; un point interne « publié » sans
     solution.
10. **La liste de travail (A10)** est une vue transverse des points d'accès internes, en trois groupes : **à
    publier**, **non renseigné** (le vrai travail dans un SI réel), puis **publiés**. Chaque ligne donne
    l'application, l'adresse et la solution. La liste est exportable (EV-21).
    - « Utilisée à distance par des agents » ne se calcule pas : c'est le verdict « à publier » qui le dit, posé par
      une personne. « Non concerné » couvre ce qui ne sert pas à distance.
11. **Périmètre « métier ».**
    - La liste A10 est **fermée** (403), comme toutes les vues transverses du point 4.
    - `acces-prive` et `acces-prive.solution` sont **marquées infrastructure** (024) : leurs valeurs ne passent pas
      au « métier ». Nommer la solution d'accès privé et ce qu'elle publie, c'est décrire le périmètre de sécurité.
    - Le « métier » reçoit à la place une **valeur réduite**, nommée dans la décision 025 (point 2 bis) : « depuis
      l'extérieur : par l'accès privé » ou « non accessible à distance ». Il ne reçoit ni « à publier » ni la solution.
    - Tests de fuite : au « métier », aucune des deux valeurs n'apparaît, et A10 répond 403.
12. **Coût** : 18 à 26 k, soit 3 à 5 points.
    - Propriétés et valeurs : 1 à 2 k.
    - Formulaire conditionnel : 2 à 3 k.
    - Liste A10 et export : 5 à 8 k.
    - Signaux : 2 k.
    - Hydréane A11 : 2 à 3 k.
    - Tests de fuite : 2 k.
    - Forme, revue et recette : 4 à 6 k.

## Conséquences

- Pas de type nouveau, pas de changement de la 012 : deux types existants, des propriétés et une relation existante.
- La recherche par adresse est une lecture nouvelle des propriétés, passée par `Workspace.Read`. Le test de la 012, qui
  vérifie que les routes passent par `Workspace.Read` ou sont fermées, la couvre.
- Tests de fuite au périmètre « métier », pour A7 :
  - ni IP, ni identifiant ou nom d'un objet IP, ni dans la fiche, ni dans l'impact, ni dans la recherche, ni dans les
    vues ;
  - 403 sur les listes, les signaux, la recherche par adresse et leur export.
- **Le référentiel devient plus sensible.** Il contient désormais la carte d'exposition. `securite.md` le classe en
  diffusion restreinte. Les sauvegardes, les exports complets et le dossier `donnees\` de l'exécutable portable (022)
  la portent : DPAPI ne chiffre que les clés, pas le référentiel. Sur une clé USB, il faut un chiffrement du support
  (BitLocker To Go) : conseillé dans la documentation, pas imposé par l'outil.
- Une IP publique supprimée de l'infrastructure, mais encore citée ailleurs, se voit par le signal « adresse rattachée à
  aucune application » (A5).

## Écarté

- **Propriétés `url` et `ip` sur l'application** : une seule valeur, pas de partage d'IP, pas de lecture inverse
  propre, et l'IP ne serait plus filtrable par la projection de la 012 sans filtrer des propriétés une à une.
- **Un type nouveau « point d'accès »** : ArchiMate en a déjà un, et la transposition vers Archi (017) le connaît.
- **L'IP en propriété du nœud** (mandataire) : un nœud porte plusieurs IP, et la lecture inverse de l'IP vers
  l'application passerait par le nœud, puis par toutes ses applications, sans précision.
- **Un filtre par propriété dans la projection de la 012**, pour cacher l'exposition au périmètre « métier » : il
  complique un filtre qui tient aujourd'hui en une règle de types. La fermeture des vues transverses suffit.
- **Sonder les adresses** : voir le point 5.
