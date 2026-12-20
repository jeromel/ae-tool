export interface Position {
  id: string;
  name: string;
  before: string;
  current: string;
  incoming: string;
  conflict: boolean;
}

export interface LayoutPreview { rows: Position[]; token: string; warnings: string[] }

export function layoutPath(id: string) {
  return '/import/qualification/drawing/' + encodeURIComponent(id);
}

export function safePositions(rows: Position[]) {
  return new Set(rows.flatMap((row, i) => row.conflict ? [] : [i]));
}

export function applyLayout(content: string, preview: LayoutPreview, selected: ReadonlySet<number>) {
  if (!content || !preview.token || !selected.size) return null;
  const indexes = preview.rows.flatMap((_, i) => selected.has(i) ? [i] : []);
  return indexes.length === selected.size ? {content, token: preview.token, indexes} : null;
}
