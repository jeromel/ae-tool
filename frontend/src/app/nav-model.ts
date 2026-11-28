import { computed, signal } from '@angular/core';

/** Ce que le menu attend d'une requête média : l'état, et l'avis de changement. */
export interface NarrowQuery { matches: boolean; addEventListener?(type: 'change', fn: (e: { matches: boolean }) => void): void; }

/**
 * Logique du menu latéral, sans décorateur, pour être testée hors navigateur (demande de Haussman du 28/11, test de
 * `NavState` manquant). `NavState` l'injecte dans l'application avec la vraie requête média et les préférences.
 * Sous 640 px, le menu est replié par défaut : « » » le rouvre sans toucher au choix mémorisé pour le grand écran, et il
 * se replie à la navigation suivante. Une page peut le forcer en rail sans toucher à ce choix.
 */
export class NavModel {
  private folded: ReturnType<typeof signal<boolean>>;
  private forced = signal(false);
  private narrow = signal(false);
  private openedNarrow = signal(false);
  closed = computed(() => this.forced() || (this.narrow() ? !this.openedNarrow() : this.folded()));

  private remember: (folded: boolean) => void;

  constructor(mq: NarrowQuery | null, folded: boolean, remember: (folded: boolean) => void) {
    this.folded = signal(folded);
    this.remember = remember;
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
    this.remember(next);
  }

  /** Après une navigation : sous 640 px, le menu ouvert à la main se replie. */
  navigated(): void { this.openedNarrow.set(false); }

  /** Replie le menu en rail pour la page en cours (false : rend la main au choix de l'utilisateur). */
  force(rail: boolean): void { this.forced.set(rail); }
}
