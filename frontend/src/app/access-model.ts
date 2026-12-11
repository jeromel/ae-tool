/** Points d'accès d'une application (décision 023, EV-20), tels que /objects/{id}/acces les rend. */
export interface AccessPoint {
  id: string;
  name: string;
  applicationId: string;
  applicationName: string;
  address: string | null;
  protocol: string | null;
  exposure: string | null;
  for: string | null;
  verifiedOn: string | null;
  privateAccess: string | null;
  solution: string | null;
  /** Valeur réduite de la 025 (point 2 bis), présente seulement dans une vue sans l'infrastructure. */
  distance: string | null;
}

/** L'exposition en mots du quotidien (forme de Camille §12.1). */
export const EXPOSURES = [
  { key: 'internet', label: 'internet' },
  { key: 'réseau interne', label: 'réseau interne seulement (sur site)' },
  { key: 'réseau partenaire', label: 'réseau partenaire' },
];

export const USES = ['usagers', 'agents', 'administration', 'API', 'partenaires'];

export function exposureLabel(key: string | null): string {
  return key === 'réseau interne' ? 'réseau interne seulement' : key ?? '';
}

/** Protocole déduit d'une adresse collée : HTTPS ou HTTP selon le préfixe ; rien pour un nom nu. */
export function deducedProtocol(address: string): string | null {
  const a = address.trim().toLowerCase();
  return a.startsWith('https://') ? 'HTTPS' : a.startsWith('http://') ? 'HTTP' : null;
}

/**
 * Ligne grise d'une adresse : protocole, exposition, usage. Une adresse internet en HTTP seul porte une alerte (A5),
 * dite à part : l'écran la précède d'un ⚠ en SVG (le glyphe manque dans la police, revue de Camille R2).
 */
export function accessLine(p: AccessPoint): { text: string; alert: string | null } | null {
  const parts = [p.protocol, exposureLabel(p.exposure), p.for].filter((x): x is string => !!x);
  const alert = p.exposure === 'internet' && p.protocol === 'HTTP' ? 'HTTP sans HTTPS' : null;
  return parts.length || alert ? { text: parts.join(' · '), alert } : null;
}

/**
 * Seconde ligne d'une adresse qui n'est pas sur internet : l'accès à distance. Au « tout », l'état de travail
 * (« à publier » en orange, sans ⚠) ; dans une vue sans l'infrastructure, la seule valeur réduite.
 */
export function remoteLine(p: AccessPoint): { text: string; warn: boolean } | null {
  // La valeur réduite d'abord : une vue retire l'exposition et ne garde qu'elle (elle n'existe que hors internet).
  if (p.distance) return { text: p.distance === "par l'accès privé" ? "Depuis l'extérieur : par l'accès privé"
    : p.distance === 'non renseigné' ? 'Accès à distance non renseigné' : 'Non accessible à distance', warn: false };
  if (!p.exposure || p.exposure === 'internet') return null;
  switch (p.privateAccess) {
    case 'publié': return { text: 'accès à distance : publiée' + (p.solution ? ' dans ' + p.solution : '') + (p.verifiedOn ? ', le ' + frDay(p.verifiedOn) : ''), warn: false };
    case 'à publier': return { text: 'accès à distance : à publier', warn: true };
    case 'non concerné': return { text: 'accès à distance : non concernée', warn: false };
    default: return { text: 'accès à distance : non renseigné', warn: false };
  }
}

/** Vérification de plus d'un an (A5). */
export function isStale(iso: string | null, now: Date): boolean {
  if (!iso) return false;
  const d = new Date(iso + 'T00:00:00');
  return now.getTime() - d.getTime() > 365 * 24 * 3600 * 1000;
}

/** Une valeur de propriété datée (« 2027-05-31 ») s'écrit à la française ; toute autre valeur est rendue telle quelle. */
export function shownValue(v: string | null | undefined): string {
  return v && /^\d{4}-\d{2}-\d{2}$/.test(v.trim()) ? frDay(v.trim()) : (v ?? '');
}

export function frDay(iso: string): string {
  const [y, m, d] = iso.split('-');
  return `${d}/${m}/${y}`;
}
