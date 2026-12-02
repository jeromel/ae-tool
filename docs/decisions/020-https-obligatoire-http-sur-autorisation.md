# 020 — HTTPS obligatoire hors du poste ; HTTP seulement sur autorisation explicite

**État : Acceptée** (ratifiée par le PO le 02/12/2026 ; proposée le 02/12/2026, chantier SEC-01, point 6 de la demande du PO).

## Contexte

- Les cookies de session et de protection CSRF sont en `SecurePolicy = SameAsRequest` (`Auth/AuthSetup.cs`) : ils ne
  sont `Secure` que si la requête arrive en HTTPS **vue du processus**. Derrière un mandataire qui termine TLS sans que
  `Proxy:Trusted` soit renseigné, l'outil croit être en HTTP : cookies non `Secure`, et une page `http://` provoquée par
  un tiers les ferait circuler en clair.
- Une écoute en HTTP sur le réseau ne produit qu'un **avertissement** au démarrage (`Hosting.Announce`), facile à manquer.
- L'usage local légitime existe : `lancer.sh` et `lancer.ps1` démarrent l'outil en `http://localhost`, hors
  environnement Development (contrôle d'usage S2).

## Décision

1. **Hors Development, l'outil refuse de démarrer** s'il écoute en HTTP (boucle locale comprise) sans réglage explicite
   `Http:Autoriser = true`, ou s'il n'est pas derrière un mandataire déclaré (`Proxy:Trusted`). Le message dit lequel
   des deux régler.
2. **Cookies `Secure` toujours** (`CookieSecurePolicy.Always`), sauf quand `Http:Autoriser = true` : alors
   `SameAsRequest`, comme aujourd'hui.
3. **`Http:Autoriser` n'accepte que la boucle locale** : écouter en HTTP sur une adresse réseau reste refusé, même
   autorisé. HTTP sur le réseau n'a pas de cas d'usage légitime.
4. `lancer.sh` et `lancer.ps1` passent `--Http:Autoriser=true` : le poste local marche comme avant, et le réglage se voit
   dans le script.
5. Derrière un mandataire déclaré, la requête doit arriver en `https` (`X-Forwarded-Proto`) : sinon 400 sur `/api`,
   message « l'outil n'est servi qu'en HTTPS ».

## Conséquences

- Un serveur mal réglé ne démarre plus au lieu d'exposer des mots de passe : c'est voulu, la note de version et
  `docs/installation.md` le disent.
- Tests (`HostingTests`) : démarrage refusé en HTTP réseau, en HTTP local sans autorisation ; accepté en HTTP local
  autorisé, derrière mandataire déclaré ; cookie `Secure` en production, pas avec l'autorisation ; mandataire en `http`
  refusé.

## Écarté

- **Redirection HTTP vers HTTPS par l'outil** : c'est le rôle du mandataire ou d'IIS ; l'outil n'a pas de certificat à
  gérer.
- **Cookies `Secure` même en HTTP local** : marche dans Chrome et Firefox sur `localhost`, pas partout ; le poste local
  serait cassé selon le navigateur.
