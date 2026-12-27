export interface CoverageItem {
  id: string;
  name: string;
  typeKey: string;
  typeLabel: string;
  owner?: string | null;
  businessOwner?: string | null;
  businessKey?: string | null;
  dataOwner?: string | null;
  documented: boolean;
  complete?: boolean | null;
  reviewed?: string | null;
  freshness: 'recent' | 'old' | 'missing' | 'future';
}

export interface Coverage { today: string; cutoff: string; months: number; items: CoverageItem[] }
export type Axis = 'typeLabel' | 'owner' | 'businessOwner' | 'dataOwner';

export function rate(part: number, total: number): string {
  return total ? Math.round(part * 100 / total) + ' %' : '—';
}

export function groupCoverage(items: CoverageItem[], axis: Axis) {
  const groups = new Map<string | null, CoverageItem[]>();
  for (const item of items) {
    const key = (axis === 'typeLabel' ? item.typeKey : axis === 'businessOwner' ? item.businessKey : item[axis]) ?? null;
    const group = groups.get(key);
    if (group) group.push(item);
    else groups.set(key, [item]);
  }
  return Array.from(groups, ([key, rows]) => {
    const recent = rows.filter(r => r.freshness === 'recent').length;
    const old = rows.filter(r => r.freshness === 'old').length;
    const future = rows.filter(r => r.freshness === 'future').length;
    const applicable = rows.filter(r => r.complete != null);
    return {
      key, label: rows[0][axis] || 'Non renseigné', rows, recent, old, future,
      missing: rows.length - recent - old - future,
      documented: rows.filter(r => r.documented).length,
      applicable: applicable.length, complete: applicable.filter(r => r.complete).length,
    };
  }).sort((a, b) => b.rows.length - a.rows.length || a.label.localeCompare(b.label, 'fr'));
}
