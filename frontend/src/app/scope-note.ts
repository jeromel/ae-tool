import { Component, input } from '@angular/core';

/**
 * Mention de périmètre (maquette « périmètre de lecture métier », §3) : la même partout, pour être reconnue à la deuxième
 * rencontre. Elle n'apparaît que là où la réponse a perdu des éléments, et ne donne jamais de nombre. Le mot « métier »
 * ne s'affiche pas : la mention décrit ce que la personne voit.
 */
@Component({
  selector: 'app-scope-note',
  template: `
    <!-- Q7 (répétition DICT) : en plein écran et à l'impression, une ligne de pied neutre, sans lien. -->
    <div class="note scope-note sn-long" role="note">
      {{ text() }}
      <details>
        <summary>Pourquoi ?</summary>
        L'infrastructure (serveurs, réseaux, équipements industriels) n'est visible que des équipes informatiques. Pour un accès
        complet, adressez-vous à l'administrateur de l'outil.
      </details>
    </div>
    <p class="sn-short">Version sans l'infrastructure</p>
  `,
  styles: `
    .scope-note { margin: 8px 0 12px; font-size: 14px; }
    .sn-short { display: none; margin: 8px 0 0; color: var(--muted); font-size: 13px; }
    :host { display: block; }
    :host-context(:root:fullscreen) .sn-long { display: none; }
    :host-context(:root:fullscreen) .sn-short { display: block; }
    @media print { .sn-long { display: none !important; } .sn-short { display: block; } }
    .scope-note details { display: inline; margin-left: 6px; }
    .scope-note summary { display: inline; cursor: pointer; text-decoration: underline; }
    .scope-note details[open] { display: block; margin: 6px 0 0; }
  `,
})
export class ScopeNote {
  text = input('Infrastructure non affichée : votre accès couvre les processus, applications, flux et données.');
}
