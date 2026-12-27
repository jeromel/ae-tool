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
