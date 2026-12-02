# 021 — La publication se fait sur des outils figés et s'arrête sur une faille élevée

**État : Acceptée** (ratifiée par le PO le 02/12/2026 ; proposée le 02/12/2026, chantier SEC-01, point 8 de la demande du PO). **Remplace, pour la publication
seulement, la phrase de la [008](008-cadre-dotnet-suit-le-sdk.md) « `global.json` laisse choisir le SDK le plus
récent installé ».** Pour construire et essayer sur un poste, la 008 reste valable.

## Contexte

- `publier.sh` et `publier.ps1` lancent `npm audit --omit=dev --audit-level=critical` : une faille **élevée** passe, et
  les paquets de construction (Angular CLI, esbuild, TypeScript), qui s'exécutent sur le poste de construction et
  produisent le code livré, ne sont pas examinés.
- `global.json` : `rollForward = latestMajor`. Le SDK qui publie est celui que le poste a de plus récent : la même
  version de l'outil peut sortir de deux SDK différents, dont un non validé (SDK 11, 008).
- Node n'est contrôlé nulle part ; les paquets npm sont figés par `package-lock.json` et `npm ci` (déjà en place).
- Côté serveur, aucun paquet NuGet (décision 006) : le cadre est fourni par le SDK, ses failles se corrigent par la
  version du SDK et du runtime.
- Mesure du 02/12/2026 (poste de l'équipe, `frontend/`) : `npm audit` sur tous les paquets, construction comprise :
  0 faille, quel que soit le niveau. Node 24.22.3, SDK 10.0.404.

## Décision

1. Publication : `npm audit --audit-level=high` **sur tous les paquets**, construction comprise. Une faille élevée ou
   critique, ou un registre injoignable, arrête la publication.
2. **Versions figées dans un seul fichier**, `outils/versions-publication` : bande du SDK (`10.0.4xx`) et version
   majeure de Node (`24`). La publication vérifie les deux avant toute chose et s'arrête sinon, avec le message qui dit
   quoi installer. La bande, pas le correctif exact : les correctifs de sécurité du SDK doivent passer sans changer le
   fichier.
3. Le fichier se change par un commit, qui cite la raison ; un changement de version majeure du SDK repasse par la 008
   (validation sur le nouveau SDK).
4. Pas de `dotnet list package --vulnerable` : sans paquet NuGet il ne vérifie rien, et il interroge nuget.org.

## Conséquences

- Une faille élevée dans un outil de construction bloque la livraison jusqu'à la mise à jour du paquet ou une
  dérogation écrite, datée et accordée par le PO.
- Test : un test du lot `HostingTests` (ou voisin) lit `publier.sh`, `publier.ps1` et le fichier des versions, et échoue si
  le niveau d'audit redescend, si `--omit=dev` revient, ou si la vérification des versions disparaît. C'est un garde
  contre la régression du script, pas une preuve de l'audit : la note de livraison donne la sortie réelle de la
  publication.
- Aucun service nouveau : `npm audit` interroge déjà le registre npm.

## Écarté

- **Figer le SDK au correctif près** : chaque correctif de sécurité Microsoft demanderait un commit avant de publier.
- **Analyseur tiers (OWASP Dependency-Check, Snyk…)** : dépendance et service externes, interdits sans accord du PO,
  pour un serveur sans paquet.
