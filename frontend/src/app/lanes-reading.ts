// Lecture de la vue d'un processus en couloirs (EV-13, image de référence du PO `IMG_1814`, structure de Colbert) :
// phases en chevrons, étapes en colonnes avec leurs tâches, bandes Acteurs, Outils et Données, ruptures entre deux étapes.
// Fonctions pures, testées hors navigateur ; le composant `process-lanes.ts` ne fait que les afficher.
/** Un objet sous une étape (même forme que dans chains-reading.ts). */
export interface StepItem { id: string; name: string; typeLabel: string; via: string | null; viaKind: string | null; viaId: string | null; capability: string | null; }

export interface Passage { relationId: string; to: string; rupture: string | null; reason: string | null; number: number | null; }
export interface LaneColumn {
  id: string; name: string; kind: string; layers: Record<string, StepItem[]>;
  tasks?: string[]; next?: Passage | null; steps?: LaneColumn[]; automatic?: boolean;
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

/** Outil d'une étape (point 5 de la fiche) : par sa fonction, le service applicatif s'il y en a un, sinon par son nom. */
export function toolNames(items: StepItem[], by: 'fonction' | 'nom'): string[] {
  const names = items.map((a) => (by === 'fonction' && a.viaKind === 'service' && a.via ? a.via : a.name));
  return [...new Set(names)];
}

/** Donnée qui passe à l'étape suivante : ce que l'étape écrit (structure de Colbert). */
export function producedData(items: StepItem[]): StepItem[] {
  return items.filter((d) => d.via === 'écrit' || d.via === 'lu et écrit');
}

/** Acteurs d'une étape, comme l'image les écrit : « Agent réseau + Entreprise de travaux ». */
export function actorsText(items: StepItem[]): string {
  return items.map((w) => w.name).join(' + ');
}

/** Étiquette d'une rupture : « Rupture n°1 », puis son nom « de → vers ». */
export function ruptureLabel(p: Passage): { title: string; name: string } {
  return { title: p.number ? `Rupture n°${p.number}` : 'Rupture', name: p.rupture ?? '' };
}

/**
 * Teinte d'une phase, parmi les jetons des domaines (clair et sombre) : bleu, vert, orange, indigo, sarcelle, comme l'image
 * du PO. Le rouge est réservé aux ruptures ; au-delà de cinq phases, les teintes reviennent.
 */
export const PHASE_HUES = ['9', '1', '6', '7', '2'];
export function phaseHue(index: number | null): string | null {
  return index === null || index < 0 ? null : PHASE_HUES[index % PHASE_HUES.length];
}

/** Reprise R1 : une étape sans acteur parce qu'elle est automatique ; jamais compté comme un acteur. */
export const AUTOMATIC_LABEL = 'Traitement automatique';

/**
 * Case Acteurs (R1, décision de Colbert) : les acteurs, puis « Traitement automatique » quand la colonne l'est (une phase
 * mixte a les deux) ; vide (« — ») seulement si rien n'est renseigné.
 */
export function whoCell(items: StepItem[], automatic: boolean | undefined): { actors: StepItem[]; automatic: boolean; empty: boolean } {
  return { actors: items, automatic: !!automatic, empty: items.length === 0 && !automatic };
}
