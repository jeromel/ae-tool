/**
 * Liens vers des documents (décision 032 §1) : la lecture de la valeur stockée, une ligne par lien,
 * « Libellé | adresse », suivie de « | exporté » quand la case « visible dans les vues exportées » est cochée.
 * Même format que DocumentLinks (C#). Fonctions pures, testées sans navigateur.
 */
export const DOCUMENTS = 'documents';

export interface DocumentLink { label: string; address: string; exported: boolean; }

export function parseLinks(value: string | null | undefined): DocumentLink[] {
  const list: DocumentLink[] = [];
  for (const raw of (value ?? '').split('\n')) {
    const line = raw.trim();
    if (!line) continue;
    const parts = line.split(' | ').map((p) => p.trim());
    const exported = parts.length > 1 && parts[parts.length - 1].toLowerCase() === 'exporté';
    if (exported) parts.pop();
    const address = parts[parts.length - 1];
    list.push({ label: parts.length > 1 ? parts.slice(0, -1).join(' | ') : '', address, exported });
  }
  return list;
}

/** Seules https:// et http:// deviennent cliquables (032 §1 point 2). */
export function isWeb(address: string): boolean {
  try {
    const u = new URL(address.trim());
    return (u.protocol === 'https:' || u.protocol === 'http:') && !!u.hostname;
  } catch {
    return false;
  }
}

/** Chemin local ou réseau : il se copie, il ne s'ouvre pas. */
export function isLocal(address: string): boolean {
  return /^([A-Za-z]:[\\/]|\\\\[^\\]|file:\/\/\/?)/.test(address.trim());
}

const KINDS: Record<string, string> = {
  doc: 'Word', docx: 'Word', xls: 'Excel', xlsx: 'Excel', xlsm: 'Excel', csv: 'Excel', ppt: 'PowerPoint', pptx: 'PowerPoint',
  pdf: 'PDF', vsdx: 'Visio', drawio: 'draw.io', txt: 'texte', md: 'texte',
};

function lastSegment(address: string): string {
  const path = isWeb(address) ? new URL(address).pathname : address;
  const segment = path.split(/[\\/]/).filter(Boolean).pop() ?? '';
  try { return decodeURIComponent(segment); } catch { return segment; }
}

/** Le genre du document, en mots, d'après l'extension ; « page » à défaut (forme de Camille : pas d'icône d'éditeur). */
export function kindOf(address: string): string {
  const ext = /\.([A-Za-z0-9]+)$/.exec(lastSegment(address))?.[1]?.toLowerCase() ?? '';
  return KINDS[ext] ?? 'page';
}

/** Le site, d'après l'adresse : SharePoint, OneDrive, Teams, sinon le nom de l'hôte. */
export function siteOf(address: string): string {
  if (isLocal(address)) return 'fichier du poste';
  if (!isWeb(address)) return '';
  const host = new URL(address).hostname.toLowerCase();
  if (host.endsWith('-my.sharepoint.com')) return 'OneDrive';
  if (host.endsWith('.sharepoint.com')) return 'SharePoint';
  if (host === 'teams.microsoft.com') return 'Teams';
  return host.replace(/^www\./, '');
}

/** Libellé proposé à la saisie : le nom du fichier, sans extension ; corrigible. */
export function proposedLabel(address: string): string {
  const name = lastSegment(address.trim()).replace(/\.[A-Za-z0-9]+$/, '').replace(/[_+]/g, ' ').trim();
  return name || (isWeb(address) ? new URL(address).hostname : '');
}
