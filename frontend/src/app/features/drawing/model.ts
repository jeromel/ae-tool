import type { Box } from '../../auto-layout';

/** Calculs purs du dessin dans l'outil : alignement, cadres possibles, relations autorisées. */
export interface Shape { id: string; elementId?: string | null; name: string; parentId?: string | null; x: number; y: number; w: number; h: number; }
export type Alignment = 'gauche' | 'haut' | 'colonne' | 'ligne' | 'repartir-x' | 'repartir-y';
export interface AllowedRelation { typeKey: string; label: string; anyType: boolean; objectTypes: string[]; }

/** Combien de formes il faut choisir avant qu'un geste ait un sens. */
export const needed = (a: Alignment): number => (a.startsWith('repartir') ? 3 : 2);

export function descendants(id: string, all: readonly { id: string; parentId?: string | null }[]): string[] {
  const direct = all.filter((n) => n.parentId === id).map((n) => n.id);
  return direct.flatMap((d) => [d, ...descendants(d, all)]);
}

/**
 * Positions après alignement, pour les formes qui bougent et ce qu'elles contiennent. La forme la plus à gauche (ou la plus haute)
 * sert de repère. Une forme choisie en même temps que son cadre suit le cadre : elle ne s'aligne pas à part.
 */
export function align(all: readonly Shape[], marked: ReadonlySet<string>, how: Alignment): Record<string, Box> {
  const inside = new Set([...marked].flatMap((id) => descendants(id, all)));
  const chosen = all.filter((n) => marked.has(n.id) && !inside.has(n.id));
  const out: Record<string, Box> = {};
  if (chosen.length < needed(how)) return out;
  const left = Math.min(...chosen.map((n) => n.x));
  const top = Math.min(...chosen.map((n) => n.y));
  const horizontal = how === 'repartir-x';
  const targets = new Map<string, { x: number; y: number }>();
  if (how.startsWith('repartir')) {
    const at = (n: Shape) => (horizontal ? n.x : n.y);
    const size = (n: Shape) => (horizontal ? n.w : n.h);
    const sorted = [...chosen].sort((a, b) => at(a) - at(b));
    const last = sorted[sorted.length - 1];
    const gap = (at(last) + size(last) - at(sorted[0]) - sorted.reduce((s, n) => s + size(n), 0)) / (sorted.length - 1);
    let next = at(sorted[0]);
    for (const n of sorted) {
      targets.set(n.id, horizontal ? { x: Math.round(next), y: n.y } : { x: n.x, y: Math.round(next) });
      next += size(n) + gap;
    }
  } else {
    const lead = chosen.reduce((a, b) => (how === 'colonne' ? (b.x < a.x ? b : a) : b.y < a.y ? b : a));
    for (const n of chosen)
      targets.set(n.id, {
        x: how === 'gauche' ? left : how === 'colonne' ? Math.round(lead.x + lead.w / 2 - n.w / 2) : n.x,
        y: how === 'haut' ? top : how === 'ligne' ? Math.round(lead.y + lead.h / 2 - n.h / 2) : n.y,
      });
  }
  const byId = new Map(all.map((n) => [n.id, n]));
  for (const n of chosen) {
    const to = targets.get(n.id)!;
    const [dx, dy] = [to.x - n.x, to.y - n.y];
    if (!dx && !dy) continue;
    for (const id of [n.id, ...descendants(n.id, all)]) {
      const s = byId.get(id)!;
      out[id] = { x: s.x + dx, y: s.y + dy, w: s.w, h: s.h };
    }
  }
  return out;
}

/** La plus petite forme sous un point : celle dans laquelle on dépose. */
export function shapeAt(all: readonly Shape[], x: number, y: number): Shape | null {
  const hit = all.filter((n) => x >= n.x && x <= n.x + n.w && y >= n.y && y <= n.y + n.h);
  return hit.length ? hit.reduce((a, b) => (b.w * b.h < a.w * a.h ? b : a)) : null;
}

/** Cadres où ranger une forme : ni elle-même, ni ce qu'elle contient. */
export function frames<T extends { id: string; parentId?: string | null }>(all: readonly T[], id: string): T[] {
  const under = new Set([id, ...descendants(id, all)]);
  return all.filter((n) => !under.has(n.id));
}

/** Types de relation que le métamodèle permet vers ce type de cible (EF-62). */
export const relationsTo = (allowed: readonly AllowedRelation[], targetType: string): AllowedRelation[] =>
  allowed.filter((a) => a.anyType || a.objectTypes.includes(targetType));

/** Nom distinct pour deux formes du même objet, dans une liste. */
export function labels(shapes: readonly { id: string; name: string }[]): Map<string, string> {
  const seen = new Map<string, number>();
  return new Map(shapes.map((s) => {
    const n = (seen.get(s.name) ?? 0) + 1;
    seen.set(s.name, n);
    return [s.id, (s.name || '(sans nom)') + (n > 1 ? ` (${n})` : '')];
  }));
}
