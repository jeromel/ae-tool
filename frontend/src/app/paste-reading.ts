/**
 * M10 (maquette de Camille §14.1) : lire ce que l'on colle, depuis Word, OneNote ou un courriel. Quand le presse-papiers
 * porte du HTML, c'est la profondeur des listes imbriquées qui fait foi, pas les espaces : chaque élément de niveau 2 et plus
 * devient une ligne en retrait (une tâche de l'étape au-dessus). Word ne donne pas de vraies listes mais des paragraphes
 * « mso-list … levelN », dont la puce décorative (« mso-list:Ignore ») est ôtée. Sans liste dans le HTML, le texte brut sert.
 */

/** Une ligne lue : sa profondeur (1 : étape, 2 et plus : tâche) et son texte. */
export interface ListItem { depth: number; text: string; }

/** Les lignes en texte, celles de niveau 2 et plus en retrait d'une tabulation (ce que lit le serveur). */
export function indentLines(items: ListItem[]): string {
  return items
    .map((i) => ({ depth: i.depth, text: i.text.replace(/\s+/g, ' ').trim() }))
    .filter((i) => i.text.length > 0)
    .map((i) => (i.depth >= 2 ? '\t' : '') + i.text)
    .join('\n');
}

/** Les lignes d'un HTML collé ; null s'il n'a ni liste ni paragraphe de liste de Word (le texte brut fait alors foi). */
export function htmlItems(html: string): ListItem[] | null {
  if (typeof DOMParser === 'undefined') return null;
  const doc = new DOMParser().parseFromString(html, 'text/html');
  // Puces et numéros que Word écrit en texte dans un paragraphe de liste : décoratifs, ôtés.
  doc.querySelectorAll('[style*="mso-list:Ignore"], [style*="mso-list: Ignore"]').forEach((e) => e.remove());
  const items: ListItem[] = [];
  let found = false;
  const ownText = (el: Element) => {
    const copy = el.cloneNode(true) as Element;
    copy.querySelectorAll('ul, ol').forEach((l) => l.remove());
    return copy.textContent ?? '';
  };
  const walk = (el: Element) => {
    for (const child of Array.from(el.children)) {
      const tag = child.tagName.toLowerCase();
      const style = child.getAttribute('style') ?? '';
      const level = /mso-list:\s*\S+\s+level(\d+)/i.exec(style);
      if (tag === 'li') {
        found = true;
        let depth = 0;
        for (let a: Element | null = child; a; a = a.parentElement) if (/^(ul|ol)$/i.test(a.tagName)) depth++;
        items.push({ depth, text: ownText(child) });
        walk(child);
      } else if (level) {
        found = true;
        items.push({ depth: Number(level[1]), text: child.textContent ?? '' });
      } else if (/^(p|h[1-6]|div)$/.test(tag) && !child.querySelector('p, li, div, ul, ol')) {
        items.push({ depth: 1, text: child.textContent ?? '' });
      } else {
        walk(child);
      }
    }
  };
  walk(doc.body);
  return found ? items : null;
}

/** Ce qu'un collage donne à lire : le HTML s'il porte des listes, sinon le texte brut. */
export function clipboardText(data: DataTransfer | null | undefined): string {
  const html = data?.getData('text/html');
  const items = html ? htmlItems(html) : null;
  return items ? indentLines(items) : (data?.getData('text/plain') ?? '');
}

/** Tab en début de ligne met la ligne en retrait (Maj+Tab l'en sort) ; ailleurs, null : Tab quitte le champ. */
export function tabIndent(value: string, start: number, end: number, back: boolean): { value: string; start: number; end: number } | null {
  const lineStart = value.lastIndexOf('\n', start - 1) + 1;
  const atStart = value.slice(lineStart, start).trim().length === 0 && start === end;
  if (!atStart) return null;
  if (back) {
    const m = /^(\t| {1,4})/.exec(value.slice(lineStart));
    if (!m) return null;
    const n = m[0].length;
    return { value: value.slice(0, lineStart) + value.slice(lineStart + n), start: Math.max(lineStart, start - n), end: Math.max(lineStart, end - n) };
  }
  return { value: value.slice(0, start) + '\t' + value.slice(end), start: start + 1, end: start + 1 };
}
