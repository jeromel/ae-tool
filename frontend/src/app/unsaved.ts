import { inject, Injectable } from '@angular/core';

/** Saisies qu'un changement de page perdrait. Chaque écran y inscrit la sienne et la retire quand elle est rendue. */
@Injectable({ providedIn: 'root' })
export class Unsaved {
  private kept = new Set<object>();
  constructor() {
    addEventListener('beforeunload', (e) => { if (this.kept.size) e.preventDefault(); });
  }
  set(owner: object, dirty: boolean): void { if (dirty) this.kept.add(owner); else this.kept.delete(owner); }
  /** Pour un départ que le routeur ne voit pas (déconnexion, changement d'état) : demander avant d'agir, une seule fois. */
  discard(): boolean {
    if (!this.leave()) return false;
    this.release();
    return true;
  }
  /** Session expirée : rester n'enregistrerait rien, la question n'a plus de sens. */
  release(): void { this.kept.clear(); }
  leave(): boolean { return !this.kept.size || confirm('Abandonner la saisie en cours ? Vos réponses seront perdues.'); }
}

export const keepsUnsaved = () => inject(Unsaved).leave();
