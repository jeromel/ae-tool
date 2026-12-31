export interface BpmnItem {
  key: string;
  page: string;
  label: string;
  bpmnKind?: string;
  condition?: string;
  gateway?: string;
  sourceKey?: string | null;
  targetKey?: string | null;
}

const kinds = new Map([
  ['Pool', 'Participant'], ['Lane', 'Couloir'], ['Task', 'Tâche'], ['Gateway', 'Passerelle'],
  ['Event', 'Événement'], ['Data', 'Donnée'], ['Sequence', 'Séquence'], ['Message', 'Message'],
  ['Read', 'Lecture'], ['Write', 'Écriture'], ['Composition', 'Composition'], ['Assignment', 'Affectation'],
]);

function name(item: BpmnItem | undefined, fallback: string) {
  if (!item) return fallback;
  const label = item.label?.trim();
  if (item.bpmnKind === 'Gateway') {
    const gateway = 'Passerelle ' + (item.gateway || 'indéterminée');
    return label ? label + ' · ' + gateway : gateway + ' · ' + item.key;
  }
  return label || (kinds.get(item.bpmnKind ?? '') ?? 'Forme') + ' · ' + item.key;
}

function readPage(page: string, rows: BpmnItem[], items: Map<string, BpmnItem>) {
  const counts = { Task: 0, Gateway: 0, Event: 0, Data: 0, Sequence: 0, Message: 0, Read: 0, Write: 0 };
  const sequences = new Map<string, {from: string; branches: {condition: string; to: string}[]}>();
  const messages: {from: string; label: string; to: string}[] = [];
  const accesses: {task: string; action: string; data: string}[] = [];
  const participants: string[] = [];
  for (const row of rows) {
    const kind = row.bpmnKind!;
    if (Object.hasOwn(counts, kind)) counts[kind as keyof typeof counts]++;
    const source = items.get(row.sourceKey ?? '');
    const target = items.get(row.targetKey ?? '');
    const from = name(source, 'Source inconnue');
    const to = name(target, 'Cible inconnue');
    if (kind === 'Sequence') {
      // Regrouper les sorties d’une même forme, sans déduire un parcours des positions ou des libellés.
      const key = row.sourceKey || row.key;
      const group = sequences.get(key) ?? {from, branches: []};
      group.branches.push({condition: row.condition?.trim() || row.label?.trim() || '', to});
      sequences.set(key, group);
    } else if (kind === 'Message') {
      messages.push({from, label: row.label, to});
    } else if (kind === 'Read' || kind === 'Write') {
      const dataFirst = source?.bpmnKind === 'Data' || (target?.bpmnKind !== 'Data' && kind === 'Read');
      accesses.push({task: dataFirst ? to : from, action: kind === 'Read' ? 'lit' : 'écrit', data: dataFirst ? from : to});
    } else if (kind === 'Pool' || kind === 'Lane') {
      participants.push(kinds.get(kind) + ' · ' + name(row, ''));
    }
  }
  return {page, counts, sequences: [...sequences.values()], messages, accesses, participants};
}

export function preview(rows: BpmnItem[]) {
  const items = new Map(rows.map(i => [i.key, i]));
  const pages = new Map<string, BpmnItem[]>();
  for (const row of rows) {
    if (!kinds.has(row.bpmnKind ?? '')) continue;
    const group = pages.get(row.page) ?? [];
    group.push(row);
    pages.set(row.page, group);
  }
  return Array.from(pages, ([page, group]) => readPage(page, group, items));
}
