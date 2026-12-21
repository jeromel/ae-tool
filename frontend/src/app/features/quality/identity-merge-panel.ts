import { Component, computed, ElementRef, inject, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../../api';
import { mergeRequest } from './identity-merge';

interface Card {
  id: string;
  name: string;
  type: string;
  source: string;
  refs: string[];
  aliases: string[];
  incoming: number;
  outgoing: number;
}

interface Impact {
  nature: string;
  origin: string;
  comment: string | null;
  diagramIds: string[];
}

interface Review {
  error?: string;
  token: string;
  relations: number;
  occurrences: number;
  fields: string[];
  origins: string[];
  projects: string[];
  keep: Card;
  retire: Card;
  differentNames: boolean;
  previouslyDistinct: boolean;
  impactConflicts: { projectId: string; label: string; keep: Impact; retire: Impact }[];
}

@Component({
  selector: 'ae-identity-merge',
  imports: [RouterLink],
  styles: `
    :host { display:block; margin:12px 0; overflow-wrap:anywhere }
    fieldset { border:1px solid var(--line-fort); border-radius:12px; margin:12px 0; min-width:0 }
    .pair { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,290px),1fr)); gap:12px }
    .pair > * { padding:10px 14px; border-radius:12px; background:var(--surface) }
    .pair label { cursor:pointer; white-space:pre-wrap }
    .pair label:has(:checked) { background:var(--accent-soft); outline:2px solid var(--accent) }
    .scroll { max-height:32vh }
    summary { cursor:pointer; color:var(--accent) }
    button { white-space:normal }
    [role=alert] { color:var(--bad) }
    .tools { margin:12px 0 }
  `,
  template: `
    @if (message()) { <p role="status">{{ message() }}</p> }
    @if (error()) { <p role="alert">{{ error() }}</p> }
    @if (review(); as r) {
      <h2>Comparer les fiches · {{ r.keep.type }}</h2>
      <div class="pair">
        @for (item of [r.keep,r.retire]; track item.id; let first = $first) {
          <section>
            <b>{{ first ? 'Conserver' : 'Archiver après transfert' }}</b> ·
            <a [routerLink]="['/objets',item.id]" target="_blank" rel="noopener">{{ item.name || 'Sans nom' }}</a>
            <div>{{ item.id }} · {{ item.source }}</div>
            @if (item.aliases.length) { <div>Autres noms · {{ item.aliases.join(' · ') }}</div> }
            @for (ref of item.refs; track $index) { <div>{{ ref }}</div> }
            <div>{{ item.incoming }} lien(s) entrant(s) · {{ item.outgoing }} sortant(s)</div>
          </section>
        }
      </div>
      @if (r.error) { <p role="alert">{{ r.error }}</p> }
      @else {
        @if (r.previouslyDistinct) { <p class="note">Ces fiches ont déjà été maintenues distinctes. Vérifiez la décision dans le journal.</p> }
        <p>La fiche Archi garde son nom et repasse en validation. Elle reçoit les autres noms, les références et leurs provenances.
          {{ r.relations }} relation(s) et {{ r.occurrences }} occurrence(s) dans les vues seront redirigées.</p>
        @if (r.fields.length || r.origins.length) {
          <details open>
            <summary>Champs ajoutés et provenance par propriété</summary>
            <div class="scroll">
              @for (field of r.fields; track $index) { <div>Ajouter · {{ field }}</div> }
              @for (origin of r.origins; track $index) { <div>{{ origin }}</div> }
            </div>
          </details>
        }
        @if (r.projects.length) {
          <b>Références projet à rediriger</b>
          <ul>@for (usage of r.projects; track $index) { <li>{{ usage }}</li> }</ul>
        }
        @if (r.impactConflicts.length) {
          <h3>Arbitrer les impacts</h3>
          <p>Choisissez avec le responsable de chaque projet la qualification à retenir. Un seul impact saisi réunira les commentaires et les vues des deux fiches.</p>
          @for (c of r.impactConflicts; track c.projectId; let i = $index) {
            <fieldset [disabled]="busy()">
              <legend>{{ c.label }} · {{ c.projectId }}</legend>
              <div class="pair">
                @for (item of [r.keep,r.retire]; track item.id; let first = $first) {
                  @let impact = first ? c.keep : c.retire;
                  <label><input type="radio" [name]="'impact-' + i" [value]="item.id"
                    [checked]="choices().get(c.projectId) === item.id" (change)="choose(c.projectId,item.id)" />
                    <b>{{ impact.nature }}</b> · {{ item.name }} ({{ item.id }})<br>
                    {{ impact.origin }} · {{ impact.diagramIds.length }} vue(s)<br>
                    {{ impact.comment || 'Sans commentaire' }}</label>
                }
              </div>
            </fieldset>
          }
        }
        @if (r.differentNames) {
          <p><label><input type="checkbox" [disabled]="busy()" [checked]="confirmed()" (change)="confirmed.set($any($event.target).checked)" />
            Je confirme que ces fiches sans nom ni alias commun désignent le même objet.</label></p>
        }
      }
      <div class="tools">
        @if (r.token) {
          <button [disabled]="busy() || !request()" (click)="save(false)">Confirmer la fusion</button>
          <button class="ghost" [disabled]="busy()" (click)="save(true)">Maintenir distinctes et consigner au journal</button>
        }
        <button class="ghost" [disabled]="busy()" (click)="reset('Décision reportée. Aucune modification.')">Reporter sans modifier</button>
      </div>
    } @else if (manual()) {
      @if (keep(); as a) {
        <b>Fiche Archi à conserver · {{ a.name }} ({{ a.id }}) · {{ a.type }}</b>
        <button class="ghost" [disabled]="busy()" (click)="select(null)">Changer de fiche</button>
      }
      <form class="tools" (submit)="$event.preventDefault(); search()">
        <label>{{ keep() ? '2. Fiche externe de même type' : '1. Fiche Archi à conserver' }}
          <input type="search" placeholder="Nom, alias, identifiant, source ou code" [value]="query()" [disabled]="busy()"
            (input)="query.set($any($event.target).value); results.set(null)" />
        </label>
        <button [disabled]="busy()">Rechercher</button>
        <button type="button" class="ghost" [disabled]="busy()" (click)="reset('')">Annuler</button>
      </form>
      @if (results(); as found) {
        @if (found.total > found.items.length) { <p>{{ found.items.length }} premières fiches sur {{ found.total }}. Affinez la recherche.</p> }
        <div class="scroll">
          <table>
            @for (o of found.items; track o.id) {
              <tr>
                <td><a [routerLink]="['/objets',o.id]" target="_blank" rel="noopener">{{ o.name || 'Sans nom' }}</a> · {{ o.id }}</td>
                <td>{{ o.type }} · {{ o.source }} @for (ref of o.refs; track $index) { <div>{{ ref }}</div> }</td>
                <td>{{ o.incoming }} entrant(s) · {{ o.outgoing }} sortant(s)</td>
                <td><button class="ghost" [disabled]="busy()" (click)="select(o)">{{ keep() ? 'Examiner la fusion' : 'Choisir' }}</button></td>
              </tr>
            }
          </table>
          @if (!found.total) { <p>Aucune fiche admissible. Vérifiez le nom ou le code et le type des deux fiches.</p> }
        </div>
      }
    } @else {
      <button class="ghost" [disabled]="busy()" (click)="manual.set(true); select(null)">Comparer deux fiches, même sans nom commun</button>
    }
    @if (busy()) { <span role="status">Traitement en cours…</span> }
  `,
})
export class IdentityMergePanel {
  private api = inject(Api);
  private host = inject(ElementRef<HTMLElement>);
  merged = output<void>();
  busy = signal(false);
  message = signal('');
  error = signal('');
  manual = signal(false);
  query = signal('');
  results = signal<{ total: number; items: Card[] } | null>(null);
  keep = signal<Card | null>(null);
  review = signal<Review | null>(null);
  confirmed = signal(false);
  choices = signal(new Map<string, string>());
  request = computed(() => mergeRequest(this.review(), this.confirmed(), this.choices()));

  private async run(task: () => Promise<void>) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.message.set('');
    try { await task(); }
    catch (e) { this.error.set((e as Error).message); }
    finally { this.busy.set(false); }
  }

  reset(message: string) {
    this.manual.set(false);
    this.keep.set(null);
    this.query.set('');
    this.results.set(null);
    this.review.set(null);
    this.choices.set(new Map());
    this.confirmed.set(false);
    this.message.set(message);
    this.error.set('');
  }

  select(item: Card | null) {
    const keep = this.keep();
    if (keep && item) return this.preview(keep.id, item.id);
    this.keep.set(item);
    this.query.set('');
    this.search();
  }

  search() {
    void this.run(async () => {
      this.results.set(null);
      this.results.set(await this.api.post('/quality/identities/candidates', { query: this.query(), keep: this.keep()?.id }));
    });
  }

  preview(keep: string, retire: string) {
    void this.run(async () => {
      this.reset('');
      this.host.nativeElement.scrollIntoView({ block: 'nearest' });
      const result = await this.api.post<Review>('/quality/identities/preview', { keep, retire });
      if (result.keep && result.retire) this.review.set(result);
      else this.error.set(result.error ?? 'Fiches indisponibles.');
    });
  }

  choose(project: string, id: string) {
    this.choices.update(previous => new Map(previous).set(project, id));
  }

  save(distinct: boolean) {
    const r = this.review();
    if (!r?.token) return;
    const body = distinct ? { keep: r.keep.id, retire: r.retire.id, token: r.token } : this.request();
    if (!body) return;
    void this.run(async () => {
      const result = await this.api.post<{ applied: boolean; error?: string }>('/quality/identities/' + (distinct ? 'distinct' : 'merge'), body);
      this.reset('');
      if (!result.applied) this.error.set(result.error ?? 'Décision refusée.');
      else if (distinct) this.message.set('Maintien distinct consigné. Les deux fiches restent actives.');
      else {
        this.message.set('Fusion enregistrée. Fiche conservée · ' + r.keep.id);
        this.merged.emit();
      }
    });
  }
}
