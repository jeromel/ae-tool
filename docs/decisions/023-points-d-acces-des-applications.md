# 023 — Points d'accès des applications : interfaces applicatives pour les adresses, interfaces techniques pour les IP publiques

**État : Acceptée** (ratifiée par le PO le 02/12/2026 ; proposée le même jour, EV-20).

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
5. **Pas de vérification par le réseau.** L'outil n'appelle ni le DNS ni les adresses pour savoir si elles répondent :
   ce serait un appel sortant (souveraineté, 019), et sonder ses propres IP publiques depuis un poste peut déclencher la
   détection d'intrusion. La fraîcheur vient de l'import (export DNS, pare-feu, CMDB) et de `verifie-le`. Une adresse
   non vérifiée depuis plus d'un an est un signal.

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
