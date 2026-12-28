# 040 · Dessiner dans l'outil sans éditeur draw.io intégré

Acceptée par le propriétaire du produit le 28 décembre 2026.

## Contexte

EV-02 demande un éditeur draw.io intégré, alimenté par les objets du référentiel, pour répondre à EF-60, 62, 65 et 67. L'outil sait maintenant composer une vue, et il échange déjà des fichiers avec draw.io.

## Décision

1. La composition de vues dans l'outil, avec l'échange de fichiers draw.io, tient lieu d'éditeur intégré. EV-02 est satisfaite par équivalence.
2. Le contenu d'une vue se modifie chez son maître. Une vue dessinée ici se compose ici. Celles d'Archi et de draw.io gardent leur outil. Une vue exportée puis revenue d'Archi passe sous la maîtrise d'Archi, comme les objets (014) et les relations (015).
3. Un trait représente toujours une relation du référentiel, permise par le métamodèle.

## Conséquences

- Aucun éditeur tiers à héberger ni à maintenir sur le poste (006, 038).
- Le dessin libre sans objet du référentiel reste dans draw.io.
- Une vue composée ici ne part pas vers draw.io. Son export va vers Archi, PNG, SVG et PDF.
