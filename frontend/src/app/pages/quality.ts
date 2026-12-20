import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../api';
import { Session } from '../session';
import { isIsolated, isOrphan } from '../space-filters';

interface MergePreview {
  error?: string;
  token: string;
  relations: number;
  occurrences: number;
  fields: string[];
  projects: string[];
  applied: boolean;
}

interface IdentityGroup {
  label: string;
  type: string;
  items: { id: string; name: string; source: string; refs: string[]; incoming: number; outgoing: number }[];
}

const CODE_LABELS: Record<string, string> = {
  'type-inconnu': 'Type inconnu',
  'type-archive': 'Type archivé',
  'propriete-obligatoire-absente': 'Propriété obligatoire absente',
  'valeur-hors-liste': 'Valeur hors liste',
  'valeur-nombre-invalide': 'Nombre invalide',
  'valeur-date-invalide': 'Date invalide',
  'valeur-booleen-invalide': 'Oui / non invalide',
  'relation-non-autorisee': 'Relation non autorisée',
};

/** Qualité du référentiel : ce qui manque pour que les espaces répondent, avec un lien vers chaque liste à traiter. */
@Component({
  imports: [RouterLink],
  styles: `
    .review-grid > .card { min-width:0; overflow:auto }
    summary { cursor:pointer; font-weight:700; color:var(--accent) }
    @media screen and (min-width:1450px) {
      .review-grid { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:12px; align-items:start; margin-bottom:12px }
      .review-grid > .card { margin:0; max-height:44vh }
    }
  `,
  template: `
    <h1>Qualité du référentiel</h1>
    <p class="lead">Vérifiez les données manquantes et leurs conséquences sur les analyses.</p>
    <details class="card">
      <summary>Doublons possibles · {{ identityError() ? 'Vérification indisponible' : identities()?.length ?? 'Vérification en cours…' }}</summary>
      @if (mergeMessage()) { <p role="status">{{ mergeMessage() }}</p> }
      @if (identityError()) {
        <p>Impossible de vérifier les fiches. <button class="btn" (click)="loadIdentities()">Réessayer</button></p>
      } @else if (identities(); as groups) {
        @if (groups.length) {
          <p>Ces fiches actives de même type partagent un nom ou un alias. Comparez les identifiants et les relations avant de conclure. Aucune fusion automatique.</p>
          <label>Rechercher <input type="search" placeholder="Nom, type, code matériel…" (input)="identitySearch.set($any($event.target).value)" /></label>
          <div style="max-height:42vh; overflow:auto">
            @for (group of filteredIdentities(); track group) {
              <h3>{{ group.label }} · {{ group.type }}</h3>
              <table>
                <tr><th>Fiche</th><th>Source et références</th><th>Liens entrants</th><th>Liens sortants</th></tr>
                @for (item of group.items; track item.id) {
                  <tr>
                    <td><a [routerLink]="['/objets', item.id]">{{ item.name }}</a><br><small>{{ item.id }}</small></td>
                    <td>{{ item.source || 'Source inconnue' }} @for (ref of item.refs; track ref) { <div>{{ ref }}</div> }</td>
                    <td>{{ item.incoming }}</td><td>{{ item.outgoing }}</td>
                  </tr>
                }
              </table>
              @if (session.can('administrateur')) {
                @for (a of group.items; track a.id) {
                  @if (a.source === 'archi') {
                    @for (b of group.items; track b.id) {
                      @if (b.source !== 'archi' && b.refs.length) {
                        <button class="btn" [disabled]="merging()" (click)="reviewMerge(group,a.id,b.id)">
                          Examiner la fusion de {{ b.id }} vers {{ a.id }}
                        </button>
                      }
                    }
                  }
                }
                @if (pair(); as p) {
                  @if (p.group === group) {
                    <div class="note">
                      @if (p.review.error) { <p role="alert">{{ p.review.error }}</p> }
                      @else {
                        <p>Conserver <b>{{ p.keep }}</b> et archiver <b>{{ p.retire }}</b>. La fiche conservée repassera en validation. Transférer la référence externe, les autres noms, la provenance et les champs complémentaires.</p>
                        <p>{{ p.review.relations }} relation(s) et {{ p.review.occurrences }} occurrence(s) dans les vues à rediriger.</p>
                        @if (p.review.projects.length) {
                          <b>Références projet à rediriger</b>
                          <ul>@for (usage of p.review.projects; track $index) { <li>{{ usage }}</li> }</ul>
                        }
                        @for (field of p.review.fields; track $index) { <div>{{ field }}</div> }
                        <button class="btn" [disabled]="merging()" (click)="confirmMerge()">Confirmer la fusion</button>
                      }
                      <button class="btn" [disabled]="merging()" (click)="pair.set(null)">Annuler</button>
                    </div>
                  }
                }
              }
            } @empty { <p>Aucun groupe pour cette recherche.</p> }
          </div>
        } @else { <p>Aucun nom ou alias commun détecté entre fiches actives du même type, hors groupes dynamiques.</p> }
      }
    </details>
    <div class="review-grid">
    <div class="card">
      <h2>À traiter</h2>
      <table>
        <tr><th class="num">Nombre</th><th>Constat</th><th>Ce que cela empêche</th><th></th></tr>
        @for (t of todo(); track t.label) {
          <tr>
            <td class="num"><b [style.color]="t.count ? 'var(--bad)' : 'var(--ok)'">{{ t.count }}</b> <span class="muted small">/ {{ t.total }}</span></td>
            <td>{{ t.label }}</td><td class="muted">{{ t.effect }}</td>
            <td><a [routerLink]="t.to" [queryParams]="{ question: t.question }">Voir la liste</a></td>
          </tr>
        }
      </table>
    </div>
    @if (catalogue(); as cat) {
      @if (cat.hasCatalogue) {
        <div class="card" id="catalogue">
          <h2>Cohérence du catalogue des données et des flux</h2>
          <p class="muted small">Ce que le catalogue dit, comparé à lui-même et au modèle Archi. Rien n'est corrigé automatiquement, sauf le reclassement des partages, sur demande.</p>
          @if (cat.reliability.length) {
            <div class="stats" style="margin-bottom: 12px">
              @for (r of cat.reliability; track r.kind) {
                <div class="stat" [title]="r.verified + ' constaté(s) sur ' + r.total"><b>{{ pct(r.verified, r.total) }}</b><span>{{ r.kind }} constatés ({{ r.verified }} / {{ r.total }})</span></div>
              }
            </div>
          }
          @for (f of cat.findings; track f.code) {
            <details class="finding" style="border-top: 1px solid var(--line); padding: 8px 0">
              <summary><span class="chip" [class.bad]="f.severity === 'erreur'" [class.warn]="f.severity === 'avertissement'" [class.info]="f.severity === 'information'">{{ f.items.length }}</span> {{ f.title }}</summary>
              <p class="muted small" style="margin: 6px 0">{{ f.hint }}</p>
              <!-- Droit serveur : AccessRules.cs, écriture sous /api/catalogue → administrateur (refus par défaut). -->
              @if (f.code === 'partage-sans-sous-type' && session.can('administrateur')) {
                <p><button type="button" class="btn" [disabled]="busy()" (click)="reclass()">Reclasser en partages de fichiers</button></p>
              }
              <table>
                @for (i of f.items; track $index) {
                  <tr><td><a [routerLink]="['/parcours', i.id]">{{ i.label }}</a></td><td class="small muted">{{ i.detail }}</td></tr>
                }
              </table>
            </details>
          } @empty { <p class="muted">Aucune incohérence relevée.</p> }
          @if (message()) { <div class="note small" style="margin-top: 8px">{{ message() }}</div> }
        </div>
      }
    }
    @if (owners(); as o) {
      @if (o.groups.length) {
        <div class="card" id="responsables">
          <h2>Responsable métier sans organisation</h2>
          <p class="muted small">Le responsable de ces applications ou processus est écrit en texte. Ce texte ne désigne aucune organisation du référentiel, ou en désigne plusieurs : une vue « ce dont une organisation est responsable » ne les retient pas. Faites-en un autre nom de la bonne organisation : la vue les retiendra au calcul suivant.</p>
          <details>
            <summary>Examiner les responsables ({{ o.groups.length }})</summary>
          @for (g of o.groups; track g.text) {
            <div style="border-top: 1px solid var(--line); padding: 8px 0">
              <p style="margin: 0 0 6px"><b>« {{ g.text }} »</b>
                <span class="muted small">{{ g.matches > 1 ? 'désigne ' + g.matches + ' organisations' : 'ne désigne aucune organisation' }} :</span>
                @for (i of g.items; track i.objectId; let last = $last) { <a [routerLink]="['/objets', i.objectId]">{{ i.objectName }}</a><span class="muted small"> ({{ i.kind }})</span>@if (!last) {, } }
              </p>
              @if (session.can('contributeur')) {
                @if (o.organisations.length) {
                  <div class="tools" style="margin: 0">
                    <select [attr.aria-label]="'Organisation dont « ' + g.text + ' » est un autre nom'" (change)="pick(g.text, $any($event.target).value)">
                      <option value="">Organisation désignée par « {{ g.text }} »…</option>
                      @for (org of o.organisations; track org.id) { <option [value]="org.id">{{ org.name }}</option> }
                    </select>
                    <button type="button" [disabled]="busy() || !picked()[g.text]" (click)="alias(g.text)">Retenir comme autre nom</button>
                  </div>
                } @else {
                  <p class="muted small" style="margin: 0">Aucune organisation dans le référentiel : créez d'abord l'organisation (type Acteur), puis revenez ici.</p>
                }
              }
            </div>
          }
          </details>
          @if (aliasMessage()) { <div class="note small" role="status" style="margin-top: 8px">{{ aliasMessage() }}</div> }
        </div>
      }
    }
    <div class="card">
      <h2>Conformité au métamodèle</h2>
      @if (conformity(); as c) {
        @if (c.total === 0) {
          <p class="muted">Toutes les données respectent le métamodèle : types connus, propriétés obligatoires renseignées, valeurs et relations conformes.</p>
        } @else {
          <p class="muted">{{ c.total }} écart(s) entre les données et le métamodèle. Ils sont signalés sans bloquer la saisie ; cliquez sur une nature pour ne voir qu'elle.</p>
          <div class="questions">
            @for (s of c.summary; track s.code) {
              <button type="button" class="question" [attr.aria-pressed]="code() === s.code" (click)="code.set(code() === s.code ? '' : s.code)">
                {{ codeLabel(s.code) }} : <b>{{ s.count }}</b>
              </button>
            }
          </div>
          <div class="scroll" style="max-height: 360px">
            <table>
              <tr><th>Nature</th><th>Constat</th><th></th></tr>
              @for (i of issues(); track $index) {
                <tr>
                  <td><span class="chip" [class.bad]="i.severity === 'erreur'" [class.warn]="i.severity !== 'erreur'">{{ codeLabel(i.code) }}</span></td>
                  <td>{{ i.message }}</td>
                  <td class="actions">@if (i.kind === 'objet') { <a [routerLink]="['/objets', i.id]">Ouvrir la fiche</a> } @else { <span class="muted small">Relation</span> }</td>
                </tr>
              }
            </table>
          </div>
          @if (c.total > c.issues.length) { <p class="muted small">Les {{ c.issues.length }} premiers constats sur {{ c.total }} sont listés ; les effectifs ci-dessus portent sur tous.</p> }
        }
      } @else {
        <p class="muted">Chargement…</p>
      }
    </div>
    </div>
    <div class="card flush">
      <div class="tools"><h2 style="margin: 0">Complétude par type d'objet</h2></div>
      <div class="scroll tall" style="--above: 520px">
        <table>
          <tr><th>Type</th><th class="num">Objets</th><th class="num">Documentés</th><th class="num">Avec propriétés</th><th class="num">Sans relation</th><th class="num">Dans aucune vue</th></tr>
          @for (q of quality(); track q.typeKey) {
            <tr>
              <td>@if (!session.apercu() && !session.statique()) { <a routerLink="/referentiel" [queryParams]="{type:q.typeKey}">{{ q.label }}</a> } @else { {{ q.label }} }</td><td class="num">{{ q.count }}</td>
              <td class="num">{{ pct(q.documented, q.count) }}</td><td class="num">{{ pct(q.withProperties, q.count) }}</td>
              <td class="num">{{ q.orphans }}</td><td class="num">{{ q.notInDiagram }}</td>
            </tr>
          }
        </table>
      </div>
    </div>
  `,
})
export class QualityPage {
  private api = inject(Api);
  session = inject(Session);
  catalogue = signal<any>(null);
  busy = signal(false);
  message = signal('');
  merging = signal(false);
  mergeMessage = signal('');
  pair = signal<{ group: IdentityGroup; keep: string; retire: string; review: MergePreview } | null>(null);
  async reviewMerge(group: IdentityGroup, keep: string, retire: string) {
    this.pair.set(null);
    this.mergeMessage.set('');
    this.merging.set(true);
    try {
      const review = await this.api.post<MergePreview>('/quality/identities/preview', { keep, retire });
      this.pair.set({ group, keep, retire, review });
    } catch (e) { this.mergeMessage.set((e as Error).message); }
    finally { this.merging.set(false); }
  }
  async confirmMerge() {
    const p = this.pair();
    if (!p || !p.review.token || this.merging()) return;
    this.merging.set(true);
    try {
      const result = await this.api.post<MergePreview>('/quality/identities/merge',
        { keep: p.keep, retire: p.retire, token: p.review.token });
      this.mergeMessage.set(result.applied ? `Fusion enregistrée. Fiche conservée · ${p.keep}` : result.error ?? 'Fusion refusée.');
      this.pair.set(null);
      if (result.applied) this.refresh();
    } catch (e) { this.mergeMessage.set((e as Error).message); }
    finally { this.merging.set(false); }
  }
  identities = signal<IdentityGroup[] | null>(null);
  identityError = signal(false);
  identitySearch = signal('');
  filteredIdentities = computed(() => {
    const query = this.identitySearch().trim().toLowerCase();
    return this.identities()?.filter(g => !query || [g.label, g.type,
      ...g.items.flatMap(i => [i.name, i.id, i.source, ...i.refs])].join(' ').toLowerCase().includes(query)) ?? [];
  });
  async loadIdentities() {
    this.identityError.set(false);
    try { this.identities.set(await this.api.get<IdentityGroup[]>('/quality/identities')); }
    catch { this.identityError.set(true); }
  }
  quality = signal<any[]>([]);
  conformity = signal<any>(null);
  /** Nature de constat retenue pour filtrer la liste ; vide = toutes. */
  code = signal('');
  issues = computed(() => (this.conformity()?.issues ?? []).filter((i: any) => !this.code() || i.code === this.code()));
  /** Responsables en texte non résolus, regroupés par texte : un seul autre nom les résout tous. */
  owners = signal<{ groups: { text: string; matches: number; items: any[] }[]; organisations: { id: string; name: string }[] } | null>(null);
  picked = signal<Record<string, string>>({});
  aliasMessage = signal('');
  private applications = signal<any[]>([]);
  private flows = signal<any[]>([]);
  private data = signal<any[]>([]);

  todo = computed(() => {
    const apps = this.applications();
    // Protocole et chiffrement : seuls les flux où le serveur dit qu'un protocole est attendu (règle « flux de données »).
    const flows = this.flows().filter((f) => f.protocolExpected);
    const data = this.data();
    return [
      { count: apps.filter(isIsolated).length, total: apps.length, label: 'Applications sans aucune relation',
        effect: 'Elles n\'apparaissent dans aucune analyse d\'impact ni aucun contexte.', to: '/applications', question: 'isolees' },
      { count: apps.filter((a) => a.capabilities === 0).length, total: apps.length, label: 'Applications rattachées à aucune capacité',
        effect: 'La carte des capacités ne les compte pas, et les doublons ne ressortent pas.', to: '/applications', question: 'sans-capacite' },
      { count: flows.filter((f) => !f.protocol).length, total: flows.length, label: 'Flux sans protocole renseigné',
        effect: 'Pas de pastille de protocole sur les vues, pas de lecture cybersécurité des échanges.', to: '/flux', question: 'sans-protocole' },
      { count: flows.filter((f) => !f.encryption).length, total: flows.length, label: 'Flux sans chiffrement renseigné',
        effect: 'Impossible de distinguer un flux en clair d\'un flux non documenté.', to: '/flux', question: 'sans-chiffrement' },
      { count: data.filter(isOrphan).length, total: data.length, label: 'Données utilisées par aucune application',
        effect: 'On ne sait pas où la donnée est produite ni lue.', to: '/donnees', question: 'orphelines' },
    ];
  });

  constructor() { this.refresh(); }

  private refresh() {
    void this.loadIdentities();
    this.api.get('/quality/conformity').then((c) => this.conformity.set(c));
    this.api.get('/catalogue/qualite').then((c) => this.catalogue.set(c));
    this.api.get('/quality').then((q) => this.quality.set(q));
    this.api.get('/spaces/applications').then((r) => this.applications.set(r));
    this.api.get('/spaces/flows').then((r) => this.flows.set(r));
    this.api.get('/spaces/data').then((r) => this.data.set(r));
    void this.loadOwners();
  }

  private async loadOwners(): Promise<void> {
    const r = await this.api.get<{ items: any[]; organisations: { id: string; name: string }[] }>('/quality/responsables');
    const groups = new Map<string, { text: string; matches: number; items: any[] }>();
    for (const i of r.items) {
      const key = i.text.trim().toLowerCase();
      if (!groups.has(key)) groups.set(key, { text: i.text, matches: i.matches, items: [] });
      groups.get(key)!.items.push(i);
    }
    this.owners.set({ groups: [...groups.values()], organisations: r.organisations });
  }

  pick(text: string, orgId: string): void {
    this.picked.update((p) => ({ ...p, [text]: orgId }));
  }

  /** Passe par la route « autres-noms » existante, sans rien deviner : le PO choisit l'organisation (029 §6, point 4). */
  async alias(text: string): Promise<void> {
    const orgId = this.picked()[text];
    const org = this.owners()?.organisations.find((o) => o.id === orgId);
    if (!org) return;
    this.busy.set(true);
    try {
      await this.api.post(`/objects/${encodeURIComponent(orgId)}/autres-noms`, { name: text });
      void this.loadIdentities();
      this.aliasMessage.set(`« ${text} » est désormais un autre nom de ${org.name}.`);
      await this.loadOwners();
    } catch (e) {
      this.aliasMessage.set((e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }

  async reclass(): Promise<void> {
    this.busy.set(true);
    try {
      const r = await this.api.post<{ count: number; names: string[] }>('/catalogue/partages/reclasser', {});
      this.message.set(r.count ? `${r.count} nœud(s) reclassé(s) en partages de fichiers : ${r.names.join(', ')}. Le prochain export vers Archi porte la propriété asset.subtype.` : 'Aucun nœud à reclasser.');
      this.catalogue.set(await this.api.get('/catalogue/qualite'));
    } catch (e) {
      this.message.set((e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }

  codeLabel(code: string): string {
    return CODE_LABELS[code] ?? code;
  }

  pct(part: number, total: number): string {
    return total ? Math.round((100 * part) / total) + ' %' : '–';
  }
}
