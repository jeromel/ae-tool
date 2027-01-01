// La page d'un projet (031b, maquette de Camille) : tout ce qui se calcule sans navigateur. Placement de P4, signes,
// regroupement, tri de P5, regroupement de P6, frise de P3. Module sans dépendance : il se teste seul sous node --test.

export type Mark = 'ajouté' | 'modifié' | 'retiré' | null;

export interface SheetItem {
  id: string; kind: 'objet' | 'relation'; name: string; typeKey: string; layer: string; mark: Mark; touched: boolean;
  sourceId?: string | null; targetId?: string | null; zone?: string | null; band?: string | null;
  /** Sans marque à ce jalon, le jalon qui l'a marqué plus tôt (calculé au serveur, 0.23.1). */
  since?: string | null;
}
export interface SheetState { stepId: string; stepName: string; items: SheetItem[]; changesByLayer: Record<string, number>; issues: unknown[] }
export interface SheetMilestone { scenarioId: string; scenarioName: string; stepId: string; stepName: string; status?: string | null; date: string | null; afterLabel: string | null }
export interface SheetScenario {
  id: string; name: string; status: string; description?: string | null; motif?: string | null; role?: string | null;
  until?: { scenarioName: string; stepName?: string | null; date?: string | null } | null; startLabel?: string | null; touchedNames: string[]; verdict?: string;
}
export interface SheetChange { typeLabel?: string | null; concept?: string | null; changeId: string; sign: string; action: string; element: string; stepId: string; stepName: string; scenarioName: string; elementId?: string | null; what?: string | null; common?: boolean }
export interface SheetPoint { code: string; stepId: string; message: string; ids: string[]; subject?: string | null; count?: number | null }
export interface SheetPage {
  project: { id: string; name: string; code?: string | null; status?: string | null; documentation?: string | null; retained: string };
  scenarios: SheetScenario[]; milestones: SheetMilestone[]; dateIssues: { message: string }[];
  changes: SheetChange[]; attention: SheetPoint[]; states: SheetState[];
}

export const STATIC_EXPORT_LABEL = 'Exporter en lecture seule (ZIP)';
export const STATIC_EXPORT_HELP = 'ZIP de consultation statique du projet et du périmètre calculé, sans modification hors ligne ni retour terrain.';

/** Les trois bandes de P4, de haut en bas (031 §5). */
export const BANDS = [
  { key: 'metier', label: 'Métier' },
  { key: 'applications', label: 'Applications et données' },
  { key: 'infrastructure', label: 'Infrastructure' },
] as const;
export type BandKey = (typeof BANDS)[number]['key'];

export const ZONE_OURS = 'notre SI';
export const ZONE_UNKNOWN = '';

/** Le libellé d'une zone : « Notre SI », « Origine inconnue », « Hébergement de Novadesk »… */
export function zoneLabel(zone: string): string {
  if (zone === ZONE_UNKNOWN) return 'Origine inconnue';
  return zone.charAt(0).toUpperCase() + zone.slice(1);
}

/**
 * Les colonnes de la bande « Applications et données », de gauche à droite (0.23.1, S1) : notre SI, l'origine inconnue
 * s'il y en a, puis une colonne par hébergeur, dans l'ordre des noms. La frontière se lit entre elles.
 */
export function zoneColumns(zones: Iterable<string>): string[] {
  const set = new Set(zones);
  const hosts = [...set].filter((z) => z !== ZONE_OURS && z !== ZONE_UNKNOWN).sort((a, b) => a.localeCompare(b, 'fr'));
  return [ZONE_OURS, ...(set.has(ZONE_UNKNOWN) ? [ZONE_UNKNOWN] : []), ...hosts];
}

/** Au-delà, une bande regroupe ses flux sous leur application (maquette §4). */
export const GROUP_ABOVE = 25;

export const BOX_W = 150, BOX_H = 40, GAP_X = 22, GAP_Y = 16, LABEL_W = 110, BAND_PAD = 30, PER_ROW = 2;

/** « S2 · SMTPS sur… » → « S2 » ; « J1 · mise en service » → « J1 ». Sans « · », le nom entier. */
export function shortCode(name: string): string {
  const i = name.indexOf(' · ');
  return i > 0 ? name.slice(0, i) : name;
}

/** « J1 · mise en service » → « mise en service ». */
export function shortLabel(name: string): string {
  const i = name.indexOf(' · ');
  return i > 0 ? name.slice(i + 3) : name;
}

export function frDay(iso: string | null | undefined): string {
  if (!iso) return 'sans date';
  const [y, m, d] = iso.split('-');
  return `${d}/${m}/${y}`;
}

/** Les jalons rangés par date (maquette §3) ; un jalon sans date garde sa place après les datés. */
export function byDate(ms: SheetMilestone[]): SheetMilestone[] {
  return ms.map((m, i) => ({ m, i })).sort((a, b) => {
    if (a.m.date && b.m.date) return a.m.date < b.m.date ? -1 : a.m.date > b.m.date ? 1 : a.i - b.i;
    if (a.m.date) return -1;
    if (b.m.date) return 1;
    return a.i - b.i;
  }).map((x) => x.m);
}

// ------------------------------------------------------------------ P4 : placement

export interface Box { id: string; band: BandKey; x: number; y: number; ghost: boolean }
export interface Layout {
  boxes: Map<string, Box>;
  /** Hauteur de chaque bande, la même quel que soit le jalon. */
  heights: Record<BandKey, number>;
  width: number;
  /** Les frontières de zone dans « Applications et données » : abscisse et libellé de chaque colonne. */
  zones: { x: number; label: string; key: string }[];
  /** Les objets d'infrastructure, dessinés aussi en pointillé dans la bande des applications quand l'infrastructure n'est pas cochée. */
  ghosts: Map<string, Box>;
  /** L'ordonnée, dans la bande des applications, des rangées des données ; null s'il n'y en a pas. */
  dataTop: number | null;
}

function objects(states: SheetState[]): SheetItem[] {
  const seen = new Map<string, SheetItem>();
  for (const st of states) for (const it of st.items) if (it.kind === 'objet' && it.band && !seen.has(it.id)) seen.set(it.id, it);
  return [...seen.values()];
}

function order(a: SheetItem, b: SheetItem): number {
  if (a.touched !== b.touched) return a.touched ? -1 : 1;
  return a.name.localeCompare(b.name, 'fr');
}

/**
 * Les positions se calculent une fois, sur l'union des jalons, puis ne bougent plus (maquette §4) : d'un jalon à l'autre,
 * seuls les signes changent ; cocher une couche fait glisser les bandes, sans réorganiser les objets.
 */
export function layout(states: SheetState[]): Layout {
  const items = objects(states);
  const boxes = new Map<string, Box>();
  const heights = { metier: 0, applications: 0, infrastructure: 0 } as Record<BandKey, number>;
  const zones: { x: number; label: string; key: string }[] = [];
  let width = LABEL_W;
  let dataTop: number | null = null;
  const place = (list: SheetItem[], band: BandKey, x0: number, per: number) => {
    list.forEach((it, i) => boxes.set(it.id, { id: it.id, band, x: x0 + (i % per) * (BOX_W + GAP_X), y: BAND_PAD + Math.floor(i / per) * (BOX_H + GAP_Y), ghost: false }));
    return Math.max(1, Math.ceil(list.length / per));
  };
  for (const band of BANDS) {
    const list = items.filter((i) => i.band === band.key).sort(order);
    let rows = 1;
    if (band.key === 'applications') {
      // Les applications par zone, de gauche à droite (la frontière se lit entre les colonnes) ; « sans origine connue »
      // n'a de colonne que si une application y tombe. Les autres objets de la bande (les données) vont sur des rangées
      // dessous, sur toute la largeur.
      const apps = list.filter((i) => i.zone !== null && i.zone !== undefined);
      const others = list.filter((i) => i.zone === null || i.zone === undefined);
      let x0 = LABEL_W;
      for (const zone of zoneColumns(apps.map((i) => i.zone ?? ZONE_UNKNOWN))) {
        const inZone = apps.filter((i) => (i.zone ?? ZONE_UNKNOWN) === zone);
        const per = inZone.length > 4 ? PER_ROW : 1;
        zones.push({ x: x0, label: zoneLabel(zone), key: zone });
        rows = Math.max(rows, place(inZone, 'applications', x0, per));
        x0 += per * (BOX_W + GAP_X) + GAP_X;
      }
      const across = Math.max(1, Math.floor((x0 - LABEL_W) / (BOX_W + GAP_X)));
      if (others.length) {
        const top = BAND_PAD + rows * (BOX_H + GAP_Y);
        others.forEach((it, i) => boxes.set(it.id, { id: it.id, band: 'applications', x: LABEL_W + (i % across) * (BOX_W + GAP_X), y: top + Math.floor(i / across) * (BOX_H + GAP_Y), ghost: false }));
        dataTop = top;
        rows += Math.ceil(others.length / across);
      }
      width = Math.max(width, x0);
    } else {
      const across = Math.max(PER_ROW, Math.ceil(list.length / 2));
      rows = place(list, band.key, LABEL_W, Math.min(across, 6));
      width = Math.max(width, LABEL_W + Math.min(list.length, 6) * (BOX_W + GAP_X));
    }
    heights[band.key] = BAND_PAD + rows * (BOX_H + GAP_Y);
  }
  // Une colonne de liaison, à droite de la bande des applications : l'objet d'infrastructure qui relie deux objets
  // visibles s'y dessine en pointillé quand sa couche n'est pas cochée (031 §5).
  const ghosts = new Map<string, Box>();
  const infra = items.filter((i) => i.band === 'infrastructure').sort(order);
  const ghostX = width;
  infra.forEach((it, i) => ghosts.set(it.id, { id: it.id, band: 'applications', x: ghostX, y: BAND_PAD + i * (BOX_H + GAP_Y), ghost: true }));
  if (infra.length) {
    width += BOX_W + GAP_X;
    heights.applications = Math.max(heights.applications, BAND_PAD + infra.length * (BOX_H + GAP_Y));
  }
  return { boxes, heights, width, zones, ghosts, dataTop };
}

/** L'ordonnée de chaque bande cochée : les bandes non cochées disparaissent, les autres glissent. */
export function bandOffsets(checked: ReadonlySet<string>, heights: Record<BandKey, number>): Partial<Record<BandKey, number>> {
  const out: Partial<Record<BandKey, number>> = {};
  let y = 0;
  for (const b of BANDS) if (checked.has(b.key)) { out[b.key] = y; y += heights[b.key]; }
  return out;
}

/** La position d'un objet à l'écran, selon les bandes cochées ; null s'il n'est pas dessiné. Un objet de liaison : sa position pointillée. */
export function position(id: string, lay: Layout, offsets: Partial<Record<BandKey, number>>, linking: ReadonlySet<string>): Box | null {
  const box = lay.boxes.get(id);
  if (!box) return null;
  const y0 = offsets[box.band];
  if (y0 !== undefined) return { ...box, y: box.y + y0 };
  const ghost = lay.ghosts.get(id);
  const ya = offsets.applications;
  if (ghost && linking.has(id) && ya !== undefined) return { ...ghost, y: ghost.y + ya };
  return null;
}

// ------------------------------------------------------------------ P4 : signes et tons

export type Tone = 'added' | 'modified' | 'removed' | 'earlier' | 'project' | 'neighbour';
export interface Look { tone: Tone; sign: string; since: string | null }

const SIGNS: Record<string, string> = { 'ajouté': '+', 'modifié': '~', 'retiré': '−' };

/**
 * Le ton d'un élément au jalon <index> (maquette §4, la grammaire). Le serveur donne la marque du jalon (ce que CE jalon
 * change) et, sinon, le jalon qui l'a marqué plus tôt : noir, avec son code. Le gris est réservé à ce que le projet ne
 * touche pas. L'interface ne compare pas deux états (contrôle de Colbert, 031 Précisions point 8).
 */
export function look(states: SheetState[], index: number, id: string): Look {
  const here = states[index]?.items.find((i) => i.id === id);
  const mark = here?.mark ?? null;
  if (mark) return { tone: mark === 'ajouté' ? 'added' : mark === 'modifié' ? 'modified' : 'removed', sign: SIGNS[mark], since: null };
  if (here?.since) return { tone: 'earlier', sign: '', since: shortCode(here.since) };
  return { tone: here?.touched ? 'project' : 'neighbour', sign: '', since: null };
}

/** Le nombre de changements d'une couche à ce jalon, pour sa case à cocher : « Infrastructure (1) » (calculé au serveur). */
export function layerCount(state: SheetState | undefined, band: string): number {
  return state?.changesByLayer?.[band] ?? 0;
}

/** Les objets du projet par bande (touchés) : au-delà de GROUP_ABOVE, la bande regroupe ses flux sous leur application. */
export function groupedBands(state: SheetState | undefined): Set<string> {
  const out = new Set<string>();
  if (!state) return out;
  for (const b of BANDS) if (state.items.filter((i) => i.kind === 'objet' && i.band === b.key && i.touched).length > GROUP_ABOVE) out.add(b.key);
  return out;
}

/**
 * Regroupement (maquette §4) : « Centre de services IT · + 5 flux ». Le nombre de flux changés de chaque application, et
 * son signe : « ~ » si elle porte des changements sans être elle-même ajoutée ou retirée.
 */
export function flowSummary(state: SheetState, flowTypes: ReadonlySet<string>): Map<string, { changed: number; sign: string }> {
  const out = new Map<string, { changed: number; sign: string }>();
  const byId = new Map(state.items.map((i) => [i.id, i]));
  for (const f of state.items) {
    if (f.kind !== 'relation' || !flowTypes.has(f.typeKey) || !f.mark) continue;
    for (const end of [f.sourceId, f.targetId]) {
      if (!end || !byId.has(end)) continue;
      const cur = out.get(end) ?? { changed: 0, sign: '' };
      cur.changed++;
      out.set(end, cur);
    }
  }
  for (const [id, v] of out) {
    const own = byId.get(id)?.mark;
    v.sign = own === 'ajouté' ? '+' : own === 'retiré' ? '−' : '~';
  }
  return out;
}

/**
 * Les objets d'une couche non cochée qui relient deux éléments visibles (031 §5, « objet de liaison ») : le chemin par
 * lequel passent des flux dessinés. Ils se dessinent en pointillé, avec leur signe.
 */
export function linkingObjects(state: SheetState, checked: ReadonlySet<string>): Set<string> {
  const byId = new Map(state.items.map((i) => [i.id, i]));
  const visible = (id: string | null | undefined): boolean => {
    const it = id ? byId.get(id) : undefined;
    if (!it) return false;
    if (it.kind === 'objet') return !!it.band && checked.has(it.band);
    return visible(it.sourceId) && visible(it.targetId);
  };
  const out = new Set<string>();
  for (const r of state.items) {
    if (r.kind !== 'relation') continue;
    for (const [end, other] of [[r.targetId, r.sourceId], [r.sourceId, r.targetId]] as const) {
      const o = end ? byId.get(end) : undefined;
      if (o?.kind === 'objet' && o.band && !checked.has(o.band) && visible(other)) out.add(o.id);
    }
  }
  return out;
}

// ------------------------------------------------------------------ P5

const ACTION_ORDER: Record<string, number> = { 'ajout': 0, 'modification': 1, 'remplacement': 1, 'retrait': 2 };
export const ACTION_WORD: Record<string, string> = { 'ajout': 'créer', 'modification': 'modifier', 'remplacement': 'remplacer', 'retrait': 'retirer' };

export interface ChangeRow extends SheetChange { milestone: string; scenario: string; word: string }

/** Triée par jalon (dans l'ordre des dates), puis par action : créer, modifier, retirer. Le jalon s'écrit en entier sur sa première ligne. */
export function changeRows(changes: SheetChange[], milestones: SheetMilestone[]): ChangeRow[] {
  const rank = new Map(byDate(milestones).map((m, i) => [m.stepId, i]));
  const sorted = changes.map((c, i) => ({ c, i })).sort((a, b) =>
    (rank.get(a.c.stepId) ?? 99) - (rank.get(b.c.stepId) ?? 99)
    || (ACTION_ORDER[a.c.action] ?? 1) - (ACTION_ORDER[b.c.action] ?? 1)
    || a.i - b.i).map((x) => x.c);
  let last = '';
  return sorted.map((c) => {
    const first = c.stepId !== last;
    last = c.stepId;
    return { ...c, milestone: first ? c.stepName : shortCode(c.stepName), scenario: c.common ? 'commun' : shortCode(c.scenarioName), word: ACTION_WORD[c.action] ?? c.action };
  });
}

/** « Copier » (maquette §5) : le tableau en texte tabulé, pour un compte rendu. */
export function changesTsv(rows: ChangeRow[]): string {
  const clean = (s: string) => s.replace(/[\t\r\n]+/g, ' ');
  return ['Jalon\tAction\tType\tÉlément\tScénario', ...rows.map((r) => [r.milestone, `${r.sign} ${r.word}`, r.typeLabel || "Type inconnu", r.element, r.scenario].map(clean).join('\t'))].join('\n');
}

// ------------------------------------------------------------------ P6

export interface PointLine { code: string; text: string; steps: string; anomaly: boolean }
export interface PointGroups { anomalies: PointLine[]; borders: PointLine[]; personal: PointLine[]; checked: string[] }

const ANOMALIES = new Set(['A5', 'E1', 'E2', 'E3']);
const BORDERS = new Set(['A1', 'A2', 'A3']);
const PERSONAL = new Set(['A4', 'sans-donnee']);

/** Ce qui a été calculé et n'a rien donné : « Vérifié, sans point » (maquette §6). */
export const CHECKED_WORDS: Record<string, string> = {
  A1: 'aucun flux ne passe par un chemin du projet',
  A2: "aucun flux ne traverse internet sans chemin",
  A3: 'aucun chemin ne reste sans flux',
  A4: 'aucun flux ne porte de donnée personnelle',
  A5: 'aucun objet retiré ne sert encore',
  E1: 'toutes les données portées ont un maître',
  E2: 'toutes les applications touchées ont une échéance de socle connue',
  E3: "aucune application touchée exposée à internet sans accès privé décidé",
};

/**
 * P6 (maquette §6) : les anomalies en tête, avec ⚠ ; puis les frontières ; puis les données personnelles. Un même constat à
 * plusieurs jalons tient en une ligne ; les nombres sont par jalon (« 4 flux à J1, 3 à J2 »). Les applications sans
 * échéance de socle tiennent en une seule ligne (Haussman, 031b).
 */
export function pointGroups(points: SheetPoint[], milestones: SheetMilestone[]): PointGroups {
  const ordered = byDate(milestones);
  const code = new Map(ordered.map((m) => [m.stepId, shortCode(m.stepName)]));
  const rank = new Map(ordered.map((m, i) => [m.stepId, i]));
  const steps = (ids: string[]) => [...new Set(ids)].sort((a, b) => (rank.get(a) ?? 99) - (rank.get(b) ?? 99)).map((s) => code.get(s) ?? s);
  const lines: PointLine[] = [];

  // A1 : un chemin, ses nombres par jalon.
  const paths = new Map<string, { step: string; count: number }[]>();
  for (const p of points.filter((p) => p.code === 'A1')) {
    const k = p.subject ?? p.message;
    paths.set(k, [...(paths.get(k) ?? []), { step: p.stepId, count: p.count ?? 0 }]);
  }
  for (const [path, list] of paths) {
    const sorted = list.sort((a, b) => (rank.get(a.step) ?? 99) - (rank.get(b.step) ?? 99));
    lines.push({ code: 'A1', anomaly: false, steps: steps(sorted.map((x) => x.step)).join(', '),
      text: `${path} : ${sorted.map((x) => `${x.count} flux à ${code.get(x.step) ?? x.step}`).join(', ')}.` });
  }
  // E2 : une seule ligne, les applications nommées.
  const e2 = points.filter((p) => p.code === 'E2');
  if (e2.length) {
    const names = [...new Set(e2.map((p) => p.subject ?? p.message))].sort((a, b) => a.localeCompare(b, 'fr'));
    lines.push({ code: 'E2', anomaly: true, steps: steps(e2.map((p) => p.stepId)).join(', '),
      text: `${names.length} application${names.length > 1 ? 's' : ''} sans échéance de socle connue : ${names.join(', ')}.` });
  }
  // Les autres : un même message, une ligne, avec ses jalons.
  const rest = new Map<string, { code: string; steps: string[] }>();
  for (const p of points.filter((p) => p.code !== 'A1' && p.code !== 'E2')) {
    const k = `${p.code}\u0000${p.message}`;
    rest.set(k, { code: p.code, steps: [...(rest.get(k)?.steps ?? []), p.stepId] });
  }
  for (const [k, v] of rest) lines.push({ code: v.code, anomaly: ANOMALIES.has(v.code), steps: steps(v.steps).join(', '), text: k.split('\u0000')[1] });

  const seen = new Set(points.map((p) => p.code));
  return {
    anomalies: lines.filter((l) => ANOMALIES.has(l.code)),
    borders: lines.filter((l) => BORDERS.has(l.code)),
    personal: lines.filter((l) => PERSONAL.has(l.code)),
    checked: Object.keys(CHECKED_WORDS).filter((c) => !seen.has(c)).map((c) => CHECKED_WORDS[c]),
  };
}

export type SheetAnalysis = Pick<SheetPage, 'scenarios' | 'milestones' | 'changes' | 'attention'>;
export interface SheetNotices {
  timeline: string | null;
  impacts: string | null;
  changes: string | null;
  attention: string | null;
}

export function sheetNotices(page: SheetAnalysis | null): SheetNotices {
  if (!page) return { timeline: null, impacts: null, changes: null, attention: null };
  const retained = page.scenarios.some((s) => s.status === 'Retenu');
  const projected = page.milestones.length > 0;
  const dated = page.milestones.some((m) => !!m.date);
  return {
    timeline: !retained ? 'Trajectoire non calculée : aucun scénario n’est retenu.'
      : !projected ? 'Trajectoire non calculée : les scénarios retenus n’ont aucune étape projetée.'
      : !dated ? 'Aucun jalon daté dans les étapes projetées. La frise apparaîtra après la saisie d’au moins une date.' : null,
    impacts: !retained ? 'Impacts non calculés : aucun scénario n’est retenu.'
      : !projected ? 'Impacts non calculés : les scénarios retenus n’ont aucune étape projetée.' : null,
    changes: !retained ? 'Changements non calculés : aucun scénario n’est retenu.'
      : !projected ? 'Changements non calculés : les scénarios retenus n’ont aucune étape projetée.'
      : page.changes.length === 0 ? 'Aucun changement saisi dans les étapes projetées des scénarios retenus.' : null,
    attention: !retained ? 'Points d’attention non calculés pour ce scénario tant qu’aucun scénario n’est retenu.'
      : !projected ? 'Points d’attention non calculés : les scénarios retenus n’ont aucune étape projetée.' : null,
  };
}

export function calculatedPointGroups(page: SheetAnalysis | null): PointGroups | null {
  if (!page || sheetNotices(page).attention) return null;
  return pointGroups(page.attention, page.milestones);
}

// ------------------------------------------------------------------ P3 : la frise

export interface Timeline {
  start: string; end: string; width: number;
  months: { x: number; label: string }[];
  milestones: { x: number; code: string; label: string; date: string | null; after: string | null; stepId: string }[];
  bars: { from: number; to: number; code: string; verdict: string; arrow: boolean }[];
}

function monthIndex(iso: string): number { const [y, m] = iso.split('-').map(Number); return y * 12 + (m - 1); }
function dayFraction(iso: string): number { return (Number(iso.split('-')[2]) - 1) / 31; }
const MONTHS = ['janv.', 'févr.', 'mars', 'avr.', 'mai', 'juin', 'juil.', 'août', 'sept.', 'oct.', 'nov.', 'déc.'];

/**
 * La frise de P3 : une échelle en mois ; un losange par jalon, rangé par date ; une barre par scénario retenu, de son
 * premier jalon au premier jalon de la variante qui lui succède, en flèche pour le scénario cible. Un écarté n'a pas de barre.
 */
export function timeline(milestones: SheetMilestone[], scenarios: SheetScenario[], width: number): Timeline | null {
  const dated = byDate(milestones).filter((m) => m.date);
  if (!dated.length) return null;
  const first = monthIndex(dated[0].date!) - 1;
  const last = monthIndex(dated[dated.length - 1].date!) + 3;
  const span = last - first;
  const x = (iso: string) => ((monthIndex(iso) - first + dayFraction(iso)) / span) * width;
  const months = [];
  for (let k = 0; k <= span; k++) {
    const mi = first + k;
    months.push({ x: (k / span) * width, label: `${MONTHS[mi % 12]}${mi % 12 === 0 ? ' ' + Math.floor(mi / 12) : ''}` });
  }
  const ms = byDate(milestones).map((m) => ({
    x: m.date ? x(m.date) : width, code: shortCode(m.stepName), label: shortLabel(m.stepName), date: m.date, after: m.afterLabel, stepId: m.stepId,
  }));
  const bars = [];
  for (const s of scenarios.filter((s) => s.role)) {
    const own = byDate(milestones).filter((m) => m.scenarioId === s.id && m.date);
    if (!own.length) continue;
    const from = x(own[0].date!);
    const untilDate = s.until?.date ?? null;
    const arrow = s.role === 'cible' || !untilDate;
    bars.push({ from, to: arrow ? width : x(untilDate!), code: shortCode(s.name), verdict: verdict(s), arrow });
  }
  return { start: dated[0].date!, end: dated[dated.length - 1].date!, width, months, milestones: ms, bars };
}

/**
 * Le mot du verdict (maquette §3), tel que le serveur le donne : « retenu provisoire », « retenu, cible déduite, à
 * confirmer » (arbitrage du 12/12), « écarté ». Sans lui (page plus ancienne), il se reconstruit.
 */
export function verdict(s: SheetScenario): string {
  if (s.verdict) return s.verdict;
  if (s.role) return s.role === 'cible' ? 'retenu, cible déduite, à confirmer' : `retenu ${s.role}`;
  return s.status === 'Écarté' ? 'écarté' : s.status.toLowerCase();
}

// ------------------------------------------------------------------ P4 : la scène d'un jalon

export interface SceneBox { id: string; x: number; y: number; w: number; h: number; name: string; label: string; tone: Tone; sign: string; ghost: boolean; since: string | null; note: string | null }
export interface SceneEdge { id: string; x1: number; y1: number; x2: number; y2: number; tone: Tone; sign: string; name: string; kind: 'flow' | 'via' | 'link'; ghost: boolean }
export interface Scene {
  width: number; height: number;
  bands: { key: BandKey; label: string; y: number; h: number }[];
  zones: { x: number; y: number; h: number; label: string }[];
  /** Les rangées des données sous les zones : ordonnée de leur libellé, ou null. */
  dataY: number | null;
  boxes: SceneBox[]; edges: SceneEdge[];
  /** Les couches non cochées et leur nombre de changements : « Non imprimé : Métier (0) ». */
  hidden: { label: string; count: number }[];
}

const MAX_LABEL = 24;
export function clip(name: string, max = MAX_LABEL): string {
  return name.length <= max ? name : name.slice(0, max - 1).trimEnd() + '…';
}

/** Le point où le segment du centre de <b> vers (tx, ty) sort de la boîte. */
function exit(b: { x: number; y: number; w: number; h: number }, tx: number, ty: number): [number, number] {
  const cx = b.x + b.w / 2, cy = b.y + b.h / 2, dx = tx - cx, dy = ty - cy;
  if (dx === 0 && dy === 0) return [cx, cy];
  const k = Math.min(dx ? (b.w / 2) / Math.abs(dx) : Infinity, dy ? (b.h / 2) / Math.abs(dy) : Infinity);
  return [cx + dx * k, cy + dy * k];
}

/**
 * Ce que P4 dessine au jalon <index> avec les couches <checked> : une boîte par objet présent et placé, une flèche par
 * flux entre deux boîtes, un trait pour les autres relations, et le passage d'un flux par un chemin (relation vers
 * relation) en trait fin du milieu du flux au chemin. Au-delà de GROUP_ABOVE, les flux de la bande des applications se
 * résument sous leur application (« ~ 5 flux »).
 */
export function scene(states: SheetState[], index: number, checked: ReadonlySet<string>, flowTypes: ReadonlySet<string>,
                      lay: Layout = layout(states), notes: ReadonlyMap<string, string> = new Map()): Scene {
  const state = states[index];
  const offsets = bandOffsets(checked, lay.heights);
  const linking = state ? linkingObjects(state, checked) : new Set<string>();
  const grouped = groupedBands(state);
  const summary = grouped.has('applications') && state ? flowSummary(state, flowTypes) : new Map();
  const boxes: SceneBox[] = [];
  const byId = new Map<string, SceneBox>();
  for (const it of state?.items ?? []) {
    if (it.kind !== 'objet') continue;
    const p = position(it.id, lay, offsets, linking);
    if (!p) continue;
    const l = look(states, index, it.id);
    const s = summary.get(it.id);
    const box: SceneBox = {
      id: it.id, x: p.x, y: p.y, w: BOX_W, h: BOX_H, name: it.name, label: clip(it.name), ghost: p.ghost,
      tone: s && l.tone !== 'added' && l.tone !== 'removed' ? 'modified' : l.tone, sign: s && !l.sign ? s.sign : l.sign, since: l.since,
      note: s ? `${s.sign} ${s.changed} flux` : notes.get(it.id) ?? null,
    };
    boxes.push(box);
    byId.set(it.id, box);
  }
  const edges: SceneEdge[] = [];
  const mid = new Map<string, [number, number]>();
  const relations = (state?.items ?? []).filter((i) => i.kind === 'relation');
  // Les relations entre objets d'abord, puis celles qui visent une relation (le passage par le VPN).
  for (const pass of [0, 1]) {
    for (const r of relations) {
      const toRelation = !byId.has(r.sourceId ?? '') && mid.has(r.sourceId ?? '') || !byId.has(r.targetId ?? '') && mid.has(r.targetId ?? '');
      if ((pass === 1) !== toRelation) continue;
      const flow = flowTypes.has(r.typeKey);
      if (flow && summary.size) continue;
      const a = byId.get(r.sourceId ?? ''), b = byId.get(r.targetId ?? '');
      const pa = a ? null : mid.get(r.sourceId ?? ''), pb = b ? null : mid.get(r.targetId ?? '');
      if ((!a && !pa) || (!b && !pb)) continue;
      const ca: [number, number] = a ? [a.x + a.w / 2, a.y + a.h / 2] : pa!;
      const cb: [number, number] = b ? [b.x + b.w / 2, b.y + b.h / 2] : pb!;
      const [x1, y1] = a ? exit(a, cb[0], cb[1]) : ca;
      const [x2, y2] = b ? exit(b, ca[0], ca[1]) : cb;
      const l = look(states, index, r.id);
      edges.push({ id: r.id, x1, y1, x2, y2, tone: l.tone, sign: l.sign, name: r.name, kind: flow ? 'flow' : pass ? 'via' : 'link', ghost: !!(a?.ghost || b?.ghost) });
      mid.set(r.id, [(x1 + x2) / 2, (y1 + y2) / 2]);
    }
  }
  const bands = BANDS.filter((b) => offsets[b.key] !== undefined).map((b) => ({ key: b.key, label: b.label, y: offsets[b.key]!, h: lay.heights[b.key] }));
  const apps = bands.find((b) => b.key === 'applications');
  return {
    width: lay.width, height: bands.reduce((n, b) => n + b.h, 0), bands, boxes, edges,
    // Une zone vide à ce jalon ne dit pas son nom (la Messagerie collaborative n'est pas là à J1) ; sa place reste.
    zones: apps ? lay.zones.filter((z) => state?.items.some((i) => (i.zone ?? null) === z.key)).map((z) => ({ x: z.x, y: apps.y, h: lay.dataTop === null ? apps.h : lay.dataTop - GAP_Y / 2, label: z.label })) : [],
    dataY: apps && lay.dataTop !== null ? apps.y + lay.dataTop : null,
    hidden: BANDS.filter((b) => !checked.has(b.key)).map((b) => ({ label: b.label, count: layerCount(state, b.key) })),
  };
}
