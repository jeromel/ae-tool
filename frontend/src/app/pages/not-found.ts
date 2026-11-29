import { Component, ElementRef, afterNextRender, inject } from '@angular/core';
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
      <div class="loupe" aria-hidden="true"></div>
      <h1>Cette page n'existe pas, ou n'est pas visible pour votre accès</h1>
      <p class="lead">Le lien est peut-être ancien, ou l'objet a été archivé. Cherchez ce que vous vouliez voir, ou repartez de l'accueil.</p>
      <div class="search"><app-object-search [placeholder]="placeholder" (picked)="open($event)" /></div>
      <p class="acts">
        <a class="btn" routerLink="/">Aller à l'accueil</a>
        @if (canGoBack) { <button type="button" class="ghost" (click)="back()">Revenir à la page précédente</button> }
      </p>
      <p class="muted small">Adresse demandée : {{ address }}</p>
    </section>
  `,
  styles: `
    .nf { max-width: 680px; margin: 48px auto; text-align: center; }
    .nf .lead { margin: 0 auto 8px; }
    /* Loupe dessinée en CSS dans un disque lavande : aucune icône ni glyphe (maquette §11). */
    .loupe { width: 88px; height: 88px; margin: 0 auto 18px; border-radius: 50%; background: var(--accent-soft); position: relative; }
    .loupe::before { content: ''; position: absolute; left: 24px; top: 22px; width: 28px; height: 28px; border: 5px solid var(--accent); border-radius: 50%; }
    .loupe::after { content: ''; position: absolute; left: 53px; top: 52px; width: 16px; height: 6px; background: var(--accent); border-radius: 3px; transform: rotate(45deg); transform-origin: left center; }
    .search { margin: 20px auto; max-width: 420px; text-align: left; }
    .acts { display: flex; gap: 10px; justify-content: center; flex-wrap: wrap; }
  `,
})
export class NotFoundPage {
  private router = inject(Router);
  private location = inject(Location);
  readonly address = typeof location !== 'undefined' ? location.pathname + location.search : '';
  readonly canGoBack = typeof history !== 'undefined' && history.length > 1;
  /** Sous 640 px, le texte indicatif tient sur une ligne (maquette §11). */
  readonly placeholder = typeof matchMedia !== 'undefined' && matchMedia('(max-width: 640px)').matches ? 'Rechercher…' : 'Rechercher un objet…';

  constructor() {
    // La recherche est le geste le plus utile : elle a le focus à l'ouverture.
    const host = inject(ElementRef<HTMLElement>);
    afterNextRender(() => (host.nativeElement.querySelector('input') as HTMLInputElement | null)?.focus());
  }

  open(o: Brief): void { this.router.navigate(['/objets', o.id]); }
  back(): void { this.location.back(); }
}
