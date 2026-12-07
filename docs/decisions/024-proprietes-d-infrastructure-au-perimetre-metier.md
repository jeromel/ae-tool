# 024 — Propriétés d'infrastructure : une marque dans le métamodèle, retirées au périmètre « métier »

**État : Acceptée** (ratifiée par le PO le 03/12/2026 ; proposée le 02/12/2026, suite de la décision 012 et d'ED-07, demandée par Haussman ; elle pèse sur EV-20 et sur
le futur serveur MCP).

## Contexte

- La décision 012 retire au périmètre « métier » les **objets** d'infrastructure : couche technique et rôle
  `infrastructure`. La projection (`ReadScope.Project`) garde les autres objets **tels quels** : ils sont partagés avec la
  source, avec toutes leurs propriétés.
- Une propriété qui décrit l'infrastructure, mais qui est posée sur une application, un processus ou un flux, reste donc
  lisible par un lecteur « métier ». C'est le cas de « serveur », « adresse IP », « VLAN », « hébergé sur » ou « version
  de l'OS ». C'est une fuite par la porte de côté.
- Mesure sur Hydréane (02/12/2026) :
  - `vlan.id`, `asset.code`, `asset.subtype`, `product.version` et `run.perimeter` ne sont portées que par des objets
    d'infrastructure, déjà retirés ;
  - les objets non techniques portent `asset.origin` (39 applications), `org.support` (39), `lifecycle.state` (52),
    ainsi que `connect.protocol` (66 flux) et `security.encryption` (46 flux) ;
  - aucune de ces propriétés n'est de l'infrastructure au sens de la 012. Le défaut tient sur Hydréane, **pas sur un
    modèle client** : un export Archi réel porte souvent l'IP ou le serveur directement sur l'application.
- Le métamodèle est une donnée, propre à chaque client (EV-12). Une liste de propriétés écrite en dur dans le code serait
  fausse chez le premier client.

## Décision

1. **Une marque dans le métamodèle** : `PropertyDefinition.Infrastructure` (oui ou non). Elle se coche dans l'espace
   Métamodèle, comme « obligatoire » ou « calque », elle s'exporte dans `metamodele.json`, et seul l'administrateur la
   change.
2. **La projection « métier » retire les valeurs marquées**, sur les objets et sur les relations qu'elle garde.
   - Un objet ou une relation qui porte au moins une propriété marquée est **copié** sans elle. Les autres restent
     partagés, comme aujourd'hui. La copie ne coûte que pour ce qui fuirait.
   - La fiche, la recherche, les vues (pastilles et calques), l'impact, les exports ouverts au « métier » et un futur
     serveur MCP reçoivent la projection. Ils sont donc couverts sans code propre, comme pour la 012.
   - La définition de la propriété reste lisible (son nom), mais aucune valeur ne l'est. Une propriété marquée n'est
     pas proposée comme calque au « métier ».
3. **Marquées par défaut** dans le métamodèle livré : `vlan.id`, `asset.code`, `asset.subtype`, `product.version`,
   `run.perimeter`, ainsi que `adresse-ip` (023). Une mise à niveau pose la marque sur un référentiel existant, sans
   toucher une marque déjà posée à la main.
   - **Correction du 07/12/2026** (refonte, lot 1) : `asset.code` sort des défauts. C'est aussi le code du catalogue,
     porté par les applications et les données. Marqué, il vidait les contrôles du catalogue au « métier ». Le code
     d'un serveur ne fuit pas pour autant, puisque l'objet d'infrastructure est retiré en entier. Si un modèle client
     porte un code technique sur une application, l'administrateur pose la marque à la main.
4. **Les propriétés importées ne sont pas marquées d'office** : on ne devine pas, sur son nom, qu'une propriété est de
   l'infrastructure. En revanche :
   - l'espace Métamodèle signale « N propriétés importées jamais classées » ;
   - `securite.md` ajoute à la liste de contrôle : « classer les propriétés importées avant d'ouvrir le périmètre
     métier » ;
   - le prompt d'intégration Archi (étape 1) lit la marque dans `metamodele.json` : une propriété marquée n'est posée que
     sur un objet d'infrastructure.
5. `connect.protocol` et `security.encryption` sur un flux ne sont **pas** marquées par défaut. Elles disent comment
   deux applications échangent (fichier, https, sftp), ce que le métier connaît et dont il a besoin pour une analyse de
   flux. L'administrateur peut les marquer.

## Conséquences

- Tests de fuite, dans la suite de ceux de la 012 :
  - une valeur témoin posée sur une application, par une propriété marquée, n'apparaît dans **aucune** réponse d'une
    route ouverte au périmètre « métier » (fiche, recherche, vues, impact, exports) ;
  - la même valeur, non marquée, apparaît ;
  - le test est rouge si la projection rend l'objet sans le copier.
- La projection n'écrit jamais sur l'objet source : la copie est faite avant de retirer quoi que ce soit. Un test
  vérifie que le référentiel source garde la valeur.
- EV-20 n'en dépend pas pour l'IP, qui est un objet d'infrastructure (023). Elle en dépend si un client pose l'IP en
  propriété d'une application.
- Coût : marque et case à cocher (5 à 8 k), projection avec copie (5 à 8 k), défauts et mise à niveau (3 à 5 k), tests
  de fuite (8 à 12 k), `securite.md`, revue et note (5 à 8 k). **Total : 26 à 41 k, soit 5 à 8 points.**

## Écarté

- **Une liste de propriétés écrite en dur dans le code** : fausse pour tout métamodèle client (EV-12).
- **Deviner d'après le nom** (« ip », « serveur », « vlan ») : faux positifs et faux négatifs silencieux. Une règle
  de sécurité ne repose pas sur une devinette. Le signal « jamais classées » met l'administrateur devant le choix.
- **Masquer tout ce qui n'est pas marqué « métier »** (défaut fermé) : le propriétaire, le cycle de vie ou l'origine SaaS
  disparaîtraient pour le métier, qui en a besoin. Le signal et la liste de contrôle couvrent le risque d'un import non
  classé.
- **Filtrer à l'écran** : ce n'est pas une protection (012), le serveur doit filtrer.
