export interface ReturnRow {
  key: string; owner: string; label: string; state: 'applicable' | 'déjà fait' | 'conflit' | 'impossible' | 'non valide';
  start: string | null; current: string | null; returned: string | null;
}
export interface Review {
  token: string; author: string | null; interventionOn?: string; scenario?: string; step?: string; rows: ReturnRow[];
}

export const OFFLINE_EXPORT_LABEL = 'Emporter le dossier de terrain';
export const OFFLINE_RETURN_LABEL = 'Rapporter un dossier de terrain';
export const OFFLINE_EXPORT_HELP = 'Fichier chiffré : objets, propriétés, flux, vues et positions des éléments modifiés et de leurs voisins directs. Auteur et date d’intervention obligatoires au retour.';

const ORDER = ['conflit', 'applicable', 'non valide', 'impossible', 'déjà fait'];
const TEXT: Record<ReturnRow['state'], string> = {
  applicable: 'La valeur actuelle est celle du départ.',
  conflit: 'La valeur actuelle a changé depuis le départ. La reprendre remplace cette valeur dans le nouveau brouillon.',
  impossible: 'Cet élément n’existe plus ou n’est plus modifiable.',
  'non valide': 'La valeur est trop longue, vide ou mal formée. Corrigez-la dans le dossier ou dans l’outil.',
  'déjà fait': 'La valeur actuelle est déjà celle du retour.',
};

export const choosable = (r: ReturnRow): boolean => r.state === 'applicable' || r.state === 'conflit';
export const explain = (r: ReturnRow): string => TEXT[r.state];
export const sorted = (rows: ReturnRow[]): ReturnRow[] => [...rows].sort((a, b) => ORDER.indexOf(a.state) - ORDER.indexOf(b.state));

export function shown(row: ReturnRow, value: string | null): string {
  if (!value) return 'Vide';
  return row.key.endsWith(':date') ? value.split('-').reverse().join('/') : value;
}

export function balance(rows: ReturnRow[]): string {
  if (!rows.length) return 'Ce fichier ne contient aucune modification.';
  return ORDER.map((s) => [s, rows.filter((r) => r.state === s).length] as const).filter(([, n]) => n)
    .map(([s, n]) => `${n} ${n < 2 || s === 'déjà fait' ? s : s === 'non valide' ? 'non valides' : s + 's'}`).join(' · ');
}
