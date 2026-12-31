/** Un lien vers un type du métamodèle, tel que la matrice de transcodification le porte. */
export interface TypeRow { descendants?: boolean; sourceValue: string; typeKey: string; }
/** Colonne de la source reprise vers une propriété ; `creating` n'existe que dans l'écran (saisie d'une nouvelle clé). */
export interface FieldRow {
  transform?: 'trim' | 'upper' | 'lower' | 'leaf';
  translations?: {from: string; to: string}[];
  sourceField: string; propertyKey: string; label: string; creating?: boolean; }
export interface Mapping {
  idField: string; nameField: string; typeField: string; defaultTypeKey: string;
  types: TypeRow[]; fields: FieldRow[];
}

export function toDraft(m: any): Mapping {
  return {
    idField: m.idField ?? '', nameField: m.nameField ?? '', typeField: m.typeField ?? '', defaultTypeKey: m.defaultTypeKey ?? '',
    types: (m.types ?? []).map((t: any) => ({ sourceValue: t.sourceValue, typeKey: t.typeKey, descendants: !!t.descendants })),
    fields: (m.fields ?? []).map((f: any) => ({ sourceField: f.sourceField, propertyKey: f.propertyKey, label: f.label ?? '',
      transform: f.transform ?? 'trim', translations: (f.translations ?? []).map(({from,to}: {from:string;to:string}) => ({from,to})) })),
  };
}

/** Ce que le serveur attend : sans les champs propres à l'écran, sans lignes vides. */
export function toPayload(d: Mapping): any {
  return {
    idField: d.idField.trim(), nameField: d.nameField.trim(), typeField: d.typeField.trim() || null, defaultTypeKey: d.defaultTypeKey || null,
    types: d.types.filter((t) => t.sourceValue.trim() || t.typeKey).map((t) => ({ sourceValue: t.sourceValue, typeKey: t.typeKey, descendants: !!t.descendants })),
    fields: d.fields.filter((f) => f.sourceField.trim() || f.propertyKey.trim())
      .map((f) => ({ sourceField: f.sourceField, propertyKey: f.propertyKey, label: f.label.trim() || null,
        transform: f.transform ?? 'trim', translations: (f.translations ?? []).map(({from,to}) => ({from,to})) })),
  };
}

export function simulationInput(mapping: Mapping, rows: Record<string,string | null>[]) {
  return {mapping: toPayload(mapping), rows: rows.slice(0,5)};
}

export interface Simulation {
  rows: {name: string; category: string | null; typeKey: string | null; fields: {key:string; raw:string | null; value:string | null}[]}[];
  issues: {message:string}[];
}
