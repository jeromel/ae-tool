/** Une ligne du retour hors ligne, telle que le serveur l'a comparée. */
export interface ReturnRow {
  key: string; owner: string; label: string; state: 'applicable' | 'déjà fait' | 'conflit' | 'impossible' | 'non valide';
  start: string | null; current: string | null; returned: string | null;
}
export interface Review { token: string; author: string | null; rows: ReturnRow[]; }

export const OFFLINE_EXPORT_LABEL = 'Constat hors ligne — champs limités';
export const OFFLINE_RETURN_LABEL = 'Rapporter un constat hors ligne';
export const OFFLINE_EXPORT_HELP = 'Extrait 041 chiffré : date et description de l’étape, nom et description de l’objet envisagé, notes des changements. Ni propriétés techniques, ni flux, ni vues modifiables.';

const ORDER = ['conflit', 'applicable', 'non valide', 'impossible', 'déjà fait'];
const TEXT: Record<ReturnRow['state'], string> = {
  applicable: 'Le scénario n’a pas bougé sur ce point.',
  conflit: 'Le scénario a aussi changé depuis le départ. Reprendre le retour remplace la valeur actuelle.',
  impossible: 'Cet élément n’existe plus ou n’est plus modifiable.',
  'non valide': 'La valeur est trop longue, vide ou mal formée. Saisissez-la dans l’outil.',
  'déjà fait': 'Le scénario porte déjà cette valeur.',
};

export const choosable = (r: ReturnRow): boolean => r.state === 'applicable' || r.state === 'conflit';
export const explain = (r: ReturnRow): string => TEXT[r.state];

/** Les conflits d'abord : ce sont les lignes à décider. */
export const sorted = (rows: ReturnRow[]): ReturnRow[] => [...rows].sort((a, b) => ORDER.indexOf(a.state) - ORDER.indexOf(b.state));

/** Une date se lit au format français, une absence se dit. */
export function shown(row: ReturnRow, value: string | null): string {
  if (!value) return 'Vide';
  return row.key.endsWith(':date') ? value.split('-').reverse().join('/') : value;
}

export function balance(rows: ReturnRow[]): string {
  if (!rows.length) return 'Ce fichier ne contient aucune modification.';
  return ORDER.map((s) => [s, rows.filter((r) => r.state === s).length] as const).filter(([, n]) => n)
    .map(([s, n]) => `${n} ${n < 2 || s === 'déjà fait' ? s : s === 'non valide' ? 'non valides' : s + 's'}`).join(' · ');
}
