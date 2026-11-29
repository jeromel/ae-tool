import { Component, computed, input } from '@angular/core';

/**
 * Un symbole suivi de son texte (« ⚠ 2 à revoir », « ✓ conforme »). ⚠ et ✓ manquent à Nunito comme aux polices de repli
 * d'un poste sans Segoe UI Symbol : ils s'affichaient en carré vide (T4, recette du 29/11). Ils sont dessinés en CSS
 * (`.ico-warn`, `.ico-ok` de la feuille commune) ; le texte reste écrit, la couleur ne porte jamais seule le sens.
 */
@Component({
  selector: 'app-sym',
  template: `@switch (head()) {
    @case ('⚠') { <span class="ico-warn" aria-hidden="true"></span> }
    @case ('✓') { <span class="ico-ok" aria-hidden="true"></span> }
    @default { {{ head() }} }
  }{{ rest() }}`,
})
export class Sym {
  text = input<string>('');
  private parts = computed(() => {
    const t = this.text() ?? '';
    const m = /^([⚠✓])\s*(.*)$/su.exec(t);
    return m ? { head: m[1], rest: m[2] ? ' ' + m[2] : '' } : { head: '', rest: t };
  });
  head = computed(() => this.parts().head);
  rest = computed(() => this.parts().rest);
}
