import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Api } from './api';
import { Unsaved } from './unsaved';

/** Rôles de l'outil, du moins au plus habilité (exigence EF-50). */
export type Role = 'lecteur' | 'contributeur' | 'valideur' | 'administrateur';
export const ROLES: Role[] = ['lecteur', 'contributeur', 'valideur', 'administrateur'];

export type AuthMode = 'local' | 'entra' | 'ouvert';

export interface SessionUser {
  login: string;
  name: string;
  role: Role;
  mustChangePassword: boolean;
  /** Accès en lecture (décision 012) : « metier » = sans l'infrastructure. Affichage seulement, le serveur filtre. */
  readScope?: 'tout' | 'metier';
}

interface SessionPayload {
  mode: AuthMode;
  setupRequired: boolean;
  authenticated: boolean;
  user: SessionUser | null;
  csrfToken: string | null;
  construction?: string | null;
  apercu?: Preview | null;
  comptesARevoir?: number;
  /** Export statique (029, sortie B) : sa date, et l'organisation du périmètre, s'il y en a une. */
  statique?: { date: string; organisation: string | null; restreinte: boolean } | null;
}

/** Aperçu en cours (029, sortie A) : le point de vue et l'organisation du périmètre, s'il y en a une. */
export interface Preview { pointDeVue: { key: string; label: string; restricted: boolean; pages: string[] }; organisation: string | null; projet?: string | null; projetNom?: string | null; }

/**
 * Utilisateur connecté et ce que son rôle autorise. Les écrans s'en servent pour masquer ce qu'il ne peut pas faire ;
 * le contrôle qui fait foi reste celui du serveur. L'état vient de GET /api/auth/session, chargé au démarrage.
 */
@Injectable({ providedIn: 'root' })
export class Session {
  private unsaved = inject(Unsaved);
  private api = inject(Api);
  private router = inject(Router);

  readonly user = signal<SessionUser | null>(null);
  readonly mode = signal<AuthMode>('local');
  readonly setupRequired = signal(false);
  /** Comptes revenus avec un ancien état du dossier (043), à confirmer par un administrateur. */
  readonly accountsToReview = signal(0);
  /** Commit de la construction (« e8ef4eb », « e8ef4eb modifié ») : rendu seulement avec une session. */
  readonly construction = signal<string | null>(null);
  /** Aperçu en cours : le bandeau permanent et le menu restreint en dépendent. */
  readonly apercu = signal<Preview | null>(null);
  /** Rôles dont aucun objet n'est dans le périmètre de la vue : leurs comptes disent « hors de cette vue ». */
  readonly horsVue = signal<string[]>([]);
  readonly statique = signal<{ date: string; organisation: string | null; restreinte: boolean } | null>(null);
  readonly role = computed<Role | null>(() => this.user()?.role ?? null);
  /** Vrai pour un compte « sans l'infrastructure » : l'écran retire ce qui serait vide par construction et le dit ailleurs. */
  readonly business = computed(() => this.user()?.readScope === 'metier');

  constructor() {
    // Session expirée en cours d'usage : on oublie l'utilisateur et on renvoie vers la connexion.
    this.api.onUnauthorized = () => {
      this.user.set(null);
      this.api.csrfToken = null;
      this.unsaved.release();
      this.router.navigate(['/connexion']);
    };
  }

  /** Où porte une réponse vide : une vue n'est pas le référentiel (« une absence doit se dire », maquette de Camille). */
  where(): string {
    return this.apercu() ? 'dans cette vue' : 'dans le référentiel';
  }

  /** Vrai si la page fait partie du menu : toujours hors aperçu ; en aperçu, seulement les pages du point de vue. */
  shows(page: string): boolean {
    const a = this.apercu();
    return !a || a.pointDeVue.pages.includes(page);
  }

  /** Vrai si le rôle de l'utilisateur vaut au moins le rôle demandé. */
  can(minimum: Role): boolean {
    const role = this.role();
    return role !== null && ROLES.indexOf(role) >= ROLES.indexOf(minimum);
  }

  /** Relit la session auprès du serveur (démarrage, après déconnexion, après changement de mot de passe). */
  async refresh(): Promise<void> {
    this.apply(await this.api.get<SessionPayload>('/auth/session'));
  }

  async login(login: string, password: string): Promise<void> {
    this.apply(await this.api.post<SessionPayload>('/auth/login', { login, password }));
  }

  async logout(): Promise<void> {
    if (!this.unsaved.discard()) return;
    await this.api.post('/auth/logout', {});
    await this.refresh();
    this.router.navigate(['/connexion']);
  }

  private apply(payload: SessionPayload): void {
    this.mode.set(payload.mode);
    this.setupRequired.set(payload.setupRequired);
    this.accountsToReview.set(payload.comptesARevoir ?? 0);
    this.construction.set(payload.construction ?? null);
    this.apercu.set(payload.apercu ?? null);
    this.statique.set(payload.statique ?? null);
    this.user.set(payload.authenticated ? payload.user : null);
    this.api.csrfToken = payload.csrfToken;
  }
}
