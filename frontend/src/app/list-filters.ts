// Filtres d'une liste passés dans l'adresse (U21, 032 §3.1) : le clic sur une barre d'un tableau de bord ouvre la liste
// avec ses filtres posés. La règle est celle de DashboardTests.Matches côté serveur : même filtre, même nombre.
// Module sans dépendance : il se teste seul sous node --test.

export const NOT_FILLED = 'non renseigné';
export const DEPARTED = 'déjà parti';

/** Les paramètres reconnus, dans l'ordre d'affichage des pastilles. */
export const URL_FILTERS = ['echeance', 'du', 'au', 'time', 'exposition', 'annuaire', 'referent', 'referent-du', 'referent-au'] as const;

/** Ancienne question d'EV-22 → question unique et son état (Camille, revue d'EV-22 : une seule question, une partition). */
export const QUESTION_ALIASES: Record<string, { question: string; echeance: string }> = {
  'hors-support': { question: 'fin-support', echeance: 'hors support' },
  'fin-support-12-mois': { question: 'fin-support', echeance: 'dans 12 mois' },
  'echeance-inconnue': { question: 'fin-support', echeance: 'échéance inconnue' },
};

function today(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

function within(date: string | null | undefined, from: string | undefined, to: string | undefined): boolean {
  if (!date) return false;
  return (!from || date >= from) && (!to || date <= to);
}

/** Vrai si la ligne passe tous les filtres de l'adresse (les paramètres inconnus sont ignorés). */
export function matchesParams(params: Record<string, string | undefined>, row: any, now: string = today()): boolean {
  const p = params;
  if (p['echeance'] !== undefined && (row.deadline ?? row.endOfSupport) !== p['echeance']) return false;
  if ((p['du'] !== undefined || p['au'] !== undefined) && !within(row.deadlineDate ?? row.endDate, p['du'], p['au'])) return false;
  if (p['time'] !== undefined && row.time !== p['time']) return false;
  if (p['exposition'] !== undefined && row.exposure !== p['exposition']) return false;
  if (p['annuaire'] !== undefined && !(row.directory ?? []).includes(p['annuaire'])) return false;
  if (p['referent'] !== undefined) {
    const d = row.referentLeaving as string | null | undefined;
    if (p['referent'] === NOT_FILLED ? !!d : !(d && /^\d{4}-\d{2}-\d{2}$/.test(d) && d < now)) return false;
  }
  if ((p['referent-du'] !== undefined || p['referent-au'] !== undefined) && !within(row.referentLeaving, p['referent-du'], p['referent-au'])) return false;
  return true;
}

function frDay(iso: string): string { const [y, m, d] = iso.split('-'); return `${d}/${m}/${y}`; }

/** Les pastilles des filtres posés, en mots : « Échéance : hors support », « Échéance du 01/01/2027 au 31/03/2027 ». */
export function filterLabels(params: Record<string, string | undefined>): { keys: string[]; label: string }[] {
  const p = params;
  const out: { keys: string[]; label: string }[] = [];
  if (p['echeance'] !== undefined) out.push({ keys: ['echeance'], label: `Échéance : ${p['echeance']}` });
  if (p['du'] !== undefined || p['au'] !== undefined) {
    out.push({ keys: ['du', 'au'], label: p['au'] !== undefined ? `Échéance du ${frDay(p['du'] ?? '')} au ${frDay(p['au'])}` : `Échéance à partir du ${frDay(p['du'] ?? '')}` });
  }
  if (p['time'] !== undefined) out.push({ keys: ['time'], label: `Position TIME : ${p['time']}` });
  if (p['exposition'] !== undefined) out.push({ keys: ['exposition'], label: `Exposition : ${p['exposition']}` });
  if (p['annuaire'] !== undefined) out.push({ keys: ['annuaire'], label: `Annuaire, protocole : ${p['annuaire']}` });
  if (p['referent'] !== undefined) out.push({ keys: ['referent'], label: `Départ du référent : ${p['referent']}` });
  if (p['referent-du'] !== undefined || p['referent-au'] !== undefined) {
    out.push({ keys: ['referent-du', 'referent-au'], label: p['referent-au'] !== undefined
      ? `Départ du référent du ${frDay(p['referent-du'] ?? '')} au ${frDay(p['referent-au'])}` : `Départ du référent à partir du ${frDay(p['referent-du'] ?? '')}` });
  }
  return out;
}
