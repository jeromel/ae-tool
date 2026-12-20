import { Injectable, signal } from '@angular/core';
import { appUrl } from './app-url';
import { isStatic, readStatic } from './static-data';

/** Message affiché quand le serveur refuse une action faute de rôle suffisant. */
const DENIED = 'Votre rôle ne permet pas cette action.';

/** Erreur renvoyée par le serveur : le message, et la liste des problèmes quand le serveur en détaille (valeurs de propriétés invalides). */
export class ApiError extends Error {
  constructor(message: string, readonly problems: string[] = [], readonly status?: number) {
    super(message);
  }
}

/** Accès à l'API REST. Volontairement basé sur fetch : aucune bibliothèque tierce. */
@Injectable({ providedIn: 'root' })
export class Api {
  /**
   * Relatif à la balise <base> : l'outil marche aussi publié sous un sous-chemin (« /outil-AE/ » derrière nginx), la page
   * étant construite avec ce chemin pour base.
   */
  private readonly base = 'api';
  /** Jeton CSRF de la session courante, renvoyé sur chaque écriture. Renseigné par `Session`. */
  csrfToken: string | null = null;
  /**
   * Compte les écritures réussies. Le menu relit ses compteurs (« À valider », « Mes saisies ») quand il change : une saisie
   * faite sans changer de page (tiroir de la vue en couloirs, lot 3) y paraît aussitôt (constat de Camille, 02/12).
   */
  readonly writes = signal(0);
  /** Appelé quand le serveur répond 401 hors routes d'authentification (session expirée). Renseigné par `Session`. */
  onUnauthorized: (() => void) | null = null;
  /**
   * État du SI regardé : null pour l'existant, sinon une étape d'un scénario (« scenario:etape »). Gardé pour la durée de
   * l'onglet ; toute lecture le transmet au serveur, qui répond alors sur le SI projeté, en lecture seule.
   */
  readonly etat: { scenarioId: string; stepId: string; label: string } | null = readEtat();

  get<T = any>(path: string): Promise<T> {
    return this.send<T>('GET', path);
  }

  put<T = any>(path: string, body: unknown): Promise<T> {
    return this.send<T>('PUT', path, JSON.stringify(body), 'application/json');
  }

  delete<T = any>(path: string): Promise<T> {
    return this.send<T>('DELETE', path);
  }

  post<T = any>(path: string, body: unknown): Promise<T> {
    return this.send<T>('POST', path, JSON.stringify(body), 'application/json');
  }

  /** Envoie un fichier tel quel (XML Archi, classeur Excel, métamodèle JSON). */
  upload<T = any>(path: string, file: File): Promise<T> {
    return this.send<T>('POST', path, file, 'application/octet-stream');
  }

  /** Relit un fichier servi par l'application (« Tout importer » : le fichier d'une source), avec son nom. */
  async file(path: string): Promise<File> {
    const response = await fetch(this.base + path);
    if (!response.ok) {
      let message = response.status === 403 ? DENIED : `Erreur ${response.status}`;
      try { message = (await response.json()).error ?? message; } catch { /* sans corps JSON */ }
      throw new ApiError(message);
    }
    const disposition = response.headers.get('Content-Disposition') ?? '';
    const star = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
    const name = star ? decodeURIComponent(star) : (/filename="?([^";]+)"?/i.exec(disposition)?.[1] ?? 'fichier');
    return new File([await response.blob()], name);
  }

  /** Écriture qui rend un fichier (export zippé d'une vue), avec le nom donné par le serveur. */
  async postForFile(path: string, body: unknown): Promise<File> {
    const headers: Record<string, string> = { 'Content-Type': 'application/json' };
    if (this.csrfToken) headers['X-CSRF-TOKEN'] = this.csrfToken;
    const response = await fetch(this.base + path, { method: 'POST', body: JSON.stringify(body), headers });
    if (!response.ok) {
      let message = response.status === 403 ? DENIED : `Erreur ${response.status}`;
      try { message = (await response.json()).error ?? message; } catch { /* sans corps JSON */ }
      throw new ApiError(message);
    }
    const disposition = response.headers.get('Content-Disposition') ?? '';
    const star = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1];
    const name = star ? decodeURIComponent(star) : (/filename="?([^";]+)"?/i.exec(disposition)?.[1] ?? 'vue.zip');
    return new File([await response.blob()], name);
  }

  url(path: string): string {
    return this.base + path;
  }

  private withEtat(method: string, path: string): string {
    if (!this.etat || method !== 'GET' || /^\/(scenarios|trajectoires|auth|users|admin|journal|metamodel|import|export|sources|validation)\b/.test(path)) return path;
    return path + (path.includes('?') ? '&' : '?') + 'etat=' + encodeURIComponent(this.etat.scenarioId + ':' + this.etat.stepId);
  }

  private async send<T>(method: string, path: string, body?: BodyInit, contentType?: string): Promise<T> {
    const headers: Record<string, string> = {};
    if (contentType) headers['Content-Type'] = contentType;
    if (method !== 'GET' && this.csrfToken) headers['X-CSRF-TOKEN'] = this.csrfToken;
    if (isStatic()) {
      // Refonte statique : lecture seule, réponses calculées d'avance par jalon.
      if (method !== 'GET') throw new ApiError('Lecture seule : ce site est publié sans serveur.');
      const found = await readStatic(path, this.etat ? this.etat.scenarioId + '~' + this.etat.stepId : 'existant');
      if (found === null) throw new ApiError('Erreur 404');
      return found as T;
    }
    const response = await fetch(this.base + this.withEtat(method, path), { method, body, headers });
    if (!response.ok) {
      let message = response.status === 403 ? DENIED : `Erreur ${response.status}`;
      let problems: string[] = [];
      try {
        const body = await response.json();
        message = body.error ?? message;
        // Deux noms selon les routes : « problems » (valeurs de propriétés) et « errors » (matrice de transcodification).
        const details = body.problems ?? body.errors;
        problems = Array.isArray(details) ? details : [];
      } catch {
        /* réponse sans corps JSON */
      }
      // Un 401 sur la connexion elle-même est un échec d'identifiants, pas une session expirée.
      if (response.status === 401 && !path.startsWith('/auth/')) this.onUnauthorized?.();
      throw new ApiError(message, problems, response.status);
    }
    if (method !== 'GET' && !path.startsWith('/auth/') && !path.endsWith('/simulation')) this.writes.update((n) => n + 1);
    return response.status === 204 ? (undefined as T) : response.json();
  }
}

export interface Brief {
  icon?: string | null;
  id: string;
  name: string;
  typeKey: string;
  typeLabel: string;
  layer: string;
  layerLabel: string;
  source: string;
  status: string;
  owner: string | null;
  mark?: string | null;
}

export const SOURCE_LABELS: Record<string, string> = { archi: 'Archi', urba: 'Classeur urbanisation', saisie: 'Saisie', drawio: 'draw.io' };

const ETAT_KEY = 'ae.etat';

function readEtat(): { scenarioId: string; stepId: string; label: string } | null {
  try {
    const raw = sessionStorage.getItem(ETAT_KEY);
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null;
  }
}

/** Change l'état du SI regardé puis recharge l'interface : chaque écran relit alors ses données dans ce nouvel état. */
export function enterEtat(etat: { scenarioId: string; stepId: string; label: string } | null, goto?: string): void {
  try {
    if (etat) sessionStorage.setItem(ETAT_KEY, JSON.stringify(etat));
    else sessionStorage.removeItem(ETAT_KEY);
  } catch {
    /* stockage indisponible : l'état ne survivra pas au rechargement */
  }
  if (goto) location.assign(appUrl(goto));
  else location.reload();
}
