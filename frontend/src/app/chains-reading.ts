/**
 * Lecture de l'écran « Chaînes et processus » (EV-06, maquette `maquette-chaines-couches-impact-camille`). Module pur,
 * testé sans navigateur : les mots, les groupes par capacité et les couleurs de domaine se décident ici.
 */

export interface StepItem { id: string; name: string; typeLabel: string; via: string | null; viaKind: string | null; viaId: string | null; capability: string | null; }

export const LAYER_LABELS: Record<string, string> = {
  capacites: 'Capacités', processus: 'Processus', applications: 'Applications', serveurs: 'Serveurs', projets: 'Projets',
  qui: 'Qui', donnees: 'Données', aucune: 'Aucune',
};

/**
 * Couches au choix sous la chaîne (revue de Camille, 27/11, §4.2, arbitrage PO) : les capacités sont toujours sous les
 * chevrons, elles ne sont plus un bouton ; « Aucune » (l'image seule) est la couche par défaut.
 */
export const NO_LAYER = 'aucune';
export function choosableLayers(apiLayers: string[]): string[] {
  return [...apiLayers.filter((l) => l !== 'capacites'), NO_LAYER];
}

/** Onglet « Hors chaîne » (revue §4.1) : il remplace le bloc replié du bas. */
export const OFF_CHAIN = 'hors';

/** Nombre d'étapes touchées par chaîne : la marque des onglets. */
export function stepsByChain(steps: { chainId: string }[]): Map<string, number> {
  const m = new Map<string, number>();
  for (const t of steps) m.set(t.chainId, (m.get(t.chainId) ?? 0) + 1);
  return m;
}

/**
 * Onglet ouvert (revue §4.1) : celui de l'adresse s'il existe ; sinon, avec un objet désigné, la première chaîne touchée,
 * puis « Hors chaîne » s'il n'y touche que des processus hors chaîne (E9) ; sinon la première chaîne (ordre de la carte des capacités) ; sans chaîne, « Hors chaîne ».
 */
export function openChain(chainIds: string[], wanted: string | null | undefined, touched: Map<string, number>, hasOffChain: boolean, offTouched = false): string | null {
  if (wanted && (chainIds.includes(wanted) || (wanted === OFF_CHAIN && hasOffChain))) return wanted;
  const firstTouched = chainIds.find((id) => (touched.get(id) ?? 0) > 0);
  if (firstTouched) return firstTouched;
  // E9 : l'objet ne touche que des processus hors chaîne, on ouvre cet onglet-là.
  if (offTouched && hasOffChain) return OFF_CHAIN;
  return chainIds[0] ?? (hasOffChain ? OFF_CHAIN : null);
}

/** Les 9 teintes de la charte (§9.1), dans l'ordre ; au-delà, la teinte neutre. */
/** Domaines par rang (EV-09, réserve de Colbert) : `--dom-1` à `--dom-9`, dans l'ordre de la carte des capacités. */
export const HUES = ['1', '2', '3', '4', '5', '6', '7', '8', '9'];

export function hueOf(domainIndex: number): string | null {
  return domainIndex >= 0 && domainIndex < HUES.length ? HUES[domainIndex] : null;
}

/**
 * « via » nomme toujours la nature du maillon : « via la capacité Relever les compteurs » et non « via Relever les
 * compteurs » sous le processus du même nom (maquette §2). Un serveur dit seulement l'application : « via ONDINE ».
 */
export function viaText(item: Pick<StepItem, 'via' | 'viaKind'>): string | null {
  if (!item.via) return null;
  switch (item.viaKind) {
    case 'capacite': return `via la capacité ${item.via}`;
    case 'processus': return `via le processus ${item.via}`;
    case 'service': return `via le service ${item.via}`;
    case 'acces': return item.via;
    default: return `via ${item.via}`;
  }
}

/**
 * Une ligne par objet (E2, recette du 29/11) : un serveur atteint par deux applications n'apparaît qu'une fois, avec
 * « via A, B ». Ordre de la première apparition ; chemins de même nature regroupés, au pluriel s'il y en a plusieurs.
 */
export function mergedItems<T extends StepItem>(items: T[]): { item: T; via: string | null }[] {
  const byId = new Map<string, T[]>();
  for (const i of items) byId.set(i.id, [...(byId.get(i.id) ?? []), i]);
  return [...byId.values()].map((group) => ({ item: group[0], via: mergedVia(group) }));
}
const PLURAL: Record<string, string> = { capacite: 'via les capacités', processus: 'via les processus', service: 'via les services' };
export function mergedVia(group: Pick<StepItem, 'via' | 'viaKind'>[]): string | null {
  const kinds = new Map<string, string[]>();
  for (const g of group) {
    if (!g.via) continue;
    const k = g.viaKind ?? '', names = kinds.get(k) ?? [];
    if (!names.includes(g.via)) kinds.set(k, [...names, g.via]);
  }
  const parts = [...kinds].map(([kind, names]) => names.length === 1 ? viaText({ via: names[0], viaKind: kind || null })!
    : kind === 'acces' ? names.join(', ') : `${PLURAL[kind] ?? 'via'} ${names.join(', ')}`);
  return parts.length ? parts.join(' ; ') : null;
}

/** Phrase d'une cellule vide (maquette §5). `link` : un « Renseigner » a un sens (ce n'est pas un trou pour les projets). */
export function emptyText(layer: string): { text: string; link: boolean } {
  switch (layer) {
    case 'capacites': return { text: 'Aucune capacité ne sert cette étape', link: true };
    case 'processus': return { text: 'Aucun processus décrit', link: true };
    case 'applications': return { text: 'Aucune application', link: true };
    case 'serveurs': return { text: 'Aucun serveur connu', link: true };
    case 'projets': return { text: 'Aucun projet', link: false };
    default: return { text: 'Rien de connu', link: false };
  }
}

/**
 * Résumé de l'impact : il compte les étapes, pas les applications (maquette §3), et les processus hors chaîne touchés
 * (revue du 28/11, E9 : « ne touche aucune étape » mentait quand l'onglet Hors chaîne en comptait deux).
 */
export function touchedSummary(name: string, typeLabel: string, steps: number, chains: number, offChain = 0): string {
  const off = offChain > 0 ? `${offChain} ${offChain > 1 ? 'processus hors chaîne' : 'processus hors chaîne'}` : '';
  if (steps === 0 && offChain === 0) return `${name} ne touche aucune étape : aucune de ses applications ne porte une capacité rattachée à une chaîne ou à un processus.`;
  if (steps === 0) return `${name} · ${typeLabel} — ne touche aucune chaîne ; touche ${off}.`;
  return `${name} · ${typeLabel} — touche ${steps} ${steps > 1 ? 'étapes' : 'étape'} dans ${chains} ${chains > 1 ? 'chaînes' : 'chaîne'}${off ? ` et ${off}` : ''}.`;
}

/** Ce qu'un processus hors chaîne touché dit de l'impact (E9) : « Localiser les réseaux concernés, via ATLAS SIG ». */
export function offTouchText(t: { stepName: string | null; via: { name: string }[] }): string {
  const via = t.via.length ? `via ${t.via.map((v) => v.name).join(', ')}` : '';
  return [t.stepName ?? 'le processus entier', via].filter(Boolean).join(', ');
}

/**
 * Changement de réglage, en paramètres d'adresse à fusionner : chacun ne touche que sa clé, si bien que changer de couche
 * garde l'objet désigné et le domaine, et désigner un objet garde la couche (C10). « Aucune » est la couche par défaut.
 * Seule exception : désigner un objet efface la chaîne choisie, pour ouvrir la première chaîne touchée (revue §4.1).
 */
export function layerQuery(layer: string): Record<string, string | null> {
  return { couche: layer === NO_LAYER ? null : layer };
}
export function objectQuery(id: string | null): Record<string, string | null> {
  return id ? { objet: id, chaine: null } : { objet: null };
}
export function domainQuery(current: string | null, clicked: string): Record<string, string | null> {
  return { domaine: current === clicked ? null : clicked };
}

/**
 * Ligne d'une couche sous une étape (revue de Camille, 27/11, §4.2) : les noms dédoublonnés, directs d'abord ; ceux qui
 * arrivent par un processus regroupés en fin de cellule (« + 4 par processus »), le chemin restant dans le panneau d'étape.
 * Une sous-capacité fait partie de la capacité de l'étape, un service mène à son application : leurs objets sont directs
 * (revue du 28/11, E10 : CAPTA sous Relever, C3). Pour les serveurs et les projets, tous sont directs.
 */
export interface CellLine { direct: StepItem[]; indirect: { kind: string; label: string; items: StepItem[] }[]; }

export function cellLine(items: StepItem[], layer: string): CellLine {
  const unique = (list: StepItem[]) => list.filter((i, k) => list.findIndex((j) => j.id === i.id) === k);
  const allDirect = layer === 'serveurs' || layer === 'projets';
  const byProcess = (i: StepItem) => !allDirect && !!i.via && i.viaKind === 'processus';
  const direct = unique(items.filter((i) => !byProcess(i)));
  const seen = new Set(direct.map((i) => i.id));
  const group = unique(items.filter((i) => byProcess(i) && !seen.has(i.id)));
  return { direct, indirect: group.length ? [{ kind: 'processus', label: 'par processus', items: group }] : [] };
}

/** Au-delà de 6 noms directs : « + N autres » (revue §4.2). */
export const SHOWN_DIRECT = 6;

/** Marque d'un onglet de chaîne touchée par l'objet désigné : « ● 3 étapes » (revue §4.1). */
export function tabMark(steps: number): string | null {
  return steps > 0 ? `● ${steps} ${steps > 1 ? 'étapes' : 'étape'}` : null;
}
/** Marque de l'onglet « Hors chaîne » : « ● 2 touchés ». */
export function offMark(processes: number): string | null {
  return processes > 0 ? `● ${processes} ${processes > 1 ? 'touchés' : 'touché'}` : null;
}

/** « + N autres » au-delà des noms directs affichés. */
export function moreDirectText(count: number): string | null {
  const n = count - SHOWN_DIRECT;
  return n > 0 ? `+ ${n} ${n > 1 ? 'autres' : 'autre'}` : null;
}

export function chainQuery(id: string | null): Record<string, string | null> {
  return { chaine: id };
}

/**
 * Le nom porte-t-il l'impact sous une étape touchée (revue §4.3) : c'est l'objet désigné lui-même, ou un maillon du chemin
 * par lequel il touche l'étape (l'application qu'un serveur héberge, par exemple). Il est alors encadré dans la ligne.
 */
export function carriesImpact(itemId: string, objectId: string, via: { id: string }[]): boolean {
  return itemId === objectId || via.some((v) => v.id === itemId);
}

/** Phrase « Fait partie de » d'un processus sans place (maquette processus §5) : support, ou à rattacher. */
export function noPlaceText(nature: string | null | undefined): { text: string; attach: boolean } {
  // Seconde revue (E7, recette de Haussman) : un constat, pas un aveu de manque. Le DICT est hors chaîne par choix (27/11) ;
  // « Rattacher » ne s'offre qu'à qui peut modifier, jamais imprimé.
  return nature === 'support' || nature === 'pilotage'
    ? { text: `Processus de ${nature} : ne fait partie d'aucune chaîne`, attach: false }
    : { text: 'Ne fait partie d\'aucune chaîne de valeur', attach: true };
}

/** Lignes des données d'une étape (E12) : ce qui entre, ce qui sort ; « Utilise » quand le modèle ne dit pas le sens. */
export const DATA_ROWS: Record<string, string> = { lit: 'Lit', ecrit: 'Écrit', utilise: 'Utilise' };

/** Données d'une ligne « Lit », « Écrit » ou « Utilise » : une donnée lue et écrite est dans les deux premières. */
export function dataRow(items: { via: string | null }[], row: string): typeof items {
  const reads = (v: string | null) => v === 'lu' || v === 'lu et écrit', writes = (v: string | null) => v === 'écrit' || v === 'lu et écrit';
  return items.filter((i) => (row === 'lit' ? reads(i.via) : row === 'ecrit' ? writes(i.via) : !reads(i.via) && !writes(i.via)));
}

/** « Déclenché par » (E11) : l'événement, et l'étape qu'il déclenche si ce n'est pas la première. */
export function triggerText(t: { name: string; via: string | null }, firstStep: string | null): string {
  return t.via && t.via !== firstStep ? `${t.name}, à l'étape ${t.via}` : t.name;
}

/**
 * Domaines de la chaîne affichée (revue §4.4) : ceux de ses capacités, et des capacités par lesquelles ses objets y
 * arrivent, dans l'ordre de la carte des capacités. La légende n'en montre que 2 à 4, et non les 9.
 */
export function chainDomains(
  columns: { id: string; kind: string; capabilities: { id: string }[]; layers: Record<string, { capability: string | null }[]> }[],
  domainOf: Record<string, string>, domains: { id: string; name: string }[],
): { id: string; name: string }[] {
  const present = new Set<string>();
  const add = (cap: string | null | undefined) => { if (cap && domainOf[cap]) present.add(domainOf[cap]); };
  for (const c of columns) {
    if (c.kind === 'capacite') add(c.id);
    c.capabilities.forEach((k) => add(k.id));
    Object.values(c.layers).forEach((items) => items.forEach((i) => add(i.capability)));
  }
  return domains.filter((d) => present.has(d.id));
}

/**
 * Phrase de la tuile d'impact (Haussman, 30/11) : elle dit ce qu'elle compte. Un serveur touche les étapes par les
 * applications qu'il héberge, une donnée par les applications qui en dépendent, un projet par les capacités qu'il
 * concerne (le calcul passe par elles, pas par ses trajectoires) ; une application, sans précision. « Ce qui en dépend par les flux » se lit dans l'analyse d'impact, que la tuile propose en dessous.
 */
export function impactTileText(name: string, touched: number, total: number, layer: string | null): string {
  const by = layer === 'serveurs' ? ", par les applications qu'il héberge" : layer === 'donnees' ? ', par les applications qui en dépendent'
    : layer === 'projets' ? ", par les capacités qu'il concerne" : '';
  return `${name} touche ${touched} ${touched > 1 ? 'étapes' : 'étape'} sur ${total}${by}`;
}

/**
 * Carte d'une phase (EV-13, reprise R2 de Haussman) : chaque application une fois, par son nom (la vue en couloirs donne
 * la fonction) ; l'ordre reçu est gardé.
 */
export function phaseApps(items: StepItem[]): StepItem[] {
  const seen = new Set<string>();
  return items.filter((a) => !seen.has(a.id) && !!seen.add(a.id)).map((a) => ({ ...a, via: null, viaKind: null, viaId: null }));
}

/**
 * « Tourne sur » d'une carte de phase (R2) : chaque serveur une seule fois, avec les applications qu'il porte dans la phase ;
 * « chez l'éditeur » regroupé de même par nœud d'hébergement ; un hébergement inconnu, une seule fois, en dernier.
 */
export function phaseHosts(items: StepItem[]): { host: StepItem; apps: string[] }[] {
  const groups = new Map<string, { host: StepItem; apps: string[] }>();
  for (const h of items) {
    const key = h.viaKind === 'inconnu' ? 'inconnu' : `${h.viaKind ?? ''}:${h.id}`;
    const g = groups.get(key) ?? { host: h, apps: [] };
    if (h.via && !g.apps.includes(h.via)) g.apps.push(h.via);
    groups.set(key, g);
  }
  const order = (g: { host: StepItem }) => (g.host.viaKind === 'inconnu' ? 2 : g.host.viaKind === 'editeur' ? 1 : 0);
  return [...groups.values()].sort((a, b) => order(a) - order(b));
}

/**
 * « Tourne sur » d'une carte (P7) : les deux premiers hébergements, puis le nombre des autres. Une application portée
 * par beaucoup de serveurs (HYDROVISION : automates de plusieurs usines) ne fait plus déborder la diapositive ; la fiche
 * de l'application les donne tous. Un hébergement inconnu compte comme les autres.
 */
export function firstHosts<T>(groups: T[], max = 2): { shown: T[]; more: number } {
  return groups.length <= max + 1 ? { shown: groups, more: 0 } : { shown: groups.slice(0, max), more: groups.length - max };
}

