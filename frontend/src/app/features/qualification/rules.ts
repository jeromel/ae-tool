export interface ElementRow {
  key: string; label: string; concept: string | null; shape?: string; properties?: Record<string, string>;
  container?: string; conceptHow?: string | null; page?: string; typeKey?: string | null; proposal?: string;
}
export interface Condition { field: string; op: string; value: string }
export interface Rule { all: boolean; conditions: Condition[]; typeKey: string }

export function fields(row: ElementRow): Record<string, string> {
  const values: Record<string, string> = { Nom: row.label, Concept: row.concept ?? '', Forme: row.shape ?? '',
    Conteneur: row.container ?? '', Page: row.page ?? '', Reconnaissance: row.conceptHow ?? '' };
  for (const [k,v] of Object.entries(row.properties ?? {})) values['Propriété · ' + k] = v;
  return values;
}

const normalize = (s: string) => s.trim().normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();

export function valid(rule: Rule): boolean {
  return typeof rule?.typeKey === 'string' && !!rule.typeKey && typeof rule.all === 'boolean' &&
    Array.isArray(rule.conditions) && rule.conditions.length > 0 && rule.conditions.length <= 20 &&
    rule.conditions.every(c => typeof c?.field === 'string' && !!c.field && typeof c.value === 'string' &&
      !!normalize(c.value) && ['=', 'contient', 'commence par'].includes(c.op));
}

export function suggest(row: ElementRow, rules: Rule[]) {
  const source = fields(row);
  const hits = new Map<string, Set<string>>();
  for (const rule of rules) {
    if (!valid(rule)) continue;
    const matches = rule.conditions.filter(c => {
      const expected = normalize(c.value);
      function test(value: string) {
        const actual = normalize(value);
        return c.op === '=' ? actual === expected : c.op === 'contient' ? actual.includes(expected) : actual.startsWith(expected);
      }
      return c.field === 'Toute propriété' ? Object.entries(source).some(([k,v]) => k.startsWith('Propriété · ') && test(v))
        : Object.hasOwn(source, c.field) && test(source[c.field]);
    });
    if (!matches.length || (rule.all && matches.length !== rule.conditions.length)) continue;
    const reasons = hits.get(rule.typeKey) ?? new Set<string>();
    for (const c of matches) reasons.add([c.field, c.op, c.value].join(' '));
    hits.set(rule.typeKey, reasons);
  }
  return Array.from(hits, ([typeKey, reasons]) => ({ typeKey, reason: [...reasons].join(' · ') }));
}
