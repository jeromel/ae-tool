import { ViewBanner } from './view-banner';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { NgTemplateOutlet } from '@angular/common';
import { isAdminUrl } from './pages/admin';
import { Api, Brief } from './api';
import { Session } from './session';
import { ObjectSearch } from './object-search';
import { NavState } from './nav';
import { ProjectionState } from './projection';

import { advance, visit, type Visit } from './navigation-trail';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ObjectSearch, NgTemplateOutlet, ViewBanner],
  host: { '[class.nav-closed]': 'closed()', '(document:keydown)': 'onKey($event)', '(document:fullscreenchange)': 'onFullscreen()' },
  styles: `
    /* Bandeau « SI regardé » : hors du menu, parce qu'il change le contenu de toutes les pages. */
    .regarde { padding: 5px 18px; border-bottom: 1px solid var(--line); background: var(--bg); font-size: 13px; color: var(--muted); }
    .regarde select { margin-left: 6px; font-size: 12.5px; max-width: 520px; }
    .projected .change select { margin-left: 6px; font-size: 12.5px; max-width: 360px; }
    .projected { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; padding: 8px 18px; background: var(--warn-soft); border-bottom: 1px solid var(--warn-soft); font-size: 13.5px; }
    .projected b { font-weight: 650; }
    .projected details { position: relative; }
    .projected details > div { position: absolute; z-index: 30; top: 26px; left: 0; width: 560px; max-height: 60vh; overflow: auto; background: var(--card);
      border: 1px solid var(--line); border-radius: 8px; padding: 10px 14px; box-shadow: 0 8px 24px rgba(0,0,0,.12); }
    .projected .issue { color: var(--bad); }
    /* Compteur du menu (Camille, 29/11) : en accent, comme tout état de l'interface ; en rouge quand il compte des refus. */
    .count.bad { background: var(--bad); }
    nav.side a.on .count:not(.bad) { background: var(--sur-accent); color: var(--accent); }
    .count { display: inline-block; margin-left: 8px; min-width: 18px; padding: 0 6px; border-radius: 9px; background: var(--accent); color: var(--sur-accent); font-size: 11.5px; font-weight: 700; text-align: center; line-height: 18px; }
  `,
  template: `
    @if (session.user()) {
    <nav class="side" aria-label="Navigation principale">
      <button type="button" class="fold" [title]="closed() ? 'Déplier le menu' : 'Replier le menu'" [attr.aria-expanded]="!closed()" (click)="toggle()">
        {{ closed() ? '»' : '«' }}
      </button>
      @if (!closed()) {
        <div class="brand">Référentiel<br /><span>d'architecture</span></div>
        <a routerLink="/" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: true }">Accueil</a>
        <!-- Un export statique n'a pas de serveur pour chercher : la recherche n'y est pas proposée. -->
        @if (!session.statique()) { <div class="find"><app-object-search placeholder="Rechercher un objet" (picked)="open($event)" (all)="openAll($event)" /></div> }

        <div class="group">Référentiel</div>
        @if (live()) {
          <a routerLink="/referentiel" [class.on]="objectsActive()">Tous les objets</a>
        }
        @if (session.shows('capacites')) { <a routerLink="/capacites" routerLinkActive="on">Capacités</a> }
        @if (session.shows('chaines')) { <a routerLink="/chaines" routerLinkActive="on">Chaînes et processus</a> }
        @if (session.shows('applications')) { <a routerLink="/applications" routerLinkActive="on">Applications</a> }
        @if (session.shows('donnees')) { <a routerLink="/donnees" routerLinkActive="on">Données</a> }
        @if (session.shows('flux')) { <a routerLink="/flux" routerLinkActive="on">Flux</a> }
        @if (!session.business() || session.apercu()?.pointDeVue?.pages?.includes('infrastructure')) { @if (session.shows('infrastructure')) { <a routerLink="/infrastructure" routerLinkActive="on">Infrastructure</a> } }
        @if (session.shows('vues')) { <a routerLink="/vues" routerLinkActive="on">Cartographies</a> }

        @if (session.shows('portefeuille') || session.shows('projets') || showsDashboards()) { <div class="group">Analyser et décider</div>
        @if (live()) { <a routerLink="/impact" routerLinkActive="on">Analyse d’impact</a> } }
        @if (showsDashboards()) { <a routerLink="/tableaux" routerLinkActive="on">Tableaux de bord</a> }
        @if (session.shows('portefeuille')) { <a routerLink="/portefeuille" routerLinkActive="on">Portefeuille</a> }
        @if (session.shows('projets')) { <a routerLink="/projets" routerLinkActive="on">Projets</a> }

        @if (!session.apercu()) { <div class="group">Tenir à jour</div> }
        <!-- Mes saisies (maquette du 27/11) : compteur des seules saisies refusées, comme « À valider » pour le valideur. -->
        @if (session.can('contributeur')) { <a routerLink="/mes-saisies" routerLinkActive="on">Mes saisies@if (refused() > 0) { <span class="count bad" aria-label="saisies refusées">{{ refused() }}</span> }</a> }
        <!-- Droit serveur : AccessRules.cs, écriture sous /api/validation → valideur. -->
        @if (session.can('valideur')) { <a routerLink="/validations" routerLinkActive="on">À valider@if (toValidate() > 0) { <span class="count" aria-label="objets à valider">{{ toValidate() }}</span> }</a> }
        @if (session.shows('qualite')) { <a routerLink="/qualite" routerLinkActive="on">Qualité</a> }
        <!-- Droit serveur : AccessRules.cs, écriture sous /api/import/drawio → contributeur. -->
        @if (session.can('contributeur')) { <a routerLink="/import-drawio" routerLinkActive="on">Importer un dessin</a> }

        <!-- Premier onglet permis : le Journal (lecture sous /api/journal → valideur) ; les autres, /api/admin → administrateur. -->
        @if (session.can('valideur')) {
          <a class="admin" routerLink="/administration" [class.on]="inAdmin()">Administration</a>
        }
        @if (session.user(); as u) {
          <div class="me">
            <div class="who">{{ u.name }}</div>
            <div class="role">{{ u.role }}</div>
            @if (session.mode() !== 'ouvert' && !session.statique() && !session.apercu()) {
              <a routerLink="/compte" routerLinkActive="on">Mon compte</a>
              <button type="button" class="link" (click)="logout()">Se déconnecter</button>
            }
          </div>
        }
        <div class="foot">@if (version()) { Version {{ version() }} }</div>
      }
    </nav>
    }
    <main>
      @if (session.mode() === 'ouvert') { <div class="open-banner">Mode ouvert : aucune authentification</div> }
      @if (session.accountsToReview(); as n) {
        <div class="open-banner" role="status">Ancien état du dossier repris : {{ n }} compte{{ n > 1 ? 's' : '' }} à revoir avant de rouvrir l'accès. <a routerLink="/utilisateurs">Revoir les comptes</a></div>
      }
      <app-view-banner />
      @if (projection.etat; as e) {
        <div class="projected" role="status">
          <span>SI projeté : <b>{{ e.label }}</b>. Lecture seule.</span>
          <label class="change">Changer
            <select (change)="choose($any($event.target).value)" aria-label="SI regardé">
              <ng-container [ngTemplateOutlet]="stateOptions" />
            </select>
          </label>
          @if (projection.summary(); as s) {
            <details>
              <summary>{{ count(s, 'ajouté') }} ajouté(s), {{ count(s, 'modifié') }} modifié(s), {{ count(s, 'retiré') }} retiré(s)@if (s.issues.length) {, <span class="issue">{{ s.issues.length }} point(s) à revoir</span>}</summary>
              <div>
                @for (i of s.issues; track $index) { <p class="small issue">{{ i.message }}</p> }
                <table>
                  <tr><th>Changement</th><th>Élément</th><th>Type</th></tr>
                  @for (i of s.items; track i.id) {
                    <tr><td>{{ i.mark }}</td><td>@if (i.kind === 'objet' && i.mark !== 'retiré') { <a [routerLink]="['/objets', i.id]">{{ i.name }}</a> } @else { {{ i.name }} }</td><td class="small">{{ i.typeLabel }}</td></tr>
                  }
                </table>
              </div>
            </details>
            <a [routerLink]="['/projets', s.scenario.projectId]">Voir le projet</a>
          }
          @if (projection.error()) { <span class="issue">{{ projection.error() }}</span> }
          <button type="button" class="ghost" (click)="projection.leave()">Revenir à l'existant</button>
        </div>
      } @else if (session.user() && states() === null) {
        <div class="regarde"><label>SI regardé : <select disabled><option>Chargement des scénarios…</option></select></label></div>
      } @else if (session.user() && states()!.length > 0) {
        <div class="regarde">
          <label>SI regardé :
            <select (change)="choose($any($event.target).value)">
              <ng-container [ngTemplateOutlet]="stateOptions" />
            </select>
          </label>
        </div>
      }
      <ng-template #stateOptions>
        <option value="" [selected]="!projection.etat">Aujourd'hui (existant)</option>
        @for (s of states() ?? []; track s.scenarioId) {
          <optgroup [label]="s.projectName + ' · ' + s.scenarioName + (s.status === 'Brouillon' ? ' (brouillon)' : '')">
            @for (st of s.steps; track st.id) {
              <option [value]="s.scenarioId + ':' + st.id" [selected]="projection.etat?.stepId === st.id">{{ st.order }}. {{ st.name }}</option>
            }
          </optgroup>
        }
      </ng-template>
      <!-- En-tête imprimé (charte §8) : référentiel, date et heure, SI regardé quand ce n'est pas l'existant. -->
      <div class="print-head" aria-hidden="true">Référentiel d'architecture · imprimé le {{ printedAt() }}@if (projection.etat; as e) { · SI regardé : {{ e.label }} }</div>
      @if (returnTo(); as back) {
        <nav class="return-path" aria-label="Retour au contexte">
          <a [routerLink]="back.link">← {{ back.label }}</a>
          <span aria-hidden="true">/</span><span>{{ back.current }}</span>
        </nav>
      }
      <router-outlet />
    </main>
  `,
})
export class App {
  private router = inject(Router);
  private api = inject(Api);
  live = computed(() => !this.session.apercu() && !this.session.statique());
  objectsActive = signal(false);
  private trail: Visit[] = [];
  returnTo = signal<{ link: ReturnType<Router['parseUrl']>; label: string; current: string } | null>(null);

  private remember(url: string): void {
    const path = url.split(/[?#]/)[0];
    const current = visit(path, url, this.router.parseUrl(url).queryParams['objet']);
    const previous = this.trail.at(-1);
    this.objectsActive.set(path === '/referentiel' || path.startsWith('/objets/'));
    this.trail = advance(this.trail, current);
    const origin = this.trail.at(-2);
    const detail = /^\/(objets|parcours|processus|portefeuille)\//.test(path) || path === '/impact';
    const fallback = path.startsWith('/objets/') && this.live() ? visit('/referentiel', '/referentiel') :
      path.startsWith('/processus/') && this.session.shows('chaines') ? visit('/chaines', '/chaines') :
      path.startsWith('/portefeuille/') && this.session.shows('portefeuille') ? visit('/portefeuille', '/portefeuille') : null;
    const back = origin ?? fallback;
    this.returnTo.set(detail && back ? { link: this.router.parseUrl(back.url), label: back.label, current: current.label } : null);
    if (previous && previous.key !== current.key && !url.includes('#')) window.scrollTo(0, 0);
  }
  session = inject(Session);
  /** U21 : au « tout », les onglets de tous les points de vue ; dans une vue, si son point de vue a une page ; jamais au « métier » (012). */
  showsDashboards(): boolean {
    return this.session.apercu() ? this.session.shows('tableaux') : !this.session.business();
  }
  projection = inject(ProjectionState);
  /** Étapes des scénarios visibles, proposées au sélecteur d'état ; null tant que le premier chargement n'a pas répondu. */
  states = signal<any[] | null>(null);
  /** Page d'administration ouverte : l'entrée « Administration » est active. */
  inAdmin = signal(false);
  /** Objets proposés et en attente de validation, affichés à côté de « Validations ». Relu à chaque navigation. */
  toValidate = signal(0);
  refused = signal(0);
  /** Version livrée, lue auprès du serveur : utile au support (« quelle version avez-vous ? »). */
  release = signal('');
  /** « 0.15.50 · e8ef4eb » : le PO voit sur quel commit il essaie (« modifié » : arbre non commité, à ne pas essayer). Le
   *  commit vient de la session (revue de Colbert : /api/health, lisible sans session, ne le donne pas). */
  version = computed(() => { const c = this.session.construction(); return this.release() && c ? `${this.release()} · ${c}` : this.release(); });
  /** Menu replié en rail : la place gagnée va aux vues et aux tableaux. */
  private nav = inject(NavState);

  /**
   * Touche F (EV-09, maquette §4) : plein écran du navigateur et menu replié, pour projeter ; F ou Échap en sortent. Ignorée
   * dans un champ de saisie, une liste ou une zone de texte (réserve de Colbert), et avec une touche de modification.
   */
  onKey(e: KeyboardEvent): void {
    if ((e.key !== 'f' && e.key !== 'F') || e.ctrlKey || e.metaKey || e.altKey) return;
    const t = e.target as HTMLElement | null;
    if (t?.closest?.('input, textarea, select, [contenteditable="true"]')) return;
    e.preventDefault();
    if (document.fullscreenElement) document.exitFullscreen?.().catch(() => {});
    else document.documentElement.requestFullscreen?.().catch(() => {});
  }

  /** Plein écran : le menu replié en rail ; à la sortie, il revient au choix de l'utilisateur. */
  onFullscreen(): void {
    this.nav.force(!!document.fullscreenElement);
  }
  closed = this.nav.closed;

  /** Date de l'impression, posée au moment où le navigateur imprime. */
  printedAt = signal('');

  constructor() {
    const stamp = () => {
      const now = new Date();
      this.printedAt.set(`${now.toLocaleDateString('fr-FR')} à ${now.toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' })}`);
    };
    stamp();
    window.addEventListener('beforeprint', stamp);
    // Au démarrage la session arrive après la première navigation : on relit le compteur dès qu'un utilisateur est connu.
    effect(() => {
      this.session.user();
      untracked(() => this.refreshCount());
      untracked(() => this.refreshStates());
    });
    // Une écriture sans navigation (tiroir de la vue en couloirs) : les compteurs se relisent aussi.
    effect(() => {
      if (this.api.writes() > 0) untracked(() => this.refreshCount());
    });
    this.router.events.subscribe((e) => {
      if (e instanceof NavigationEnd) {
        this.remember(e.urlAfterRedirects);
        this.inAdmin.set(isAdminUrl(e.urlAfterRedirects));
        this.nav.navigated();
        this.refreshCount();
        this.refreshStates();
      }
    });
    this.api.get('/health').then((h) => this.release.set(h.version)).catch(() => undefined);
  }

  private async refreshCount(): Promise<void> {
    // Tant que le mot de passe temporaire n'est pas changé, le serveur refuse tout sauf la page du compte.
    if (!this.session.can('contributeur') || this.session.user()?.mustChangePassword) return;
    try {
      this.refused.set((await this.api.get('/mes-saisies')).refused?.length ?? 0);
    } catch {
      /* le compteur est un confort : une erreur ne doit rien bloquer */
    }
    // Le compteur « À valider » : même seuil que le serveur (AccessRules.cs, /api/validation → valideur).
    if (!this.session.can('valideur')) return;
    try {
      this.toValidate.set((await this.api.get('/summary')).toValidate ?? 0);
    } catch {
      /* le compteur est un confort : une erreur ne doit rien bloquer */
    }
  }

  private async refreshStates(): Promise<void> {
    if (!this.session.user()) return;
    // Mot de passe temporaire : le serveur refuse tout sauf le compte ; pas de bandeau.
    if (this.session.user()?.mustChangePassword) return this.states.set([]);
    // Lecteur « métier » : les trajectoires lui sont fermées (décision 012) ; ne pas les demander (revue du 28/11 : un 403
    // par page dans la console).
    if (this.session.business()) return this.states.set([]);
    try {
      this.states.set(await this.api.get('/trajectoires/etats'));
    } catch {
      /* le sélecteur est un confort : en cas d'erreur, le bandeau disparaît */
      if (this.states() === null) this.states.set([]);
    }
  }

  choose(value: string): void {
    if (!value) return this.projection.leave();
    const [scenarioId, stepId] = value.split(':');
    const s = (this.states() ?? []).find((x) => x.scenarioId === scenarioId);
    const st = s?.steps.find((x: any) => x.id === stepId);
    this.projection.enter(scenarioId, stepId, `${s.projectName} › ${s.scenarioName} › ${st.name}`);
  }

  count(s: { items: { mark: string }[] }, mark: string): number {
    return s.items.filter((i) => i.mark === mark).length;
  }

  toggle(): void {
    this.nav.toggle();
  }

  logout(): void {
    this.session.logout();
  }

  open(o: Brief): void {
    this.router.navigate(['/objets', o.id]);
  }

  openAll(text: string): void {
    this.router.navigate(['/referentiel'], { queryParams: { q: text } });
  }
}
