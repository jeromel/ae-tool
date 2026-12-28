import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Role, Session } from '../session';
import { Api } from '../api';
import { readText, writeText } from '../prefs';

interface Entry {
  label: string; where: string; to: string; question?: string; profiles: string[];
  /** Rôle minimal pour voir la question ; `mine` : elle porte le compteur des saisies refusées. */
  role?: Role; params?: Record<string, string>; mine?: boolean;
}

const PROFILES: { key: string; label: string; role?: string }[] = [
  { key: 'direction', label: 'Direction et DSI' },
  { key: 'projet', label: 'Chef de projet' },
  { key: 'architecte', label: 'Architecte' },
  { key: 'exploitation', label: 'Exploitation' },
  { key: 'securite', label: 'RSSI et sécurité' },
  { key: 'metier', label: 'Métier' },
  // Maquette « Mes saisies » §4 : visible seulement pour qui a le rôle de contributeur.
  { key: 'contributeur', label: 'Contributeur', role: 'contributeur' },
];

/** Les questions auxquelles l'outil répond. Chacune mène à un espace, réglé sur la bonne question. */
const ENTRIES: Entry[] = [
  { label: 'Déclarer une nouvelle application', where: 'Nouvel objet', to: '/objets/nouveau', profiles: ['contributeur'], role: 'contributeur', params: { role: 'application' } },
  { label: 'Où en sont mes saisies ?', where: 'Mes saisies', to: '/mes-saisies', profiles: ['contributeur'], role: 'contributeur', mine: true },
  { label: 'Corriger une fiche', where: 'Tous les objets', to: '/referentiel', profiles: ['contributeur'], role: 'contributeur' },
  { label: 'Quelles applications soutiennent chaque domaine métier ?', where: 'Capacités → Domaines métier', to: '/capacites', params: { vue: 'domaines' }, profiles: ['direction', 'metier', 'architecte', 'projet'] },
  { label: 'Que maintenir, moderniser, tolérer ou éliminer ?', where: 'Portefeuille', to: '/portefeuille', profiles: ['direction', 'architecte'] },
  { label: 'Quelles applications ne sont pas encore notées ?', where: 'Portefeuille', to: '/portefeuille', question: 'non-notees', profiles: ['architecte'] },
  { label: 'Quelles capacités n\'ont aucune application ?', where: 'Capacités', to: '/capacites', question: 'non-couvertes', profiles: ['direction', 'metier', 'architecte'] },
  { label: 'Où y a-t-il des doublons applicatifs possibles ?', where: 'Capacités', to: '/capacites', question: 'doublons', profiles: ['direction', 'architecte'] },
  { label: 'Que change ce projet et qui est concerné ?', where: 'Projets', to: '/projets', profiles: ['projet', 'architecte', 'direction', 'metier', 'exploitation'] },
  { label: 'Si cet élément tombe ou change, qu\'est-ce qui est touché ?', where: 'Analyse d\'impact', to: '/impact', profiles: ['exploitation', 'projet', 'architecte', 'securite'] },
  { label: 'Quelles applications échangent le plus ?', where: 'Applications', to: '/applications', question: 'echanges', profiles: ['projet', 'architecte'] },
  { label: 'Qu\'est-ce qui porte le plus d\'applications ?', where: 'Infrastructure', to: '/infrastructure', question: 'portant', profiles: ['exploitation'] },
  { label: 'Quels flux n\'ont pas de protocole renseigné ?', where: 'Flux', to: '/flux', question: 'sans-protocole', profiles: ['exploitation', 'architecte', 'securite'] },
  { label: 'Où circule une donnée et qui l’utilise ?', where: 'Données → Voir la circulation', to: '/donnees', profiles: ['metier', 'architecte', 'securite', 'exploitation'] },
  { label: 'Quelles données sont personnelles ou sensibles ?', where: 'Registre des données', to: '/donnees-personnelles', profiles: ['securite', 'metier'] },
  { label: 'Quels risques de sécurité examiner ?', where: 'Tableau de bord sécurité', to: '/tableaux/securite', profiles: ['securite', 'direction'] },
  { label: 'Quelles données sont liées au plus grand nombre d’applications ?', where: 'Données', to: '/donnees', question: 'partagees', profiles: ['metier', 'architecte'] },
  { label: 'Que manque-t-il dans le référentiel ?', where: 'Qualité du référentiel', to: '/qualite', profiles: ['architecte'] },
];

@Component({
  imports: [RouterLink, DatePipe],
  template: `
    <h1>{{ data()?.modelName ?? 'Référentiel d\\'architecture' }}</h1>
    <div class="tools shortcuts">
      @if (!session.apercu() && !session.statique()) {
        <a class="btn" routerLink="/referentiel">Tous les objets</a>
        <a class="btn ghost" routerLink="/impact">Analyser un impact</a>
        @if (session.can('contributeur')) { <a class="btn ghost" routerLink="/objets/nouveau">Nouvel objet</a> }
      }
      @if (session.shows('projets')) { <a class="btn ghost" routerLink="/projets">Projets</a> }
      @if (!session.business() && !session.apercu()) { <a class="btn ghost" routerLink="/tableaux">Tableaux de bord</a> }
    </div>
    @if (todo(); as t) {
      <!-- 032 §2 point 1 : une seule ligne en tête, pour qui peut modifier ; absente d'une vue. -->
      <p class="note todo">{{ t.total }} point{{ t.total > 1 ? 's' : '' }} à traiter : {{ todoLine(t) }} · <a routerLink="/a-traiter">Ouvrir la liste</a></p>
    }
    @if (data(); as d) {
      <!-- Référentiel vide (inventaire des liens, F4) : un seul geste, aucune question qui mènerait à une page vide. -->
      @if (d.objects === 0) {
        <div class="note">Le référentiel est vide. Commencez par une fiche ou une source existante.
          @if (session.can('administrateur')) {
            <!-- EV-19, décision 022 point 7 : l'exe portable porte Hydréane ; il se charge à la demande, jamais au démarrage. -->
            @if (example()) { <button type="button" [disabled]="loading()" (click)="loadExample()">@if (loading()) { Chargement… } @else { Charger l'exemple Hydréane }</button> ou }
            <a class="btn" [class.ghost]="example()" routerLink="/imports">Importer un modèle Archi</a>
            @if (exampleError()) { <p class="bad" role="alert">{{ exampleError() }}</p> }
          }
          @else { @if (session.can('contributeur')) { Créez une première fiche avec « Nouvel objet ». }
            @else { Demandez à un contributeur de créer les premières fiches. } }
        </div>
      } @else {
      <div class="tools">
        <h2 style="margin:0">Que souhaitez-vous comprendre ou décider ?</h2>
        <label>Je suis
          <select (change)="setProfile($any($event.target).value)">
            @for (p of profilesFor(); track p.key) { <option [value]="p.key" [selected]="profile() === p.key">{{ p.label }}</option> }
          </select>
        </label>
        <span class="muted small">Le profil organise les questions sans modifier vos droits.</span>
      </div>

      <div class="entries">
        @for (e of mine(); track e.label) {
          <a class="entry main" [routerLink]="e.to" [queryParams]="paramsOf(e)"><b>{{ e.label }}</b><span>{{ e.where }}</span>@if (e.mine && refused() > 0) { <span class="refused"><span class="ico-warn" aria-hidden="true"></span>{{ refused() }} refusée{{ refused() > 1 ? 's' : '' }}</span> }</a>
        }
      </div>
      @if (others().length) {
        <details class="other"><summary>Autres questions ({{ others().length }})</summary>
        <div class="entries">
          @for (e of others(); track e.label) {
            <a class="entry" [routerLink]="e.to" [queryParams]="paramsOf(e)"><b>{{ e.label }}</b><span>{{ e.where }}</span>@if (e.mine && refused() > 0) { <span class="refused"><span class="ico-warn" aria-hidden="true"></span>{{ refused() }} refusée{{ refused() > 1 ? 's' : '' }}</span> }</a>
          }
        </div>
        </details>
      }

      <div class="stats">
        <a class="stat" routerLink="/referentiel"><b>{{ d.objects }}</b><span>objets du référentiel</span></a>
        <div class="stat"><b>{{ d.relationships }}</b><span>relations</span></div>
        <a class="stat" routerLink="/vues"><b>{{ d.diagrams }}</b><span>cartographies</span></a>
        <a class="stat" routerLink="/projets"><b>{{ d.projects }}</b><span>projets</span></a>
        <a class="stat" routerLink="/portefeuille"><b>{{ d.applications }}</b><span>applications notées</span></a>
      </div>
      <div class="row">
        <div class="card">
          <h2>Objets par couche</h2>
          <table>
            @for (l of d.layers; track l.key) {
              @if (l.count > 0) {
                <tr>
                  <td style="width: 210px"><a routerLink="/referentiel" [queryParams]="{ couche: l.key }">{{ l.label }}</a></td>
                  <td class="num" style="width: 60px"><b>{{ l.count }}</b></td>
                  <td class="muted small">
                    @for (t of l.types; track t.key; let last = $last) { <a routerLink="/referentiel" [queryParams]="{couche:l.key,type:t.key}">{{ t.label }} ({{ t.count }})</a>{{ last ? '' : ', ' }} }
                  </td>
                </tr>
              }
            }
          </table>
        </div>
        @if (d.journal) {
          <div class="card" style="max-width: 420px">
            <h2>Dernières opérations</h2>
            @for (j of d.journal; track $index) {
              <div class="small" style="margin-bottom: 6px"><span class="muted">{{ j.at | date: 'dd/MM HH:mm' }}, {{ j.user }}</span><br />{{ j.action }}</div>
            } @empty {
              <span class="muted">Aucune opération.</span>
            }
          </div>
        }
      </div>

      }
    }
  `,
  styles: `
    .shortcuts { margin: 10px 0 }
    .other { margin: 10px 0 14px }
    .other summary { cursor:pointer; font-weight:700; color:var(--accent); margin-bottom:8px }
    .entries { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(100%, 285px), 1fr)); gap: 10px; }
    @media(min-width:1800px) { .entries { grid-template-columns:repeat(6,minmax(0,1fr)) } }
    .entry { display: flex; flex-direction: column; gap: 4px; padding: 10px 12px; background: var(--card); border: 1px solid var(--line); border-left: 4px solid var(--line);
      border-radius: 12px; text-decoration: none; color: var(--ink); }
    .entry.main { border-left-color: var(--accent); justify-content:space-between; min-height:86px; padding:12px }
    .entry.main span:first-of-type { color:var(--accent-fort); font-weight:650 }
    .entry:hover { background: var(--accent-soft); }
    .entry b { font-family: var(--display); font-size: 1rem; font-weight: 800; line-height: 1.25; }
    .entry span { font-size: 12.5px; color: var(--muted); }
    .entry span.refused { color: var(--bad); font-weight: 600; }
  `,
})
export class HomePage {
  private api = inject(Api);
  session = inject(Session);
  /** Sans l'infrastructure, une question qui y mène ouvrirait un espace vide : elle disparaît (maquette périmètre, §2). */
  private entries = computed(() => ENTRIES.filter(e => {
    if (e.role && !this.session.can(e.role)) return false;
    if (this.session.business() && ['/infrastructure', '/tableaux/securite'].includes(e.to)) return false;
    if (this.session.apercu() || this.session.statique()) return this.session.shows(e.to.slice(1)) && !e.role;
    return true;
  }));
  /** Le profil Contributeur n'est proposé qu'à qui a ce rôle. */
  profilesFor = computed(() => PROFILES.filter((p) => !p.role || this.session.can(p.role as Role)));
  /** Saisies refusées : la question « Où en sont mes saisies ? » porte le compteur, quel que soit le profil (§4). */
  refused = signal(0);
  data = signal<any>(null);
  /** L'exemple incorporé est là (exe portable) et le référentiel est vide. */
  example = signal(false);
  loading = signal(false);
  exampleError = signal('');
  profiles = PROFILES;
  profile = signal(readText('profil', 'architecte'));
  mine = computed(() => this.entries().filter((e) => e.profiles.includes(this.profile())));
  others = computed(() => this.entries().filter((e) => !e.profiles.includes(this.profile())));

  async loadExample() {
    this.loading.set(true);
    this.exampleError.set('');
    try {
      await this.api.post('/import/exemple', {});
      this.example.set(false);
      this.data.set(await this.api.get('/summary'));
    } catch (e) {
      this.exampleError.set((e as Error).message);
    } finally {
      this.loading.set(false);
    }
  }

  todo = signal<{ total: number; groups: { key: string; label: string; count: number; inTotal?: boolean }[] } | null>(null);
  /** Une seule ligne en tête de l'Accueil (forme de Camille) : « 2 applications arrêtées encore hébergées · 5 à reporter dans Archi ». */
  todoLine(t: { groups: { key: string; label: string; count: number; inTotal?: boolean }[] }): string {
    const words: Record<string, string> = {
      'fins-de-support': 'fins de support à 12 mois', 'arretees-hebergees': 'applications arrêtées encore hébergées',
      'a-decider': 'à décider après import', 'a-reporter': 'à reporter dans Archi', 'depart-referent': 'départs de référent',
      'pas-revus': 'applications pas revues depuis 12 mois', 'preuves-perimees': 'preuves de plus de 12 mois',
    };
    return t.groups.filter((g) => g.count > 0 && g.inTotal !== false).map((g) => `${g.count} ${words[g.key] ?? g.label}`).join(' · ');
  }

  constructor() {
    this.api.get('/summary').then((d) => this.data.set(d));
    if (this.session.can('administrateur')) this.api.get('/import/exemple').then((x) => this.example.set(!!x.available && !!x.empty)).catch(() => {});
    if (this.session.can('contributeur') && !this.session.business() && !this.session.statique())
      this.api.get('/a-traiter').then((t) => this.todo.set(t.total > 0 ? t : null)).catch(() => {});
    if (this.session.can('contributeur')) this.api.get('/mes-saisies').then((m) => this.refused.set(m.refused?.length ?? 0)).catch(() => {});
  }

  paramsOf(e: Entry): Record<string, string> {
    return e.params ?? (e.question ? { question: e.question } : {});
  }

  setProfile(key: string): void {
    this.profile.set(key);
    writeText('profil', key);
  }
}
