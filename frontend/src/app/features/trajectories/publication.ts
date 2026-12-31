/** Constat et publication d'une étape (042), tels que le serveur les calcule. */
export type Verdict = 'conforme' | 'différent' | 'non réalisé';
export interface Field { key: string; label: string; planned: boolean; plannedValue: string | null; current: string | null; options: string[] | null; }
export interface Row { changeId: string; canDiffer: boolean; fields: Field[]; }
export interface Sheet { rows: Row[]; warnings: string[]; flowTypes: string[]; }
export interface FieldChange { field: string; before: string | null; after: string | null; }
export interface Effect { kind: string; id: string; label: string; action: string; changeId: string | null; changes: FieldChange[]; }
export interface MasterRequest { elementId: string; label: string; master: string; field: string | null; current?: string | null; wanted: string | null; done?: boolean; here?: boolean; superseded?: boolean; object?: boolean; }
export interface SameNamed { plannedId: string; name: string; changeId: string; cards: { id: string; name: string; source: string; status: string; hint: string }[]; }
export interface Plan {
  effects: Effect[]; requests: MasterRequest[]; problems: { changeId: string | null; message: string }[]; identities: SameNamed[];
  warnings: string[]; notes: string[]; cancelled: boolean; token: string;
}
export interface Published {
  on: string; by: string; at: string; unplanned: { id: string; label: string; note: string }[]; requests: MasterRequest[];
  lines: { changeId: string; verdict: Verdict; name: string | null; values: { key: string; value: string | null }[] | null; reason: string | null; objectId: string | null }[];
}
export interface Line { verdict: Verdict | null; values: Record<string, string>; reason: string; }
export interface Flow { source: { id: string; name: string } | null; target: { id: string; name: string } | null; name: string; protocol: string; note: string; }

export const emptyLine = (): Line => ({ verdict: null, values: {}, reason: '' });

/** Valeur proposée dans le champ : le prévu, sinon ce que porte l'existant. */
export const proposed = (f: Field): string => (f.planned ? f.plannedValue : f.current) ?? '';

/** Ce qui part au serveur : seulement les valeurs réellement corrigées. */
export function body(on: string, rows: Row[], lines: Record<string, Line>, flows: Flow[], flowType: string, protocolKey: string, identities: Record<string, string>, token: string | null) {
  return {
    on: on || null, token, identities,
    lines: rows.filter((r) => lines[r.changeId]?.verdict).map((r) => {
      const l = lines[r.changeId];
      return {
        changeId: r.changeId, verdict: l.verdict, reason: l.verdict === 'conforme' ? null : l.reason,
        values: l.verdict !== 'différent' ? null
          : r.fields.filter((f) => l.values[f.key] !== undefined && l.values[f.key].trim() !== proposed(f).trim()).map((f) => ({ key: f.key, value: l.values[f.key] })),
      };
    }),
    flows: flows.map((f) => ({
      typeKey: flowType, sourceId: f.source?.id ?? null, targetId: f.target?.id ?? null, note: f.note,
      values: [{ key: '@name', value: f.name }, { key: protocolKey, value: f.protocol }].filter((v) => v.value.trim()),
    })),
  };
}

export const remaining = (rows: Row[], lines: Record<string, Line>): number => rows.filter((r) => !lines[r.changeId]?.verdict).length;

const many = (n: number, one: string, more = one + 's') => `${n} ${n > 1 ? more : one}`;
export function balance(p: Plan): string {
  if (p.problems.length) return `${many(p.problems.length, 'point')} à corriger avant de publier`;
  if (p.cancelled) return 'Rien n’a été réalisé : l’étape sera annulée et l’existant ne change pas';
  return `${many(p.effects.length, 'écriture')} dans l’existant · ${many(p.requests.filter((r) => !r.here).length, 'correction')} à faire dans l’outil d’origine`;
}

export const toCarry = (requests: MasterRequest[]): MasterRequest[] => requests.filter((r) => !r.done);

/** Le mot du bouton choisi, partout où un écart se relit. */
export const verdictText = (v: Verdict): string => v === 'conforme' ? 'comme prévu' : v === 'différent' ? 'autrement' : 'non réalisé';

/** Liste à coller dans une demande, groupée par outil maître. */
export function asText(requests: MasterRequest[]): string {
  const masters = [...new Set(requests.map((r) => r.master))].sort();
  return masters.map((m) => `${m}\n` + requests.filter((r) => r.master === m)
    .map((r) => r.field ? `- ${r.label} · ${r.field} : ${r.wanted || '(vide)'}` : `- ${r.label} : à retirer`).join('\n')).join('\n\n');
}
