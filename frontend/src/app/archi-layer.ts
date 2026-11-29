/**
 * Couche d'un concept ArchiMate, pour peindre une vue en mode « Lisible » aux couleurs du thème (T5, décision de Camille
 * du 29/11, `review-recette-0.15.49-bloc1-camille`). Mêmes jetons que Chaînes et processus et le parcours : une
 * application est bleu ciel partout, un serveur pêche partout. La chaîne de valeur, la ressource et l'orientation vont
 * avec la stratégie (précision de Haussman, 29/11). Tout le reste (motivation, implémentation, migration, inconnu) : neutre.
 */
export type ArchiLayer = 'poste' | 'etape' | 'app' | 'donnee' | 'hote' | 'autre';

const STRATEGY = new Set(['Capability', 'ValueStream', 'Resource', 'CourseOfAction']);
const PHYSICAL = new Set(['Equipment', 'Facility', 'DistributionNetwork', 'Material']);
const TECHNOLOGY = new Set(['Node', 'Device', 'SystemSoftware', 'CommunicationNetwork', 'Path', 'Artifact']);
/** Métier : processus, acteur, rôle, objet métier… et le produit, le contrat, la représentation, qui en sont. */
const BUSINESS_OTHERS = new Set(['Product', 'Contract', 'Representation']);

export function layerOf(concept: string | null | undefined): ArchiLayer {
  if (!concept) return 'autre';
  if (STRATEGY.has(concept)) return 'poste';
  if (concept === 'DataObject') return 'donnee';
  if (concept.startsWith('Business') || BUSINESS_OTHERS.has(concept)) return 'etape';
  if (concept.startsWith('Application')) return 'app';
  if (concept.startsWith('Technology') || TECHNOLOGY.has(concept) || PHYSICAL.has(concept)) return 'hote';
  return 'autre';
}

/** Fond et trait d'une carte de la couche (jetons existants, aucun nouveau). */
export function layerColors(layer: ArchiLayer): { fill: string; stroke: string } {
  return layer === 'autre'
    ? { fill: 'var(--surface)', stroke: 'var(--line-fort)' }
    : { fill: `var(--${layer}-fond)`, stroke: `var(--${layer}-trait)` };
}
