export interface Observation {
  rawValue?: string | null;
  source: string;
  sourceLabel: string;
  externalId: string;
  column: string;
  value: string | null;
  category: string | null;
  version: string;
  at: string;
  active: boolean;
}

export interface Field {
  key: string;
  label: string;
  current: string | null;
  authority: string | null;
  conflict: boolean;
  token: string;
  values: Observation[];
}

export function sources(field: Field) {
  return field.values.filter(v => v.active);
}

export function authorityRequest(field: Field, authority: string | null) {
  if (!field.token || (authority !== null && authority !== '@local' && !sources(field).some(v => v.source === authority))) return null;
  return {key:field.key, authority, token:field.token};
}

export function authorityName(field: Field) {
  if (field.authority === null) return 'Automatique';
  if (field.authority === '@local') return 'Valeur locale gelée';
  const source = field.values.find(v => v.source === field.authority && v.active);
  return source?.sourceLabel || (source ? source.source : field.authority + ' (inactive)');
}

export function effectText(field: Field, authority: string | null) {
  if (authority === '@local') return 'La valeur actuelle sera conservée lors des synchronisations.';
  const active = sources(field);
  if (authority === null) {
    if (field.conflict || !active.length) return 'Sans accord des sources actives, la valeur actuelle sera conservée.';
    const empty = field.key !== '@name' && active.some(v => !v.value?.trim());
    return 'La valeur actuelle est conservée. Les règles automatiques reprendront à la prochaine synchronisation.' +
      (empty ? ' Une valeur vide pourra alors effacer ce champ.' : '');
  }
  const source = active.find(v => v.source === authority);
  if (!source) return 'Source inactive. Choisissez une autre option.';
  const effect = source.value?.trim() ? 'La fiche prendra la valeur « ' + source.value.trim() + ' ».'
    : field.key === '@name' ? 'Le nom actuel sera conservé car le nom reçu est vide.'
    : 'La valeur vide effacera la valeur actuelle.';
  return effect + ' Cette source fera foi dès maintenant et aux prochaines synchronisations.';
}
