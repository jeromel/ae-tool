export interface Removed { pageId: string; viewName: string; shapes: string[]; links: number }
export interface Withdrawal { token: string; page: string; label: string; kind: string; blocked?: string | null }

export function tokens(rows: Withdrawal[] | undefined, checked: ReadonlySet<string>) {
  return [...new Set((rows ?? []).filter(r => r.token && !r.blocked && checked.has(r.token)).map(r => r.token))];
}

export function needsReview(item: {change?: string | null; proposal: string}) {
  return item.change !== 'inchangé' && item.proposal !== 'dessin';
}

export function differences(items: {change?: string | null}[], removed: Removed[] = []) {
  return {
    added: items.filter(i => i.change === 'nouveau').length,
    changed: items.filter(i => i.change === 'modifié').length,
    kept: items.filter(i => i.change === 'inchangé').length,
    removed: removed.reduce((total, page) => total + page.shapes.length + page.links, 0),
  };
}
