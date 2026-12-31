export interface IdentityReview {
  token: string;
  items: {
    id: string;
    name: string;
    typeLabel: string;
    candidates: {id:string; name:string; source:string; refs:string[]}[];
  }[];
}

export interface ImportResult { identityReview?: IdentityReview | null }
export type IdentityChoices = Record<string, string | null>;

/** Une clé absente reste à décider. Seul un choix explicite de création vaut null. */
export function resolveChoices(review: IdentityReview, choices: ReadonlyMap<string,string | null>): IdentityChoices | null {
  if (!review.token || !review.items.length || review.items.length !== choices.size) return null;
  const used = new Set<string>();
  for (const item of review.items) {
    const target = choices.get(item.id);
    if (target === undefined) return null;
    if (target === null) continue;
    if (used.has(target) || !item.candidates.some(c => c.id === target)) return null;
    used.add(target);
  }
  return Object.fromEntries(choices);
}

export function fileContent(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1] ?? '');
    reader.onerror = () => reject(new Error('Lecture du fichier Archi impossible.'));
    reader.readAsDataURL(file);
  });
}
