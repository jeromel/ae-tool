export interface Difference {
  kind?: 'field' | 'object' | 'relation' | 'view';
  action?: 'create' | 'archive' | 'update';
  reason?: string | null;
  id: string;
  name: string;
  key: string;
  before: string | null;
  current: string | null;
  incoming: string | null;
  conflict: boolean;
  locked: boolean;
}

export interface Comparison { token: string; rows: Difference[]; skipped: number }

export function fieldName(key: string, labels: Map<string, string>) {
  if (key === '@name') return 'Nom';
  const property = key.startsWith('@@') ? key.slice(1) : key;
  return labels.get(property) || property;
}

const kinds = {field:'Champ', object:'Objet', relation:'Relation', view:'Vue'};
const actions = {create:'Créer', archive:'Archiver', update:'Modifier'};

export function describe(row: Difference, labels: Map<string, string>) {
  const kind = row.kind ?? 'field';
  const field = kind === 'field';
  const action = field && !row.incoming?.trim() ? 'Effacer la valeur' : actions[row.action ?? 'update'];
  return {
    kind: kinds[kind], action, title: field ? fieldName(row.key, labels) : row.key,
    empty: field ? '(vide)' : '(absent)',
  };
}

/** L’indice du serveur reste celui de la liste complète, y compris les lignes protégées. */
export function indexes(rows: Difference[], selected: ReadonlySet<number>): number[] {
  return rows.flatMap((row, i) => !row.locked && selected.has(i) ? [i] : []);
}

export function nonConflicting(rows: Difference[]) {
  return new Set(rows.flatMap((row, i) =>
    (row.kind ?? 'field') === 'field' && (row.action ?? 'update') === 'update' &&
    !row.locked && !row.conflict && row.incoming?.trim() ? [i] : []));
}

export function utf8(bytes: Uint8Array) {
  let text: string;
  try { text = new TextDecoder('utf-8', {fatal:true}).decode(bytes); }
  catch { throw Error('Encodage invalide. Choisissez un fichier XML en UTF-8.'); }
  if (!text.trim()) throw Error('Le fichier XML est vide.');
  return text;
}
