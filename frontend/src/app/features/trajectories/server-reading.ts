export interface ServerFlow {
  id: string;
  sourceName: string;
  targetName: string;
  name?: string | null;
  protocol?: string | null;
  destinationPort?: string | null;
}

export interface ServerState { name: string; applications: string[]; flows: ServerFlow[]; }
export interface ServerComparison { before: ServerState; after: ServerState; }

/** Un remplacement garde l'identifiant du lien même quand ses extrémités changent. */
export function compareFlows(before: ServerFlow[], after: ServerFlow[]) {
  const previous = new Map(before.map(f => [f.id, f]));
  const next = new Map(after.map(f => [f.id, f]));
  return [...new Set([...previous.keys(), ...next.keys()])].map(id => ({
    id, before: previous.get(id) ?? null, after: next.get(id) ?? null,
  })).sort((a, b) => Number(knownPort(b)) - Number(knownPort(a)));

  function knownPort(row: { before: ServerFlow | null; after: ServerFlow | null }) {
    return !!(row.before?.destinationPort || row.after?.destinationPort);
  }
}
