import { Injectable } from '@angular/core';
import { NavModel } from './nav-model';
import { readPref, writePref } from './prefs';

/** Largeur sous laquelle le menu est replié d'office (revue de Camille du 28/11, E4 : 390 px de téléphone). */
const NARROW = '(max-width: 640px)';

/**
 * Menu latéral déplié ou réduit à un rail : la logique est dans `NavModel` (testée hors navigateur) ; ici, la requête
 * média du navigateur et le choix mémorisé (`menu.replie`).
 */
@Injectable({ providedIn: 'root' })
export class NavState extends NavModel {
  constructor() {
    super(typeof window !== 'undefined' && window.matchMedia ? window.matchMedia(NARROW) : null,
      readPref('menu.replie', false), (folded) => writePref('menu.replie', folded));
  }
}
