import { Component, computed, input } from '@angular/core';

/**
 * Pictogrammes de la vue en couloirs (EV-13, fidélité à IMG_1814, décision de Colbert) : un jeu fermé, dessiné en SVG au
 * trait (jamais un glyphe de police, leçon T4). La clé vient de `processus.icone` pour une étape ; « personne »,
 * « systeme », « ecran » et « mobile » servent aux bandes Acteurs et Outils. Une clé inconnue ne dessine rien.
 */
export const PICTOS: Record<string, string> = {
  courrier: 'M3 6h18v12H3z M3 6l9 7 9-7',
  document: 'M6 3h8l4 4v14H6z M14 3v4h4 M9 12h6 M9 16h6',
  engrenage: 'M12 8.5a3.5 3.5 0 1 0 0 7a3.5 3.5 0 1 0 0-7z M12 2v3 M12 19v3 M2 12h3 M19 12h3 M4.9 4.9l2.1 2.1 M17 17l2.1 2.1 M4.9 19.1l2.1-2.1 M17 7l2.1-2.1',
  carte: 'M3 6l6-3 6 3 6-3v15l-6 3-6-3-6 3z M9 3v15 M15 6v15',
  controle: 'M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14z M16 16l5 5 M8 11l2 2 4-4',
  personne: 'M12 4a4 4 0 1 0 0 8a4 4 0 1 0 0-8z M4 21c1-4.5 4.5-6.5 8-6.5s7 2 8 6.5',
  telephone: 'M6 3h4l2 5-2.5 1.5a11 11 0 0 0 5 5L16 12l5 2v4a2 2 0 0 1-2 2A16 16 0 0 1 4 5a2 2 0 0 1 2-2z',
  liste: 'M5 4h14v17H5z M8 9h8 M8 13h8 M8 17h5',
  coche: 'M4 12l5 5L20 6',
  envoi: 'M3 11l18-8-8 18-2-8z M11 13l10-10',
  outils: 'M14 4a4 4 0 0 0-4.5 5.5L3 16l2.5 2.5 6.5-6.5A4 4 0 0 0 17.5 7.5L15 10l-1.5-1.5L16 6z M14 15l5 5',
  mobile: 'M8 2h8a1 1 0 0 1 1 1v18a1 1 0 0 1-1 1H8a1 1 0 0 1-1-1V3a1 1 0 0 1 1-1z M11 18h2',
  signature: 'M3 20c3-1 4-6 6-6s1 4 3 4 3-3 5-3 2 2 4 2 M15 3l5 5-8 8-5 0 0-5z',
  ecran: 'M3 4h18v12H3z M8 20h8 M12 16v4',
  systeme: 'M5 5h14v10H5z M9 19h6 M12 15v4 M9 9l2 2-2 2 M13 13h3',
};

export function hasPicto(key: string | null | undefined): boolean { return !!key && key in PICTOS; }

@Component({
  selector: 'app-picto',
  template: `@if (d(); as path) {<svg viewBox="0 0 24 24" aria-hidden="true" focusable="false"><path [attr.d]="path" /></svg>}`,
  styles: `
    :host { display: inline-flex; width: var(--picto, 22px); height: var(--picto, 22px); flex: none; }
    svg { width: 100%; height: 100%; fill: none; stroke: currentColor; stroke-width: 1.8; stroke-linecap: round; stroke-linejoin: round; }
  `,
})
export class Picto {
  name = input<string | null | undefined>(null);
  d = computed(() => { const k = this.name(); return k && hasPicto(k) ? PICTOS[k] : null; });
}
