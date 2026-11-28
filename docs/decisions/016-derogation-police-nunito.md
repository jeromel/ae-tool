# 016 — Dérogation à la décision 006 : la police Nunito, servie par l'outil

**État : Acceptée** (28/11/2026) : accordée par Haussman sur délégation du PO pour la première version d'EV-09, puis confirmée par le PO
(`shared/notes/note-references-style-ev09-haussman.md`, « Délégation du PO »).

Déroge à la [006](006-aucune-dependance-tierce.md) pour un fichier de police. Elle ne la remplace pas : la règle
« aucune bibliothèque de composants, de graphiques ou de diagrammes » reste entière.

## Contexte

EV-09 (« des écrans qui se présentent comme des diapositives ») demande un thème « festif ». La planche de Camille
(`shared/maquettes/maquette-ecrans-presentation-camille.md` §5) tient avec la police système, mais elle propose Nunito,
dont les formes arrondies sont celles des références jointes par le PO. Jusqu'ici, l'outil n'utilisait que des polices
système (Bahnschrift, Segoe UI). Le dossier de dérogation est dans `shared/notes/note-derogation-nunito-colbert.md`.

## Décision

- **Dépendance** : la police Nunito, en **un seul fichier** `woff2` à graisse variable (≈ 280 ko).
- **Licence** : SIL Open Font License 1.1. Le fichier `OFL.txt` est versionné à côté de la police, et l'éditeur se lit
  dans ce fichier.
- **Service** : le fichier est servi par l'outil (`frontend/public/`) et déclaré par un `@font-face` local, **sans aucun
  appel externe**. La politique de sécurité du contenu (`AuthSetup.cs`, `default-src 'self'`) bloque déjà toute police
  venue d'ailleurs : un lien vers Google Fonts ne chargerait pas.
- **Repli** : la pile `'Nunito', 'Segoe UI', system-ui, sans-serif` est conservée. Les glyphes absents de Nunito (`▶`,
  `▾`, `✕`, `✎`, `◉`, `ⓘ`) viennent de la police système, comme aujourd'hui (vérifié sur le banc par Camille, le 28/11).
- **Nomenclature** : une entrée dans `docs/nomenclature/` (SBOM de l'interface), par Emmett.

## Conséquences

- Pas de code exécuté et pas de mise à jour à suivre. La surface de sécurité reste celle du moteur de rendu du navigateur.
- Le premier chargement pèse ≈ 280 ko de plus ; ensuite, le fichier est en cache.
- **Une deuxième police, ou une deuxième famille, demande une nouvelle dérogation.** Il en va de même pour une police
  d'icônes : les icônes d'EV-09 sont dessinées en CSS.
- Pour revenir en arrière, il suffit de retirer le fichier et le `@font-face` : la pile de repli prend le relais sans
  aucune autre modification.

## Écarté

- **Police système seule** : coût nul, et la planche tient avec elle (`3-apres-dict-police-systeme.png`). Écartée par
  l'arbitre, qui a jugé sur les références du PO.
- **Google Fonts en ligne** : un appel vers un tiers à chaque ouverture, bloqué par la politique de sécurité du contenu
  et contraire à la 006.
- **Plusieurs graisses en fichiers séparés** : plusieurs fichiers pour le même résultat que le fichier à graisse variable.
