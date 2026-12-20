export interface Criterion {field: string; operator: 'equals' | 'starts' | 'contains'; value: string}
export interface Rule {typeKey: string; matchAny: boolean; criteria: Criterion[]; include: string[]; exclude: string[]}
export interface Row {id: string; name: string; reason: string}
export interface Result {members: Row[]; unknown: Row[]; excluded: Row[]; total: number}
export interface Group {rule: Rule | null; result: Result | null}

export function criterion(): Criterion { return {field:'@name', operator:'equals', value:''}; }
export function blank(): Rule { return {typeKey:'', matchAny:false, criteria:[criterion()], include:[], exclude:[]}; }
export function valid(rule: Rule) {
  return !!rule.typeKey && rule.criteria.length > 0 && rule.criteria.length <= 50 && rule.criteria.every(c => c.field && c.value.trim());
}
export function canSave(rule: Rule, simulated: string) {
  return valid(rule) && simulated === JSON.stringify(rule);
}
export function exception(rule: Rule, id: string, action: 'include' | 'exclude' | null): Rule {
  const include = rule.include.filter(key => key !== id);
  const exclude = rule.exclude.filter(key => key !== id);
  if (action === 'include') include.push(id);
  if (action === 'exclude') exclude.push(id);
  return {...rule, include, exclude};
}
