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
    // E4 : la question « remplacer ou renommer » n'a jamais de réponse d'avance (le candidat est l'objet déjà relié).
    if (l.state !== 'a-choisir' || l.field === 'renommage' || out[l.key]) continue;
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

// ------------------------------------------------------------------------------------------------------------------------
// Saisie dans la case (EV-18 « le mieux », incrément E1 ; maquette de Camille §4.1 à §4.4 et §13) : l'ordre des cases (Tab),
// les valeurs qu'une case montre à la saisie, et le formulaire d'une seule case, construit sur le formulaire prérempli de
// l'étape : le serveur reçoit l'étape entière, dont une case a changé. Enregistrer sans rien changer ne change rien.

export type CellField = 'name' | ListField | 'tasks';

/** Ordre de Tab dans une colonne : Nom → Acteurs → Outil → Lu → Écrit → Tâches, puis le Nom de la colonne suivante. */
export const CELL_ORDER: CellField[] = ['name', 'roles', 'tools', 'reads', 'writes', 'tasks'];

export const CELL_INFO: Record<CellField, { label: string; empty: string; plan: PlanField | null; multi: boolean }> = {
  name: { label: 'Nom', empty: '+ nom', plan: null, multi: false },
  roles: { label: 'Acteurs', empty: '+ acteur', plan: 'role', multi: true },
  tools: { label: 'Outil', empty: '+ outil', plan: 'outil', multi: true },
  reads: { label: 'Lu', empty: '+ lu', plan: 'lu', multi: true },
  writes: { label: 'Écrit', empty: '+ écrit', plan: 'ecrit', multi: true },
  tasks: { label: 'Tâches', empty: '+ tâche', plan: null, multi: false },
};

export interface Cell { index: number; field: CellField; }

/** Case suivante (dir 1) ou précédente (dir -1) ; null au bout de la vue. */
export function nextCell(count: number, c: Cell, dir: 1 | -1): Cell | null {
  const k = CELL_ORDER.indexOf(c.field) + dir;
  if (k >= 0 && k < CELL_ORDER.length) return { index: c.index, field: CELL_ORDER[k] };
  const index = c.index + dir;
  if (index < 0 || index >= count) return null;
  return { index, field: dir === 1 ? CELL_ORDER[0] : CELL_ORDER[CELL_ORDER.length - 1] };
}

/** Case voisine aux flèches : gauche et droite changent de colonne, haut et bas de case. */
export function arrowCell(count: number, c: Cell, key: string): Cell | null {
  const k = CELL_ORDER.indexOf(c.field);
  switch (key) {
    case 'ArrowLeft': return c.index > 0 ? { ...c, index: c.index - 1 } : null;
    case 'ArrowRight': return c.index < count - 1 ? { ...c, index: c.index + 1 } : null;
    case 'ArrowUp': return k > 0 ? { ...c, field: CELL_ORDER[k - 1] } : null;
    case 'ArrowDown': return k < CELL_ORDER.length - 1 ? { ...c, field: CELL_ORDER[k + 1] } : null;
    default: return null;
  }
}

/** Valeurs qu'une case montre à l'ouverture de la saisie (celles du formulaire prérempli : l'outil par son service). */
export function cellValues(column: LaneColumn, field: CellField): string[] {
  const f = prefill(column).form;
  if (field === 'name') return [f.name];
  if (field === 'tasks') return f.tasks ? f.tasks.split('\n') : [];
  return f[field];
}

/**
 * Formulaire envoyé au plan pour une case : l'étape préremplie, dont seule cette case change. Pour une étape nouvelle
 * (column null), seul le nom existe, avec la position, la phase et la place de la rupture du passage.
 */
export function cellForm(column: LaneColumn | null, field: CellField, values: string[],
  insert: { after: string; phase: string; ruptureGoes?: '' | 'avant' | 'apres' } | null = null): { form: StepForm; known: Known } {
  if (!column) {
    const form = { ...emptyForm(insert?.after ?? '', insert?.phase ?? ''), name: (values[0] ?? '').trim(), ruptureGoes: insert?.ruptureGoes ?? '' };
    return { form, known: {} };
  }
  const base = prefill(column);
  const clean = values.map((v) => v.trim()).filter((v) => v.length > 0);
  const form: StepForm = { ...base.form };
  if (field === 'name') form.name = clean[0] ?? '';
  else if (field === 'tasks') form.tasks = clean.join('\n');
  else form[field] = clean.filter((v, i) => clean.findIndex((w) => w.toLowerCase() === v.toLowerCase()) === i);
  return { form, known: base.known };
}

/** La saisie part du bord droit de la case pour les trois dernières colonnes (elle ne sort pas de la grille). */
export function anchorRight(index: number, count: number): boolean { return count > 3 && index >= count - 3; }

/** Une touche qui ouvre la saisie en tapant directement : un caractère imprimable, sans Ctrl, Alt ni Méta. */
export function typingKey(e: { key: string; ctrlKey?: boolean; altKey?: boolean; metaKey?: boolean }): boolean {
  return e.key.length === 1 && !e.ctrlKey && !e.altKey && !e.metaKey && e.key !== ' ';
}

// ---------------------------------------------------------------------------------------- EV-18 E3 : retirer une étape

export interface RemovalOption { value: string; label: string; hint?: string | null; }
export interface RemovalResult {
  stepName: string | null; number: number | null; effects: string[]; question: string | null; options: RemovalOption[];
  problems: string[]; applied: boolean; shared: boolean;
}

/** Titre du tiroir de retrait (maquette de Camille §4.5) : « Retirer l'étape 7 « Prise de contact » de ce processus ? ». */
export function removalTitle(r: Pick<RemovalResult, 'number' | 'stepName'>): string {
  return `Retirer l'étape ${r.number} « ${r.stepName} » de ce processus ?`;
}

/** Le bouton n'agit qu'une fois la question de la rupture répondue (aucune réponse cochée d'avance). */
export function removalReady(r: Pick<RemovalResult, 'question' | 'options' | 'problems'>, answer: string | null): boolean {
  if (r.problems.length) return false;
  return !r.question || r.options.some((o) => o.value === answer);
}

/**
 * Suppr (Camille et Haussman, rendu d'E3) : sur une case Acteurs, Outils, Lu ou Écrit, il vide la case (les liens de l'étape
 * sont archivés, les objets restent) ; sur la case de l'étape (nom, tâches), il ouvre le retrait de l'étape.
 */
export const EMPTIABLE: CellField[] = ['roles', 'tools', 'reads', 'writes'];
const EMPTIED: Partial<Record<CellField, string>> = { roles: 'acteurs', tools: 'outils', reads: 'données lues', writes: 'données écrites' };
/** « Vidé : outils de l'étape 6 ». */
export function emptiedNote(field: CellField, number: number): string { return `Vidé : ${EMPTIED[field] ?? field} de l'étape ${number}`; }
/** Ce que « Défaire » dira (Camille) : « outils de l'étape 6 vidés », « données lues de l'étape 2 vidées ». */
export function emptiedUndo(field: CellField, number: number): string {
  return `${EMPTIED[field] ?? field} de l'étape ${number} ${field === 'reads' || field === 'writes' ? 'vidées' : 'vidés'}`;
}

// ---------------------------------------------------------------------------------------- EV-18 E4 : remplacer ou renommer

// V1 (Camille) : le mot de la ligne de la vue (« l'outil »), pas le type ArchiMate ; le type exact reste sur la fiche.
const RENAME_WORDS: Record<string, { fresh: string; the: string; it: string; old: string }> = {
  role: { fresh: 'un acteur nouveau', the: 'l’acteur', it: 'il', old: 'l’ancien' },
  outil: { fresh: 'un outil nouveau', the: 'l’outil', it: 'il', old: 'l’ancien' },
  lu: { fresh: 'une donnée nouvelle', the: 'la donnée', it: 'elle', old: 'l’ancienne' },
  ecrit: { fresh: 'une donnée nouvelle', the: 'la donnée', it: 'elle', old: 'l’ancienne' },
};

/** Nombre d'autres étapes où sert un candidat, lu dans « sert aussi à N autre(s) étape(s)… » (0 sinon). */
export function otherSteps(where: string | null | undefined): number {
  const m = /sert aussi à (\d+)/.exec(where ?? '');
  return m ? Number(m[1]) : 0;
}

/**
 * La question du nom proche (maquette §4.3) : « Gestion des dossiers » devient « Gestion des dossiers DICT ». Deux réponses,
 * aucune cochée d'avance : remplacer pour cette étape seulement, ou renommer l'objet partout. Sous chacune, sa conséquence
 * en une ligne courte ; la phrase longue va dans l'infobulle (reprise de Camille, point 1).
 */
export function renameQuestion(l: PlanLine): { legend: string; options: { value: string; label: string; hint: string; title: string }[] } {
  const w = RENAME_WORDS[l.by ?? ''] ?? RENAME_WORDS['outil'];
  const one = l.candidates.length === 1;
  const legend = one ? `« ${l.candidates[0].name} » devient « ${l.typed} »` : `« ${l.typed} » est proche de ${l.candidates.map((c) => `« ${c.name} »`).join(' et ')}`;
  const others = Math.max(0, ...l.candidates.map((c) => otherSteps(c.where)));
  const stays = others > 1 ? `${w.old} reste aux ${others} autres étapes` : others === 1 ? `${w.old} reste à l’autre étape` : `${w.old} ne sert à aucune autre étape`;
  return {
    legend,
    options: [
      { value: 'remplacer', label: 'Remplacer pour cette étape seulement', hint: stays, title: `${w.fresh} « ${l.typed} » ; ${stays}` },
      ...l.candidates.map((c) => {
        const all = otherSteps(c.where) + 1;
        return {
          value: c.id, label: one ? `Renommer ${w.the} partout` : `Renommer « ${c.name} » partout`,
          hint: all > 1 ? `les ${all} étapes verront le nouveau nom` : 'l’étape verra le nouveau nom',
          title: `${w.it} ${c.where ?? ''}`.trim(),
        };
      }),
    ],
  };
}

/**
 * V3 (Camille) : la marque d'une valeur tapée pendant la question. Sans réponse, « à décider » (rien n'est encore nouveau) ;
 * « Remplacer », la marque du plan (« nouveau ») ; « Renommer », aucune (c'est l'objet existant, renommé).
 */
export function renameMark(r: PlanResult | null, field: string, value: string, choices: Record<string, string>,
  mark: { word: string; tone: 'ok' | 'new' | 'choose' | 'auto' | 'none' }): { word: string; tone: 'ok' | 'new' | 'choose' | 'auto' | 'none' } {
  const group = (f: string) => (f === 'lu' || f === 'ecrit' ? 'donnee' : f);
  const k = (s: string) => s.trim().replace(/\s+/g, ' ').toLowerCase();
  const l = renamings(r).find((x) => group(x.by ?? '') === group(field) && k(x.typed) === k(value));
  if (!l) return mark;
  const c = choices[l.key];
  if (!c) return { word: 'à décider', tone: 'choose' };
  return c === 'remplacer' ? mark : { word: '', tone: 'none' };
}

/** Lignes « remplacer ou renommer » d'une simulation. */
export function renamings(r: PlanResult | null): PlanLine[] { return (r?.lines ?? []).filter((l) => l.field === 'renommage'); }

export interface RenameResult { oldName: string | null; name: string | null; typeLabel: string | null; steps: number; processes: string[]; problems: string[]; applied: boolean; }

/** Ce que touche le renommage, dit avant : « Sert à 3 étapes dans 2 processus : P, Q. Toutes verront le nouveau nom. » */
export function renameReach(r: Pick<RenameResult, 'steps' | 'processes'>): string {
  if (!r.steps) return 'Ne sert à aucune étape.';
  const s = r.steps > 1 ? 's' : '';
  return `Sert à ${r.steps} étape${s} dans ${r.processes.length} processus : ${r.processes.join(', ')}. ${r.steps > 1 ? 'Toutes verront' : 'Elle verra'} le nouveau nom.`;
}

/**
 * Objets qu'on peut renommer depuis le menu ⋯ d'une étape : acteurs, outils (le service s'il y en a un), données ; sans
 * doublon. Chacun porte le mot de sa ligne (point 2 de Camille) : « l'outil « Gestion des dossiers »… ».
 */
export function renameTargets(c: LaneColumn): { id: string; name: string; word: string }[] {
  const out: { id: string; name: string; word: string }[] = [];
  const add = (id: string | null | undefined, name: string | null | undefined, word: string) => { if (id && name && !out.some((o) => o.id === id)) out.push({ id, name, word }); };
  for (const w of c.layers['qui'] ?? []) add(w.id, w.name, 'l’acteur');
  for (const a of c.layers['applications'] ?? []) { if (a.viaKind === 'service' && a.via) add(a.viaId ?? a.id, a.via, 'l’outil'); else add(a.id, a.name, 'l’outil'); }
  for (const d of c.layers['donnees'] ?? []) add(d.id, d.name, 'la donnée');
  return out;
}

// ---------------------------------------------------------------------------------------- EV-18 E5 : coller plusieurs étapes

/** Un collage de plusieurs lignes (au moins deux non vides) devient une liste d'étapes ; une seule ligne reste un nom. */
export function pastedList(text: string | null | undefined): string | null {
  const lines = (text ?? '').replace(/\r/g, '').split('\n').filter((l) => l.trim().length > 0);
  return lines.length >= 2 ? lines.join('\n') : null;
}

/** M9 : homonyms[k], les autres processus où une étape de ce nom existe (l'étape collée reste neuve). */
export interface InsertResult { plan: PlanResult; phases: { name: string | null; steps: string[]; tasks: string[][]; homonyms?: string[][] }[]; stepCount: number; taskCount: number; }

/** Titre de l'aperçu : « 3 étapes et 2 tâches à insérer » (M10 : les tâches comptent aussi) ; singuliers. */
export function insertTitle(n: number, tasks = 0, verb = 'à insérer'): string {
  const s = `${n} étape${n > 1 ? 's' : ''}`;
  return `${tasks ? `${s} et ${tasks} tâche${tasks > 1 ? 's' : ''}` : s} ${verb}`;
}

/** W1 (Camille) : la question de rupture, quand on colle plusieurs étapes, nomme les deux bouts. */
export function ruptureSides(steps: string[]): { before: string; after: string } {
  if (steps.length < 2) return { before: 'avant la nouvelle étape', after: 'après la nouvelle étape' };
  return { before: `avant « ${steps[0]} », la première collée`, after: `après « ${steps[steps.length - 1]} », la dernière collée` };
}

/**
 * W2 (Camille, sens tranché par Haussman) : un « + » à la frontière de deux phases demande laquelle, sans réponse d'avance.
 * Null ailleurs (en tête, à la fin, ou au milieu d'une phase).
 */
export function phaseChoice(steps: LaneStep[], phases: { name: string; index: number }[], i: number): [string, string] | null {
  if (i <= 0 || i >= steps.length || steps[i - 1].phase === steps[i].phase) return null;
  const name = (k: number | null) => phases.find((p) => p.index === k)?.name;
  const a = name(steps[i - 1].phase), b = name(steps[i].phase);
  return a && b ? [a, b] : null;
}

/** M11 (§14.3) : ce que disent, au même endroit, les deux vues d'un processus sans étape. */
export const EMPTY_HINT = 'ou collez une liste : une étape par ligne, « # Phase » pour une phase, une ligne en retrait pour une tâche.';
/** X2 (Camille, tranché par Haussman) : sous l'invitation, une ligne discrète ; le lien porte sur la fin de la phrase. */
export const EMPTY_OTHER = 'ou renseignez d\'abord ';
export const EMPTY_OTHER_LINK = 'ce qui entre, ce qui sort et l\'outil du processus';

/**
 * Garde décidée par Haussman (03/12, revue de Colbert) : une étape déjà partagée (venue d'Archi) se modifie dans la case ou le
 * tiroir ; on dit où elle sert aussi, avant la saisie. E3 le dit déjà au retrait. null : l'étape ne sert qu'ici.
 */
export function sharedNote(column: { inProcesses?: { id: string; name: string }[] } | null | undefined, processId: string): string | null {
  const others = (column?.inProcesses ?? []).filter((p) => p.id !== processId).map((p) => `« ${p.name} »`);
  return others.length ? `Cette étape sert aussi à ${others.join(', ')} : la modifier la change aussi là-bas.` : null;
}

/**
 * M9, forme courte (Y1 de Camille, 03/12) : une ligne sous l'étape collée ; un seul processus au nom court est nommé, sinon
 * leur nombre ; les noms complets vont dans l'infobulle. null : aucun homonyme.
 */
export function homonymLine(names: string[] | null | undefined): { text: string; title: string } | null {
  if (!names?.length) return null;
  const title = 'Une étape de ce nom existe dans ' + names.map((n) => `« ${n} »`).join(', ');
  const where = names.length === 1 && names[0].length <= 32 ? `« ${names[0]} »` : `${names.length} ${names.length > 1 ? 'autres processus' : 'autre processus'}`;
  return { text: `même nom dans ${where} · ce sera une étape à part`, title };
}
