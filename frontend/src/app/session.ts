import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Api } from './api';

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
}

/**
 * Utilisateur connecté et ce que son rôle autorise. Les écrans s'en servent pour masquer ce qu'il ne peut pas faire ;
 * le contrôle qui fait foi reste celui du serveur. L'état vient de GET /api/auth/session, chargé au démarrage.
 */
@Injectable({ providedIn: 'root' })
export class Session {
  private api = inject(Api);
  private router = inject(Router);

  readonly user = signal<SessionUser | null>(null);
  readonly mode = signal<AuthMode>('local');
  readonly setupRequired = signal(false);
  /** Commit de la construction (« e8ef4eb », « e8ef4eb modifié ») : rendu seulement avec une session. */
  readonly construction = signal<string | null>(null);
  readonly role = computed<Role | null>(() => this.user()?.role ?? null);
  /** Vrai pour un compte « sans l'infrastructure » : l'écran retire ce qui serait vide par construction et le dit ailleurs. */
  readonly business = computed(() => this.user()?.readScope === 'metier');

  constructor() {
    // Session expirée en cours d'usage : on oublie l'utilisateur et on renvoie vers la connexion.
    this.api.onUnauthorized = () => {
      this.user.set(null);
      this.api.csrfToken = null;
      this.router.navigate(['/connexion']);
    };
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
    await this.api.post('/auth/logout', {});
    await this.refresh();
    this.router.navigate(['/connexion']);
  }

  private apply(payload: SessionPayload): void {
    this.mode.set(payload.mode);
    this.setupRequired.set(payload.setupRequired);
    this.construction.set(payload.construction ?? null);
    this.user.set(payload.authenticated ? payload.user : null);
    this.api.csrfToken = payload.csrfToken;
  }
}
