import { Injectable, computed, signal } from '@angular/core';
import { readPref, writePref } from './prefs';

/** Largeur sous laquelle le menu est replié d'office (revue de Camille du 28/11, E4 : 390 px de téléphone). */
const NARROW = '(max-width: 640px)';

/**
 * Menu latéral déplié ou réduit à un rail. L'utilisateur le replie à la main (choix mémorisé), et une page qui a besoin
 * de toute la largeur, comme une vue ouverte, le replie le temps de son affichage sans toucher à ce choix.
 * Sous 640 px, le menu est replié par défaut sur tous les écrans : « » » le rouvre, sans toucher au choix mémorisé pour le
 * grand écran, et il se replie à la navigation suivante.
 */
@Injectable({ providedIn: 'root' })
export class NavState {
  private folded = signal(readPref('menu.replie', false));
  private forced = signal(false);
  private narrow = signal(false);
  private openedNarrow = signal(false);
  closed = computed(() => this.forced() || (this.narrow() ? !this.openedNarrow() : this.folded()));

  constructor() {
    const mq = typeof window !== 'undefined' && window.matchMedia ? window.matchMedia(NARROW) : null;
    if (mq) {
      this.narrow.set(mq.matches);
      mq.addEventListener?.('change', (e) => { this.narrow.set(e.matches); this.openedNarrow.set(false); });
    }
  }

  toggle(): void {
    const next = !this.closed();
    this.forced.set(false);
    if (this.narrow()) { this.openedNarrow.set(!next); return; }
    this.folded.set(next);
    writePref('menu.replie', next);
  }

  /** Après une navigation : sous 640 px, le menu ouvert à la main se replie. */
  navigated(): void {
    this.openedNarrow.set(false);
  }

  /** Replie le menu en rail pour la page en cours (false : rend la main au choix de l'utilisateur). */
  force(rail: boolean): void {
    this.forced.set(rail);
  }
}
