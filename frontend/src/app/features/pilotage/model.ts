import type { Brief } from '../../api';

export interface Impact { object: Brief; nature: string }
export interface Link { id: string; name: string; concept: string }
export interface Project {
  project: Brief;
  properties: { label: string; value: string }[];
  documentation?: string;
  vision?: Link[];
  impacts: Impact[];
}

export function scope(items: Impact[]) {
  const visible = items.filter(i => i.nature !== 'Hors périmètre');
  const pending = visible.filter(i => !i.nature || i.nature === 'À qualifier');
  const total = visible.length;
  const known = total - pending.length;
  const layers = new Map<string, Impact[]>();
  for (const i of visible) {
    const key = i.object.layerLabel || 'Couche inconnue';
    if (!layers.has(key)) layers.set(key, []);
    layers.get(key)!.push(i);
  }
  const groups = [...layers].map(([label, rows]) => ({
    label, rows, pending: rows.filter(i => !i.nature || i.nature === 'À qualifier').length,
  })).sort((a, b) => b.rows.length - a.rows.length);
  return { total, known, pending, excluded: items.length - total, groups,
    maximum: groups[0]?.rows.length || 1, percent: total ? Math.round(100 * known / total) : null };
}

export function sections(links: Link[], delivery: boolean) {
  const definitions = delivery ? [
    ['Écarts à combler', 'Gap'], ['Livrables', 'Deliverable'],
    ['États de transition', 'Plateau'], ['Lots et projets liés', 'WorkPackage'],
  ] : [
    ['Objectifs et moteurs', 'Goal', 'Driver'], ['Bénéfices et résultats attendus', 'Outcome', 'Value'],
    ['Parties prenantes', 'Stakeholder'], ['Capacités concernées', 'Capability'],
    ['Exigences et contraintes', 'Requirement', 'Constraint'], ['Constats à examiner', 'Assessment'],
  ];
  return definitions.map(([title, ...keys]) => ({ title, items: links.filter(l => keys.includes(l.concept)) }));
}

export interface Matrix {
  projects: { id: string; name: string }[];
  pairs: { projectA: string; projectB: string; shared: { name: string }[]; linked: string[][] }[];
}

export function neighbours(matrix: Matrix, id: string) {
  const names = new Map(matrix.projects.map(p => [p.id, p.name]));
  return matrix.pairs.filter(p => p.projectA === id || p.projectB === id).map(p => {
    const other = p.projectA === id ? p.projectB : p.projectA;
    return { id: other, name: names.get(other) ?? 'Projet sans nom', shared: p.shared, linked: p.linked };
  }).sort((a, b) => b.shared.length - a.shared.length || b.linked.length - a.linked.length);
}
