import { Component, inject } from '@angular/core';
import { Location } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { ObjectSearch } from '../object-search';
import { Brief } from '../api';

/**
 * Page introuvable (revue de navigation du 28/11, N7 ; forme de Camille, `maquette-ecrans-presentation-camille` §11) :
 * route inconnue, route fermée au rôle, objet absent ou hors de l'accès. L'adresse ne change pas. Le titre ne dit jamais
 * lequel des deux (décision 012). Version simple en attendant le thème EV-09 : titre, recherche, accueil, retour.
 */
@Component({
  selector: 'app-not-found',
  imports: [RouterLink, ObjectSearch],
  template: `
    <section class="nf">
      <h1>Cette page n'existe pas, ou n'est pas visible pour votre accès</h1>
      <div class="search"><app-object-search placeholder="Rechercher un objet…" (picked)="open($event)" /></div>
      <p class="acts">
        <a class="btn" routerLink="/">Aller à l'accueil</a>
        @if (canGoBack) { <button type="button" class="ghost" (click)="back()">Revenir à la page précédente</button> }
      </p>
      <p class="muted small">Adresse demandée : {{ address }}</p>
    </section>
  `,
  styles: `
    .nf { max-width: 640px; margin: 48px auto; text-align: center; }
    .search { margin: 20px auto; max-width: 420px; text-align: left; }
    .acts { display: flex; gap: 10px; justify-content: center; flex-wrap: wrap; }
  `,
})
export class NotFoundPage {
  private router = inject(Router);
  private location = inject(Location);
  readonly address = typeof location !== 'undefined' ? location.pathname + location.search : '';
  readonly canGoBack = typeof history !== 'undefined' && history.length > 1;

  open(o: Brief): void { this.router.navigate(['/objets', o.id]); }
  back(): void { this.location.back(); }
}
