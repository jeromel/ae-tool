// Tableaux de bord (U21, 032 §3) : formes de la route /tableaux/{point de vue} et géométrie des graphiques.
// Module sans dépendance : il se teste seul sous node --test.

export interface DashBar { label: string; count: number; link: string; unknown?: boolean; anomaly?: boolean; past?: boolean }
export interface DashChart { kind: 'empilee' | 'barres' | 'periodes'; title: string; bars: DashBar[] }
export interface DashPane { label: string; answer: string; charts: DashChart[]; listLabel: string; listLink: string }
export interface DashCard { key: string; question: string; panes: DashPane[] }
export interface Dashboard { viewpoint: string; label: string; dataDate: string | null; cards: DashCard[] }

/** Les onglets de l'application, au « tout » ; Architecture n'est jamais exporté (032 §3.4). */
export const TABS = [
  { key: 'portefeuille', label: 'Portefeuille' },
  { key: 'securite', label: 'Sécurité' },
  { key: 'exploitation', label: 'Exploitation' },
  { key: 'architecture', label: 'Architecture' },
];

/** Une couleur par graphique (Camille §2) ; la couleur ne signale qu'un état : anomalie, « dans 12 mois » d'EV-22, inconnu. */
export type Tone = 'neutral' | 'anomaly' | 'soon' | 'unknown' | 'past';
export function tone(bar: DashBar): Tone {
  if (bar.anomaly) return 'anomaly';
  if (bar.unknown) return 'unknown';
  if (bar.past) return 'past';
  if (bar.label === 'dans 12 mois') return 'soon';
  return 'neutral';
}

export function total(bars: DashBar[]): number { return bars.reduce((s, b) => s + b.count, 0); }

/** « 12 % » ; « 0 % » pour un total nul. */
export function share(count: number, all: number): string {
  return all > 0 ? `${Math.round((count / all) * 100)} %` : '0 %';
}

/** Largeur approchée d'un texte de 12 px, pour décider si le mot tient sur son segment. */
export function textWidth(s: string): number { return s.length * 6.6 + 12; }

export interface Segment { bar: DashBar; x: number; w: number; inside: boolean }

/**
 * Barre empilée unique, à 100 % : un segment par barre non nulle, 2 px d'écart. Le mot et le nombre sont écrits sur le
 * segment assez large ; sinon dans la légende (Camille §2). Les segments couvrent exactement la largeur.
 */
export function segments(bars: DashBar[], width: number, gap = 2): Segment[] {
  const all = total(bars);
  const shown = bars.filter((b) => b.count > 0);
  if (all === 0 || shown.length === 0) return [];
  const usable = width - gap * (shown.length - 1);
  const out: Segment[] = [];
  let x = 0;
  shown.forEach((bar, i) => {
    const w = i === shown.length - 1 ? width - x : (bar.count / all) * usable;
    out.push({ bar, x, w, inside: w >= textWidth(`${bar.label} · ${bar.count}`) });
    x += w + gap;
  });
  return out;
}

/** Hauteur d'une barre sur une échelle commune, au moins 2 px pour une valeur non nulle (un 1 se voit). */
export function barLength(count: number, max: number, full: number): number {
  if (count <= 0 || max <= 0) return 0;
  return Math.max(2, (count / max) * full);
}

/**
 * Étiquette d'une barre de période, en deux lignes au plus : « T1 » et l'année, l'année seulement quand elle change
 * (« T2 », « T3 » se lisent sous leur année) ; un libellé de deux mots sur deux lignes ; « inconnue » pour l'échéance inconnue.
 */
export function tickLines(label: string, previous: string | null): string[] {
  const q = /^(T[1-4]) (\d{4})$/.exec(label);
  if (q) {
    const prev = previous ? /^T[1-4] (\d{4})$/.exec(previous) : null;
    return prev && prev[1] === q[2] ? [q[1]] : [q[1], q[2]];
  }
  if (label === 'échéance inconnue') return ['inconnue'];
  const words = label.split(' ');
  return words.length === 2 ? words : [label];
}
