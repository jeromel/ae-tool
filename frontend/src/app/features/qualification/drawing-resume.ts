import type { DrawioChoice } from '../../drawio-choices';
import type { Rule } from './rules';

export interface DrawingState {
  fileName: string;
  content: string;
  rules: Rule[];
  choices: Record<string, DrawioChoice>;
  sameDrawing: Record<string, boolean>;
}

interface Item {
  key: string; kind: string; label: string; sourceKey?: string | null; targetKey?: string | null;
  proposal: string; targetId: string | null; candidates: {id:string; name:string; typeLabel:string | null}[];
}

/** Les décisions ne remplacent jamais silencieusement les nouveaux rapprochements du référentiel. */
export function reconcile(items: Item[], replay: Item[], saved: DrawingState['choices'],
    objects: Set<string>, relations: Set<string>) {
  const resolved = new Map(replay.map(i => [i.key,i]));
  const choices: DrawingState['choices'] = Object.create(null);
  const review = new Map<string,string>();
  const all = new Map([...replay, ...items].map(i => [i.key,i]));
  for (const i of all.values()) {
    const c = saved[i.key];
    if (!c) continue;
    const updated = resolved.get(i.key);
    const target = updated?.candidates.find(t => t.id === c.targetId);
    if (c.action === 'créer' && c.typeKey && !(i.kind === 'objet' ? objects : relations).has(c.typeKey))
      review.set(i.key, 'Type indisponible · ' + c.typeKey);
    else if (c.action === 'créer' && (i.proposal === 'lier' || updated?.proposal === 'lier' || i.candidates.length))
      review.set(i.key, 'Création à revoir · une fiche ou une relation correspond désormais.');
    else if (c.action === 'lier' && c.targetId && (!target || (c.picked &&
      (c.picked.name !== target.name || c.picked.typeLabel !== target.typeLabel))))
      review.set(i.key, 'Lien à revoir · ' + (c.picked?.name || c.targetId));
    else choices[i.key] = c;
  }
  for (const i of all.values()) {
    if (i.kind === 'relation' && (review.has(i.sourceKey ?? '') || review.has(i.targetKey ?? ''))) {
      delete choices[i.key];
      review.set(i.key, 'Vérifiez les extrémités avant de reprendre ce lien.');
    }
  }
  return {choices, review};
}
