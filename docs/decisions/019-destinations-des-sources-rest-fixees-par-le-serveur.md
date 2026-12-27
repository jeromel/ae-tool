# 019 — Sources REST : destinations fixées par le serveur, secret lié à sa destination, réponses bornées

**État : Acceptée** (ratifiée par le PO le 02/12/2026 ; proposée le 02/12/2026, chantier SEC-01, points 1, 2 et 3 de la demande du PO). Complète la
[005](005-sources-externes.md), qui reste valable.

## Contexte

Le client REST (`Connectors/RestSourceClient.cs`) est réservé aux administrateurs, en lecture seule, sans redirection
(`AllowAutoRedirect = false`) et sans suivre un lien de page suivante. Trois failles restent :

- **Toute destination est permise** dès qu'elle est en HTTPS. Une adresse réglée dans l'outil peut viser le serveur
  lui-même, un service interne sans authentification, ou l'adresse de métadonnées d'un hébergeur (`169.254.169.254`) :
  le serveur de l'outil sert alors de relais vers ce qu'il est seul à joindre (SSRF). Un nom d'hôte permis aujourd'hui
  peut aussi se résoudre demain vers une adresse interne (rebinding DNS) : un contrôle du nom seul ne suffit pas.
- **Le secret reste attaché au profil, pas à la destination** (`SourceStore.Put` : un secret `null` veut dire
  « inchangé »). Changer l'adresse d'une source sans ressaisir le secret envoie le compte de la CMDB, saisi par un
  autre, au nouvel hôte : il suffit d'une session administrateur volée ou d'une erreur de frappe.
- **La réponse est lue entière en mémoire** (`SendAsync` sans option, puis `ReadAsStringAsync`), sans plafond, qu'il y
  ait ou non un `Content-Length`. Une source défaillante ou hostile peut saturer la mémoire du serveur.

## Décision

1. **Liste blanche dans la configuration du serveur seulement** : `Sources:Destinations`, liste d'hôtes (`hote` ou
   `hote:port`), comparés après normalisation (casse, IDN, port par défaut). Ni l'API ni l'interface ne la modifient.
   Liste vide = aucune source REST utilisable : on part fermé. Contrôlée à l'enregistrement d'un profil **et** à chaque
   appel (la configuration peut avoir rétréci).
2. **Contrôle de l'adresse réellement jointe**, au moment de la connexion (`SocketsHttpHandler.ConnectCallback`) : le
   nom est résolu, et la connexion se fait vers l'adresse contrôlée, pas vers une seconde résolution. Toujours refusées :
   boucle locale, lien local (`169.254.0.0/16`, `fe80::/10`), adresses non spécifiées et de diffusion. Les réseaux
   privés (`10/8`, `172.16/12`, `192.168/16`, `fc00::/7`) sont permis, puisque la CMDB est interne : c'est la liste
   blanche qui les autorise, hôte par hôte. Seule exception : `localhost` listé explicitement, pour les essais
   (HTTP n'est alors accepté que vers lui, comme aujourd'hui).
   **Précision du 27/12/2026 (accord du PO)** : la connexion est directe, le proxy sortant du serveur est ignoré. À
   travers un proxy, le contrôle ne verrait que l'adresse du proxy. Une source joignable seulement par un proxy n'est
   donc pas prise en charge ; en ouvrir une demanderait une décision séparée.
3. **Le secret est lié à l'origine** (schéma, hôte, port). Si l'origine d'une source change, le secret enregistré est
   effacé à l'enregistrement, sauf s'il est ressaisi dans la même demande. La réponse le dit (contrôle d'usage S4).
   Un changement de chemin sur la même origine garde le secret.
4. **Réponse bornée** : lecture en flux (`ResponseHeadersRead`), 20 Mo au plus par page, compté sur les octets lus,
   `Content-Length` absent ou mensonger compris ; au-delà, la lecture s'arrête et la source est refusée avec un message
   (S5). `MaxResponseContentBufferSize` à la même valeur en second rempart.
5. Messages présentables (S4, S5) : libellés à arrêter avec Camille ; aucun détail technique, jamais l'adresse IP résolue.

## Conséquences

- **Une installation qui a déjà une source REST doit déclarer son hôte** dans `Sources:Destinations` avant la mise à
  jour, sinon la source est refusée avec un message qui le dit. À écrire dans la note de version et dans
  `docs/installation.md`.
- Code : `RestSourceClient` (liste, lecture bornée), `SourceService` (fabrique du client, `ConnectCallback`),
  `SourceStore.Put` (origine), `SourceDto` (message). Aucune dépendance.
- Tests : hôte hors liste refusé à l'enregistrement et à l'appel ; nom permis résolu vers `127.0.0.1`, `169.254.169.254`
  et `::1` refusé (résolveur injecté) ; privé permis s'il est listé ; origine changée efface le secret, chemin changé le
  garde, ressaisie le garde ; réponse de 25 Mo avec et sans `Content-Length` refusée, de 1 Mo acceptée.

## Écarté

- **Liste blanche réglable dans l'interface** : un administrateur de l'outil n'est pas l'exploitant du serveur ; c'est la
  personne dont on veut limiter le pouvoir.
- **Refuser tous les réseaux privés** : rendrait la CMDB interne injoignable, qui est le cas d'usage.
- **Plages d'adresses (CIDR) dans la liste** : plus de code et de tests pour un besoin non exprimé ; des hôtes nommés
  suffisent.
- **Mandataire sortant dédié** : un composant de plus à exploiter, pour une seule source aujourd'hui.
