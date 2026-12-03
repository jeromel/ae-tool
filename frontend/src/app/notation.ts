/**
 * Régression du 03/12 (revue de Camille, forme validée par Haussman) : « Noter » suit le rôle, pas l'existence d'une
 * notation. Une application jamais notée se note depuis sa fiche ; un lecteur ne voit « Voir la notation » que s'il y a
 * quelque chose à voir. Fonctions pures, testées hors navigateur.
 */

/** Le bouton de notation d'une fiche (ou du tiroir des vues), ou rien. */
export function scoreAction(scorable: boolean, hasAssessment: boolean, canEdit: boolean): 'Noter' | 'Voir la notation' | null {
  if (canEdit && (scorable || hasAssessment)) return 'Noter';
  return hasAssessment ? 'Voir la notation' : null;
}

/** La ligne « Décision » d'une application sans notation (charte §5 : un vide dit quoi faire). */
export const NOT_YET = 'pas encore notée';

/**
 * Ce que dit la ligne « Décision » quand le calcul ne donne pas de décision : « pas encore notée » sans notation,
 * « notation incomplète » quand elle existe mais qu'il manque des preuves ou le besoin (vu à la recette du 03/12).
 */
export function decisionHint(scorable: boolean, hasAssessment: boolean): string | null {
  if (hasAssessment) return 'notation incomplète';
  return scorable ? NOT_YET : null;
}

/** « 3 applications pas encore notées ». */
export function unratedLine(n: number): string {
  return `${n} application${n > 1 ? 's' : ''} pas encore notée${n > 1 ? 's' : ''}`;
}
