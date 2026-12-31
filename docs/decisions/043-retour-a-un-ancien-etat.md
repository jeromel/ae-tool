# 043 · Signaler le retour d'un ancien dossier avec son ancien trousseau

**État : Acceptée par le propriétaire le 29 décembre 2026, stockage protégé et données fictives seulement.** Jalon S2.

## Question

Quelqu'un remet ensemble une ancienne copie du dossier et de ses clés. Les saisies récentes manquent, et un accès retiré peut revenir. Comment l'exploitant l'apprend-il, et que fait-il ?

## Décision

1. **Garder un repère à part.** Un petit fichier dans le profil local du compte qui lance l'outil, hors du dossier et du trousseau. Il contient des numéros au hasard, des dates et les raisons données. Rien du SI. `Storage:WitnessDirectory` permet de le placer ailleurs.
2. **Constater, sans deviner.** L'outil compare des numéros, jamais des heures. Si le dossier n'est ni le dernier état connu ni sa suite, il le dit. Une personne donne la raison.
3. **Tout fermer.** L'outil ne charge ni référentiel ni compte. Toute adresse rend une page d'attente et aucun fichier du dossier ou du trousseau ne change.
4. **Rouvrir sur la machine.** Une commande, outil arrêté, avec une raison prise dans une liste. Une seule personne suffit. Remettre l'état récent suffit aussi, sans commande.
5. **Ne rendre qu'un accès.** Après un retour en arrière, seul l'administrateur désigné entre, avec un nouveau mot de passe si son compte est local. Les autres comptes attendent sa revue. Les anciennes sessions sont refusées, les secrets des sources se ressaisissent et les comparaisons planifiées s'arrêtent. Avec l'annuaire Microsoft, un compte créé à la connexion après une reprise attend aussi une revue.
6. **Confirmer un repère absent.** Nouveau poste, dossier déplacé et repère effacé se ressemblent. Une confirmation sur la machine est demandée, sans revue des comptes pour un nouveau poste ou une copie de travail. Toute autre raison, ou un repère illisible, demande un administrateur désigné.
7. **Écrire dans l'ordre.** Fichier temporaire, inventaire, remplacement, repère. Une coupure à n'importe quel point s'achève à la réouverture.
8. **Ne pas contourner par un transfert.** Une destination déjà suivie ne reçoit que la suite de son dernier état.

## Conséquences

- Un seul processus ouvre un dossier protégé. Le second est refusé.
- Le schéma ne change pas. Une ancienne version ouvre encore le dossier, ignore la fermeture et la revue des comptes, et efface le suivi. Au retour à la version récente, une reprise est demandée.
- Si le repère ne peut pas s'écrire, l'enregistrement reste valable et l'écran Sauvegardes signale le retard.
- Au premier démarrage après la mise à jour, le suivi commence sans alerte. Un retour antérieur n'est pas vu.

## Limites

- **Non détectés** : retour de toute la machine ou du profil avec le dossier, action d'une personne qui dispose du compte d'exécution ou qui administre le poste, ancien couple ouvert avant tout suivi. Une absence d'alerte ne prouve pas que l'état est récent.
- **Fausse alerte possible** : coupure de courant quand le profil et le dossier sont sur deux disques. La reprise sur la machine la lève.
- L'installation standard, sans trousseau, n'est pas couverte.
- Les droits Windows du repère, les profils itinérants et une exécution en service restent à éprouver avec S3.

## Avis

L'urbaniste et la sécurité préféraient garder une consultation pendant la fermeture. L'urbaniste et l'architecte se contentaient d'un avertissement sans repère. La sécurité voulait qu'une ancienne version refuse le dossier et qu'un repère non écrit refuse l'enregistrement. Le propriétaire a tranché les trois premiers points. Le dernier suit l'architecte.
