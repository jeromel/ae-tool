/**
 * EV-05 R2 (maquette de Camille, note-ecrans-ev05 §0) : la correction à la main dans le tableau de l'import d'un dessin.
 * Fonctions pures, testées hors navigateur.
 */

export type DrawioAction = 'lier' | 'créer' | 'dessin';

/** Ce qu'il faut de chaque ligne pour savoir si elle reste à décider. */
export interface DrawioRow {
  key: string;
  kind: 'objet' | 'relation';
  label: string;
  proposal: DrawioAction;
  candidates: { id: string }[];
  sourceKey?: string | null;
  targetKey?: string | null;
}

export interface DrawioChoice {
  action: DrawioAction;
  targetId: string | null;
  typeKey: string | null;
  /** Objet choisi par la recherche, hors des candidats de l'analyse : on en garde le nom et le type pour l'afficher. */
  picked?: { name: string; typeLabel: string } | null;
  /** La forme désigne aussi un autre objet, non relié (« Bus + ETL »). */
  alsoOther?: boolean;
  /** R4 : retenir le libellé de la forme comme autre nom de l'objet relié. */
  keepAlias?: boolean;
}

/** Nom comparé sans casse, accents ni ponctuation (comme Text.Key côté serveur). */
export function nameKey(s: string | null | undefined): string {
  return (s ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[^\p{L}\p{N}]+/gu, ' ').trim();
}

/**
 * R4 (ratifié par le PO le 03/12) : « Retenir comme autre nom » est cochée d'office quand le libellé ressemble à un nom :
 * pas de parenthèse, pas de « à confirmer », quatre mots au plus, pas de « + ».
 */
export function looksLikeName(label: string): boolean {
  const l = label.replace(/\s+/g, ' ').trim();
  if (!l || /[()+]/.test(l) || ` ${nameKey(l)} `.includes(' a confirmer ')) return false;
  return l.split(' ').length <= 4;
}

/** R4 : la case n'apparaît pas quand le libellé est déjà le nom (ou un autre nom) de l'objet. */
export function aliasable(label: string, objectName: string | null | undefined): boolean {
  return nameKey(label).length > 0 && !!objectName && nameKey(label) !== nameKey(objectName);
}

/** Une ligne qui ne peut pas s'appliquer telle quelle : lien sans objet, création sans type, homonymes non départagés. */
export function incomplete(row: DrawioRow, c: DrawioChoice, explicit: boolean): boolean {
  return (c.action === 'lier' && !c.targetId) || (c.action === 'créer' && !c.typeKey) || (c.action === 'dessin' && row.candidates.length > 1 && !explicit);
}

/**
 * « À décider » (§0.4) : les lignes incomplètes, et les formes nommées que l'analyse laisse en dessin, tant que
 * l'utilisateur n'a rien choisi pour elles. Une forme sans libellé (trait, cadre) n'a rien à relier : elle n'y est pas.
 */
export function undecided(row: DrawioRow, c: DrawioChoice, explicit: boolean): boolean {
  if (incomplete(row, c, explicit)) return true;
  return !explicit && row.kind === 'objet' && row.label.trim().length > 0 && row.proposal === 'dessin';
}

/** Z2 : le filtre d'une ligne. Une ligne est dans un seul : à décider, liée, à créer, ou dessin (une partition). */
export function bucket(row: DrawioRow, c: DrawioChoice, explicit: boolean): 'decider' | DrawioAction {
  return undecided(row, c, explicit) ? 'decider' : c.action;
}

/**
 * Le libellé annonce-t-il deux objets ? « Bus + ETL », « CRM / Portail », « Paie et RH » : la case « désigne aussi un
 * autre objet » est alors cochée d'office (§0.2), et reste décochable.
 */
export function designatesTwo(label: string): boolean {
  const l = label.replace(/\s+/g, ' ').trim();
  return /\S ?[+\/] ?\S/.test(l) || /\S et \S/i.test(l);
}

/** Une flèche dont une extrémité vient d'être reliée à la main : l'analyse ne l'a pas vue, elle sera reprise au réimport (§0.5). */
export const RELINKED_LATER = 'Relié après l\'import : les flèches seront reprises au prochain import de ce fichier.';

export function relinkedByHand(row: DrawioRow, choiceOf: (key: string) => DrawioChoice | undefined, proposalOf: (key: string) => DrawioAction | undefined): boolean {
  if (row.kind !== 'relation') return false;
  return [row.sourceKey, row.targetKey].some((k) => {
    if (!k) return false;
    const c = choiceOf(k);
    return !!c && c.action === 'lier' && proposalOf(k) !== 'lier';
  });
}

/** Le pied de la liste de résultats : « 8 premiers résultats sur 23 : précisez la recherche. » (§1). */
export function resultsFoot(shown: number, total: number): string {
  return total > shown ? `${shown} premiers résultats sur ${total} : précisez la recherche.` : '';
}

/** Le bilan sous le tableau (§0.6). */
export function summary(links: number, byHand: number, creations: number, drawing: number, half: number, open = 0, aliases = 0): string {
  const parts = [`${links} lien${links > 1 ? 's' : ''}${byHand > 0 ? ` dont ${byHand} choisi${byHand > 1 ? 's' : ''} par vous` : ''}`,
    `${creations} création${creations > 1 ? 's' : ''}`, `${drawing} forme${drawing > 1 ? 's' : ''} gardée${drawing > 1 ? 's' : ''} comme dessin`];
  let text = parts.join(', ');
  if (half > 0) text += ` · ${half} forme${half > 1 ? 's' : ''} ne désigne${half > 1 ? 'nt' : ''} qu'à moitié`;
  // Z1 : « Importer » reste permis ; ce qui n'est pas décidé reste du dessin, et le bilan le dit (R5 : rien créé sans choix).
  if (open > 0) text += ` · ${open} forme${open > 1 ? 's' : ''} non décidée${open > 1 ? 's' : ''} resteront du dessin`;
  // R4 (ratifié par le PO) : les autres noms retenus sont comptés en dernier, suivis de « voir » qui les montre pour décocher.
  if (aliases > 0) text += ` · ${aliases} autre${aliases > 1 ? 's' : ''} nom${aliases > 1 ? 's' : ''} retenu${aliases > 1 ? 's' : ''}, parti${aliases > 1 ? 'ront' : 'ra'} vers Archi à l'export`;
  return text;
}
