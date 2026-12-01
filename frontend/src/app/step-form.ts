// Formulaire « Ajouter ou modifier une étape » (lot 3, tranche 1a ; EV-14, note de Colbert ; forme : tiroir de Camille).
// Fonctions pures, testées hors navigateur : préremplissage depuis la vue en couloirs, entrée envoyée au plan de création,
// marque de chaque valeur (reconnu, nouveau, à choisir), bilan. Le composant `step-drawer.ts` ne fait que les afficher.
import type { LaneColumn, LaneStep } from './lanes-reading';

/** Champs du plan : leur nom côté serveur (`CreationPlan`). */
export type PlanField = 'processus' | 'capacite' | 'phase' | 'role' | 'outil' | 'lu' | 'ecrit';
export type ListField = 'roles' | 'tools' | 'reads' | 'writes';
export const LIST_FIELDS: { key: ListField; field: PlanField; label: string; hint: string }[] = [
  { key: 'roles', field: 'role', label: 'Acteurs', hint: 'un rôle, ou « Système (exécution automatique) »' },
  { key: 'tools', field: 'outil', label: 'Application ou service', hint: 'une application ou un service applicatif' },
  { key: 'reads', field: 'lu', label: 'Données lues', hint: 'ce que l\'étape consulte' },
  { key: 'writes', field: 'ecrit', label: 'Données écrites', hint: 'ce que l\'étape produit, qui passe à la suivante' },
];

export interface StepForm {
  /** Étape modifiée ; null : une étape ajoutée. */
  stepId: string | null;
  name: string;
  /** Phase d'une étape ajoutée (ignorée pour une étape modifiée). */
  phase: string;
  /** Insérer après cette étape ; « debut » : en tête ; vide : à la fin. */
  after: string;
  roles: string[]; tools: string[]; reads: string[]; writes: string[];
  /** Une tâche par ligne. */
  tasks: string;
  automatic: boolean;
  automaticLabel: string;
  /** Le passage où l'on insère porte une rupture : elle reste « avant » la nouvelle étape, ou va « apres ». */
  ruptureGoes: '' | 'avant' | 'apres';
}

export interface PlanCandidate { id: string; name: string; typeKey: string; where?: string | null; }
export interface PlanLine { key: string; field: string; typed: string; state: string; objectId: string | null; typeKey: string | null; candidates: PlanCandidate[]; by?: string | null; }
export interface PlanResult { lines: PlanLine[]; problems: string[]; applied: boolean; processId: string | null; stepId: string | null; recognized: number; new: number; toChoose: number; }

/** Identifiants déjà reliés à l'étape, par champ : un homonyme se résout par l'objet déjà relié, sans rien demander. */
export type Known = Partial<Record<PlanField, string[]>>;

/** Étape ajoutée : à la fin par défaut, dans la phase de l'étape d'avant. */
export function emptyForm(after = '', phase = ''): StepForm {
  return { stepId: null, name: '', phase, after, roles: [], tools: [], reads: [], writes: [], tasks: '', automatic: false, automaticLabel: '', ruptureGoes: '' };
}

const uniq = (xs: string[]) => xs.filter((x, i) => xs.findIndex((y) => y.toLowerCase() === x.toLowerCase()) === i);

/**
 * Formulaire prérempli d'une étape de la vue (même règle que `CreationPlanTests.Prefill`, côté serveur) : les acteurs par
 * leur nom, l'outil par le service quand l'étape est servie par un service applicatif, les données lues et écrites selon le
 * sens de l'accès. Enregistré sans changement, il ne change rien au référentiel (test serveur sur tout Hydréane).
 */
export function prefill(c: LaneColumn): { form: StepForm; known: Known } {
  const who = c.layers['qui'] ?? [];
  const apps = c.layers['applications'] ?? [];
  const data = c.layers['donnees'] ?? [];
  const reads = data.filter((d) => d.via === 'lu' || d.via === 'lu et écrit');
  const writes = data.filter((d) => d.via === 'écrit' || d.via === 'lu et écrit');
  const tool = (a: (typeof apps)[number]) => (a.viaKind === 'service' && a.via ? { name: a.via, id: a.viaId ?? a.id } : { name: a.name, id: a.id });
  return {
    form: {
      ...emptyForm(),
      stepId: c.id, name: c.name,
      roles: uniq(who.map((w) => w.name)), tools: uniq(apps.map((a) => tool(a).name)),
      reads: uniq(reads.map((d) => d.name)), writes: uniq(writes.map((d) => d.name)),
      tasks: (c.tasks ?? []).join('\n'),
      automatic: !!c.automatic, automaticLabel: c.automaticLabel ?? '',
    },
    known: { role: who.map((w) => w.id), outil: apps.map((a) => tool(a).id), lu: data.map((d) => d.id), ecrit: data.map((d) => d.id) },
  };
}

/** Entrée du plan de création (`PlanInput`) pour une étape d'un processus existant, ou d'un processus nouveau. */
export function planInput(target: { processId: string } | { newProcessName: string; capability?: string }, form: StepForm | null, choices: Record<string, string>) {
  const clean = (xs: string[]) => xs.map((x) => x.trim()).filter((x) => x.length > 0);
  const step = form && {
    stepId: form.stepId, name: form.name.trim(),
    phase: form.stepId ? null : form.phase.trim() || null,
    afterStepId: form.stepId ? null : form.after || null,
    roles: clean(form.roles), tools: clean(form.tools), reads: clean(form.reads), writes: clean(form.writes),
    tasks: clean(form.tasks.split('\n')),
    automatic: form.automatic, automaticLabel: form.automatic ? form.automaticLabel.trim() || null : null,
    ruptureGoes: form.ruptureGoes || null,
  };
  return { ...target, step, choices };
}

/** Ligne du plan pour une valeur tapée dans un champ (le serveur garde la première écriture d'une valeur, casse ignorée). */
export function lineFor(result: PlanResult | null, field: string, typed: string): PlanLine | null {
  const t = typed.trim().toLowerCase();
  return result?.lines.find((l) => l.field === field && l.typed.trim().toLowerCase() === t) ?? null;
}

/** Marque d'une valeur : le mot dit l'état, la couleur ne fait que le doubler (accessibilité). */
export function stateMark(line: PlanLine | null): { word: string; tone: 'ok' | 'new' | 'choose' | 'auto' | 'none' } {
  switch (line?.state) {
    case 'reconnu': {
      // R1 (Haussman, 02/12) : reconnu par un autre nom ou par le mot d'une case, la marque nomme l'objet.
      const name = line.candidates.find((c) => c.id === line.objectId)?.name;
      if (name && line.by === 'mot') return { word: `reconnu : ${name} (affiché « ${line.typed} »)`, tone: 'ok' };
      if (name && line.by === 'autre-nom') return { word: `reconnu : ${name} (autre nom)`, tone: 'ok' };
      return { word: 'reconnu', tone: 'ok' };
    }
    case 'nouveau': return { word: 'nouveau', tone: 'new' };
    case 'a-choisir': return { word: 'à choisir', tone: 'choose' };
    case 'automatique': return { word: 'automatique', tone: 'auto' };
    default: return { word: '', tone: 'none' };
  }
}

/** Les homonymes déjà reliés à l'étape se choisissent d'eux-mêmes ; les autres restent « à choisir ». */
export function autoChoices(result: PlanResult, known: Known, choices: Record<string, string>): Record<string, string> {
  const out = { ...choices };
  for (const l of result.lines) {
    if (l.state !== 'a-choisir' || out[l.key]) continue;
    const ids = known[l.field as PlanField] ?? [];
    const hit = l.candidates.find((c) => ids.includes(c.id));
    if (hit) out[l.key] = hit.id;
  }
  return out;
}

/** Bilan avant d'enregistrer : « 3 reconnus, 2 nouveaux », puis ce qui reste à choisir. */
export function summary(r: PlanResult | null): string {
  if (!r) return '';
  const n = (k: number, one: string, many: string) => `${k} ${k > 1 ? many : one}`;
  const parts = [n(r.recognized, 'reconnu', 'reconnus'), n(r.new, 'nouveau', 'nouveaux')];
  if (r.toChoose) parts.push(n(r.toChoose, 'à choisir', 'à choisir'));
  return parts.join(', ');
}

/** Positions proposées : en tête, puis après chaque étape (« après 4. Pré-analyse automatique »). */
export function afterOptions(steps: LaneStep[]): { value: string; label: string }[] {
  return [{ value: 'debut', label: 'En tête' }, ...steps.map((s) => ({ value: s.column.id, label: `Après ${s.number}. ${s.column.name}` }))];
}

/** Valeur de position pour un « + » placé avant l'étape d'indice i (0 : en tête ; n : à la fin). */
export function afterValue(steps: LaneStep[], i: number): string {
  return i === 0 ? 'debut' : steps[i - 1].column.id;
}

/** Phase proposée pour une étape ajoutée : celle de l'étape d'avant, sinon celle de la première. */
export function phaseFor(steps: LaneStep[], phases: { name: string; index: number }[], after: string): string {
  if (!phases.length) return '';
  const prev = steps.find((s) => s.column.id === after) ?? steps[0];
  return phases.find((p) => p.index === prev?.phase)?.name ?? phases[0].name;
}

/** Le passage où l'on insère porte-t-il une rupture ? Son nom, sinon null (insertion en tête ou à la fin : jamais). */
export function ruptureAt(steps: LaneStep[], after: string): string | null {
  const i = steps.findIndex((s) => s.column.id === after);
  if (i < 0 || i === steps.length - 1) return null;
  return steps[i].rupture?.rupture ?? null;
}

/** Un homonyme dans la liste « Lequel ? » (R5) : son nom, son type en mots, où il sert, ses autres noms ; jamais d'identifiant. */
export function candidateLabel(c: PlanCandidate): string {
  return c.where ? `${c.name} — ${c.where}` : c.name;
}
