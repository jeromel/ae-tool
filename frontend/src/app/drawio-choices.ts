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
  /** R3 : par rapport à l'import précédent de la page (« nouveau », « modifié », « inchangé ») ; absent au premier import. */
  change?: string | null;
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
  // R3 c : au réimport, une forme inchangée a déjà été décidée ; seuls le nouveau et le modifié sont redemandés.
  if (row.change === 'inchangé') return false;
  return !explicit && row.kind === 'objet' && row.label.trim().length > 0 && row.proposal === 'dessin';
}

/** R3 c : le filtre « Nouveau ou modifié » (hors partition : une ligne y est aussi dans son filtre ordinaire). */
export function isNewOrChanged(row: DrawioRow): boolean {
  return row.change === 'nouveau' || row.change === 'modifié';
}

/** R3 (Camille §2) : la question « Même dessin ? » d'une page, telle que l'analyse la rend. */
export interface DrawioVersion {
  pageId: string; pageName: string; viewId: string; viewName: string;
  previousFile: string; previousDate: string | null; kept: number; total: number; suggested: boolean; same: boolean;
}

/** L'indice qui fonde le choix prérempli, toujours affiché : une forme renommée ne compte pas comme reprise (Haussman §4). */
export function keptPhrase(kept: number, total: number): string {
  return `${kept} élément${kept > 1 ? 's' : ''} sur ${total} (formes et flèches) ${kept > 1 ? 'sont repris tels quels' : 'est repris tel quel'} de la version importée.`;
}

/** Une seule question pour plusieurs pages ressemblant au même autre fichier (Camille §2). */
export function versionGroups(versions: DrawioVersion[]): { file: string; pages: DrawioVersion[] }[] {
  const groups = new Map<string, DrawioVersion[]>();
  for (const v of versions) groups.set(v.previousFile, [...(groups.get(v.previousFile) ?? []), v]);
  return [...groups].map(([file, pages]) => ({ file, pages }));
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

/** Ligne de flèche telle que l'analyse la rend : ce qu'il faut pour savoir si elle a changé. */
export interface ArrowRow extends DrawioRow {
  targetId: string | null;
  reason: string;
  candidates: { id: string; name?: string }[];
}

/**
 * R2 relations (note-ecrans-ev05 §0.5) : l'analyse rejouée avec les choix en cours rend des flèches recalculées. On ne
 * remplace que les flèches (les formes gardent l'état que l'utilisateur voit), et l'on dit lesquelles ont changé, pour
 * le liseré bref.
 */
export function mergeRelations<T extends ArrowRow>(current: T[], fresh: T[]): { items: T[]; changed: string[] } {
  const byKey = new Map(fresh.filter((r) => r.kind === 'relation').map((r) => [r.key, r]));
  const changed: string[] = [];
  const items = current.map((r) => {
    const f = r.kind === 'relation' ? byKey.get(r.key) : undefined;
    if (!f) return r;
    // La raison compte aussi : « une extrémité reste du dessin » devient faux dès que les deux sont reliées.
    const same = f.proposal === r.proposal && f.targetId === r.targetId && f.reason === r.reason
      && f.candidates.map((c) => c.id).join() === r.candidates.map((c) => c.id).join();
    if (!same) changed.push(r.key);
    return same ? r : f;
  });
  return { items, changed };
}

/** Ce que dit une flèche recalculée : « Lier → « échange factures » (relation existante) », ou « Créer la relation ». */
export function recomputed(row: ArrowRow): string {
  if (row.proposal === 'lier') {
    const name = row.candidates.find((c) => c.id === row.targetId)?.name;
    return name ? `Lier → « ${name} » (relation existante)` : 'Lier à une relation existante';
  }
  if (row.proposal === 'créer') return 'Créer la relation';
  // Une flèche ordinaire n'est jamais créée d'office : l'utilisateur peut en faire une relation (« Créer »).
  return row.reason === ENDS_DRAWN ? 'Reste un trait du dessin : une extrémité n\'est pas reliée' : 'Extrémités reliées : « Créer » en fait une relation';
}

/** La raison du serveur pour une flèche dont une extrémité n'est pas reliée (DrawioImporter). */
export const ENDS_DRAWN = 'une extrémité reste du dessin';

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
  // Les autres noms passent avant les formes non décidées (nit de Camille, R1-R4) : « voir » suit leur phrase.
  if (aliases > 0) text += ` · ${aliasPhrase(aliases)}`;
  if (open > 0) text += ` · ${openPhrase(open)}`;
  return text;
}

/** R4 (ratifié par le PO) : « 2 autres noms retenus, partiront vers Archi à l'export », suivi de « voir ». */
export function aliasPhrase(n: number): string {
  return `${n} autre${n > 1 ? 's' : ''} nom${n > 1 ? 's' : ''} retenu${n > 1 ? 's' : ''}, parti${n > 1 ? 'ront' : 'ra'} vers Archi à l'export`;
}

/** Z1 : « Importer » reste permis ; ce qui n'est pas décidé reste du dessin, et le bilan le dit (R5 : rien créé sans choix). */
export function openPhrase(n: number): string {
  return `${n} forme${n > 1 ? 's' : ''} non décidée${n > 1 ? 's' : ''} resteront du dessin`;
}
