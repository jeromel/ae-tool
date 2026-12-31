import type { Pending } from './model';

/** Corps de « Appliquer » : les décisions ne valent que pour le rapport désigné par `reportToken`. */
export function applyRequest(reportToken: string, pending: Pending[], acceptProposals: boolean, syncLinked: boolean) {
  return { reportToken, decisions: pending.map(({ externalId, action, objectId }) => ({ externalId, action, objectId })), acceptProposals, syncLinked };
}

/** Le serveur a refusé d'appliquer parce que le rapport affiché n'est plus le dernier. */
export function reportChanged(e: unknown): boolean {
  return (e as { status?: number } | null)?.status === 409;
}

/** Des décisions attendent, mais elles ont été prises sur un autre rapport que celui qui s'affiche. */
export function decisionsOutdated(decidedOn: string | null, shown: string, pending: Pending[], acceptAll: boolean): boolean {
  return decidedOn !== shown && (pending.length > 0 || acceptAll);
}

/** Alerte en tête du rapprochement. Tant que le rapport affiché est périmé, elle propose de le relire, même si l'erreur a été effacée. */
export function reportAlert(error: string, stale: boolean): { text: string; reread: boolean } | null {
  return error || stale ? { text: error || 'Le rapport affiché n\'est plus le dernier : relisez-le avant de décider.', reread: stale } : null;
}
