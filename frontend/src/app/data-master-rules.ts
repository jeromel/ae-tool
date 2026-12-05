/** EV-23 : règles de la ligne « Maître » de la fiche d'une donnée, sans Angular (testées par node --test). */

export interface MasterCandidate { id: string; name: string; note: string }

/** Le rôle d'une copie, tel que la fiche l'affiche : « relais » se dit (il compte pour la règle des flux), le consommateur va sans dire. */
export function copyRole(role: string | null): string | null {
  return role && role !== 'Consommateur' ? role.toLowerCase() : null;
}

/** Les applications proposées d'abord : les maîtres actuels, puis celles qui accèdent déjà à la donnée (maquette §2). */
export function masterCandidates(card: { masters: { appId: string; appName: string }[]; copies: { appId: string; appName: string; role: string | null }[] }): MasterCandidate[] {
  const out: MasterCandidate[] = card.masters.map((m) => ({ id: m.appId, name: m.appName, note: 'maître actuel' }));
  for (const c of card.copies)
    if (!out.some((x) => x.id === c.appId)) out.push({ id: c.appId, name: c.appName, note: c.role ? `y accède (${c.role.toLowerCase()})` : 'y accède' });
  return out;
}

/** La question posée quand un autre maître existe ; null s'il n'y en a pas, ou si l'application choisie est le seul maître. */
export function masterQuestion(masters: { appId: string; appName: string }[], chosenId: string | null): { text: string; replace: string; add: string } | null {
  if (!chosenId) return null;
  const others = masters.filter((m) => m.appId !== chosenId);
  if (!others.length) return null;
  const names = others.map((m) => m.appName).join(', ');
  return {
    text: others.length > 1 ? `La donnée a déjà pour maîtres ${names}.` : `La donnée a déjà pour maître ${names}.`,
    replace: `Remplacer : ${names} ${others.length > 1 ? 'deviennent des copies' : 'devient une copie'}, en relais`,
    add: 'Ajouter un maître de plus (signalé, pas refusé)',
  };
}
