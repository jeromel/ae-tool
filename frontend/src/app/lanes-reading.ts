// Lecture de la vue d'un processus en couloirs (EV-13, image de référence du PO `IMG_1814`, structure de Colbert) :
// phases en chevrons, étapes en colonnes avec leurs tâches, bandes Acteurs, Outils et Données, ruptures entre deux étapes.
// Fonctions pures, testées hors navigateur ; le composant `process-lanes.ts` ne fait que les afficher.
/** Un objet sous une étape (même forme que dans chains-reading.ts). */
export interface StepItem {
  id: string; name: string; typeLabel: string; via: string | null; viaKind: string | null; viaId: string | null; capability: string | null;
  /** Nom de la relation entre l'étape et l'objet (fidélité, décision de Colbert) ; à défaut, le nom de l'objet. */
  label?: string | null;
  /** Famille d'un outil : bureau ou mobile. */
  family?: string | null;
  /** R4 : l'objet est « Proposé », pas encore validé. */
  proposed?: boolean;
}

export interface Passage { relationId: string; to: string; rupture: string | null; reason: string | null; number: number | null; }
export interface FlowColumn {
  rank?: number;
  gateway?: string;
  objectOnly?: boolean;
  branched?: boolean;
  passages?: { relationId: string; targetId: string; targetName: string; condition?: string; isReturn: boolean; rupture?: string }[];
  steps?: FlowColumn[];
}

/** Les positions physiques des colonnes restent distinctes des rangs du graphe. */
export function nonLinear(columns: FlowColumn[]): boolean {
  return columns.some(c => c.branched || c.gateway || (c.passages?.length ?? 0) > 1 ||
    c.passages?.some(p => p.isReturn) || (c.steps && nonLinear(c.steps)));
}

export interface LaneColumn extends FlowColumn {
  id: string; name: string; kind: string; layers: Record<string, StepItem[]>;
  tasks?: string[]; next?: Passage | null; steps?: LaneColumn[]; automatic?: boolean; automaticLabel?: string | null; icon?: string | null;
  /** R4 : l'étape ou la phase est « Proposé ». */
  proposed?: boolean;
  /** Garde de Haussman (03/12) : les processus de tête qui contiennent l'étape ; plus d'un, elle est partagée. */
  inProcesses?: { id: string; name: string }[];
}

/** Une phase : son rang (à partir de 0, il donne sa teinte), la première colonne d'étape qu'elle couvre (à partir de 1) et combien. */
export interface LanePhase { id: string; name: string; index: number; start: number; span: number; }
/** Une étape : son numéro dans le processus, sa phase (rang) et la rupture déclarée vers l'étape suivante. */
export interface LaneStep { column: LaneColumn; number: number; phase: number | null; rupture: Passage | null; }

/**
 * Colonnes de la vue : les étapes de toutes les phases à la suite, numérotées de 1 à n ; les phases couvrent leurs étapes.
 * Un processus sans phases (P2) donne ses étapes seules, sans bande de phases ; un processus sans étapes, une colonne.
 */
export function laneLayout(columns: LaneColumn[]): { phases: LanePhase[]; steps: LaneStep[] } {
  const phases: LanePhase[] = [];
  const steps: LaneStep[] = [];
  const hasPhases = columns.some((c) => (c.steps?.length ?? 0) > 0);
  columns.forEach((c, i) => {
    const inner = c.steps?.length ? c.steps : [c];
    if (hasPhases) phases.push({ id: c.id, name: c.name, index: i, start: steps.length + 1, span: inner.length });
    for (const s of inner) steps.push({ column: s, number: steps.length + 1, phase: hasPhases ? i : null, rupture: s.next?.rupture ? s.next : null });
  });
  return { phases, steps };
}

/** Libellé d'une case : le nom de la relation s'il y en a un, sinon le nom de l'objet. */
export function cellLabel(i: StepItem): string { return i.label?.trim() || i.name; }

/**
 * Outils d'une étape (point 5 de la fiche) : par leur fonction, le libellé de la relation, sinon le service applicatif,
 * sinon l'application ; par leur nom, l'application. Sans doublon, avec leur famille (bureau par défaut).
 */
export function tools(items: StepItem[], by: 'fonction' | 'nom'): { name: string; family: string }[] {
  const out: { name: string; family: string }[] = [];
  for (const a of items) {
    const name = by === 'nom' ? a.name : a.label?.trim() || (a.viaKind === 'service' && a.via ? a.via : a.name);
    if (!out.some((t) => t.name === name)) out.push({ name, family: a.family === 'mobile' ? 'mobile' : 'bureau' });
  }
  return out;
}

/** Noms des outils, sans la famille (point 5). */
export function toolNames(items: StepItem[], by: 'fonction' | 'nom'): string[] { return tools(items, by).map((t) => t.name); }

/** Donnée qui passe à l'étape suivante : ce que l'étape écrit (structure de Colbert). */
export function producedData(items: StepItem[]): StepItem[] {
  return items.filter((d) => d.via === 'écrit' || d.via === 'lu et écrit');
}

/**
 * Données lues d'une étape (lot 3, structure de Colbert) : ce qu'elle lit sans que cela lui arrive déjà par la flèche
 * entrante, c'est-à-dire sans que l'étape d'avant l'écrive. Affichées dans la colonne, précédées de « lu : ». Une donnée
 * lue et écrite par l'étape passe déjà sur sa flèche : elle n'est pas redite.
 */
export function readData(items: StepItem[], previous: StepItem[] | null): StepItem[] {
  const incoming = new Set(producedData(previous ?? []).map((d) => d.id));
  const out = new Set(producedData(items).map((d) => d.id));
  return items.filter((d, i) => d.via === 'lu' && !incoming.has(d.id) && !out.has(d.id) && items.findIndex((x) => x.id === d.id && x.via === 'lu') === i);
}

/** Acteurs d'une étape, comme l'image les écrit : « Agent + Tiers » (libellés des relations, sinon les noms). */
export function actorsText(items: StepItem[]): string {
  return items.map(cellLabel).join(' + ');
}

/** Étiquette d'une rupture : « Rupture n°1 », puis son nom « de → vers ». */
/**
 * T1 (Camille, rendu d'E3) : rang de l'étiquette de chaque rupture, 0 ou 1. Une étiquette couvre deux colonnes, centrée sur
 * son passage : deux ruptures sur des passages voisins se chevauchent. La seconde descend alors d'une ligne (rangs alternés),
 * et son trait s'allonge jusqu'à elle. Le texte n'est jamais raccourci.
 */
export function cutRanks(steps: { rupture?: unknown | null }[]): number[] {
  const ranks: number[] = [];
  steps.forEach((s, i) => {
    const prev = i > 0 && steps[i - 1].rupture ? ranks[i - 1] : 1;
    ranks.push(s.rupture && prev === 0 ? 1 : 0);
  });
  return ranks;
}

export function ruptureLabel(p: Passage): { title: string; name: string } {
  // Fidélité à l'image : « potentielle » compte devant un métier, il ne l'accuse pas.
  return { title: p.number ? `Rupture potentielle n°${p.number}` : 'Rupture potentielle', name: p.rupture ?? '' };
}

/**
 * Teinte d'une phase, parmi les jetons des domaines (clair et sombre) : bleu, vert, orange, indigo, sarcelle, comme l'image
 * du PO. Le rouge est réservé aux ruptures ; au-delà de cinq phases, les teintes reviennent.
 */
export const PHASE_HUES = ['9', '1', '6', '7', '2'];
export function phaseHue(index: number | null): string | null {
  return index === null || index < 0 ? null : PHASE_HUES[index % PHASE_HUES.length];
}

/**
 * Reprise R1 : une étape sans acteur parce qu'elle est automatique ; jamais compté comme un acteur. Les mots de l'image du
 * PO (01/12) : c'est le libellé de la valeur oui de `processus.automatique`, pas un objet « Système ».
 */
export const AUTOMATIC_LABEL = 'Système (exécution automatique)';

/** Mot de la case d'une étape automatique : le sien (`processus.automatique.libelle`, Colbert 01/12), sinon le défaut. */
export function automaticText(label: string | null | undefined): string {
  return label?.trim() || AUTOMATIC_LABEL;
}

/**
 * Case Acteurs (R1, décision de Colbert) : les acteurs, puis « Système (exécution automatique) » quand la colonne l'est
 * (une phase mixte a les deux) ; vide seulement si rien n'est renseigné.
 */
export function whoCell(items: StepItem[], automatic: boolean | undefined): { actors: StepItem[]; automatic: boolean; empty: boolean } {
  return { actors: items, automatic: !!automatic, empty: items.length === 0 && !automatic };
}

/** Libellés des bandes, ceux de l'image du PO. */
export const LANE_BANDS = { steps: 'Étapes du processus', who: 'Acteurs', tools: 'Outils / systèmes', data: 'Flux de données' };

/** Sous-titre : il dit au lecteur extérieur comment lire les outils. */
export function lanesSubtitle(by: 'fonction' | 'nom'): string {
  return by === 'fonction' ? 'Vue fonctionnelle · les outils sont volontairement désignés par leur fonction'
    : 'Vue fonctionnelle · les outils sont désignés par le nom de l\'application';
}

/**
 * R4 (Camille, 02/12 ; M6) : éléments « Proposé » de la vue, comptés une fois chacun : phases, étapes, acteurs, outils et
 * données. La vue les borde en pointillé et dit « N éléments proposés, non validés », en lecture aussi.
 */
export function proposedCount(columns: LaneColumn[]): number {
  const ids = new Set<string>();
  const walk = (c: LaneColumn) => {
    if (c.proposed) ids.add(c.id);
    for (const k of ['qui', 'applications', 'donnees']) for (const i of c.layers[k] ?? []) if (i.proposed) ids.add(i.id);
    (c.steps ?? []).forEach(walk);
  };
  columns.forEach(walk);
  return ids.size;
}

/** Une case est bordée en pointillé si l'un des objets qu'elle montre est « Proposé ». */
export function anyProposed(items: StepItem[]): boolean { return items.some((i) => !!i.proposed); }
