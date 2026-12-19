import { Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';

interface Endpoint { id: string; name: string; external: boolean }
interface Exchange {
  destinationPort?: string | null;
  id: string; name: string; sourceId: string; targetId: string;
  frequency: string | null; status: string | null;
}

@Component({
  selector: 'app-exchanges',
  imports: [RouterLink],
  template: `
    <section class="card">
      <h2>Quelles applications échangent des données ?</h2>
      <p class="muted small">{{ rows().length }} {{ rows().length > 1 ? 'échanges visibles' : 'échange visible' }} · Chaque ligne décrit un flux. Sélectionnez son nom pour le suivre sur le schéma.</p>
      <div class="routes">
        @for (row of rows(); track row.flow.id) {
          <div class="route">
            @for (app of row.ends; track $index; let first = $first) {
              @if (!first) {
                <button class="exchange" type="button" (click)="follow.emit(row.flow.id)">
                  <b>{{ row.flow.name || 'Flux sans nom' }}</b>
                  @if (row.flow.destinationPort) { <b>→ {{ row.flow.destinationPort }}</b> }
                  <small>{{ row.flow.frequency || 'Fréquence inconnue' }} · {{ row.flow.status || 'Statut non renseigné' }}</small>
                </button>
              }
              <div class="endpoint">
                <small>{{ first ? 'Source' : 'Destination' }}</small>
                @if (app && !app.external) {
                  <a [routerLink]="['/objets', app.id]">{{ app.name }}</a>
                } @else { <span>{{ app?.name || 'Non renseignée dans cette vue' }}</span> }
              </div>
            }
          </div>
        } @empty { <p>Aucun échange visible avec ces filtres. Les applications liées peuvent aussi utiliser la donnée sans flux documenté.</p> }
      </div>
    </section>
  `,
  styles: [`
    .routes { max-height: 310px; overflow:auto }
    .route { display:grid; grid-template-columns:1fr 1.4fr 1fr; gap:32px; align-items:center; padding:5px 8px }
    .endpoint,.exchange { display:grid; text-align:left; padding:6px 12px; min-width:0; overflow-wrap:anywhere; border-radius:8px }
    .endpoint { background:var(--accent-soft); font-weight:650 }
    small { color:var(--muted); font-weight:400 }
    .exchange { position:relative; border:1px solid var(--line-fort); color:var(--ink); background:var(--card); text-align:center; white-space:normal; cursor:pointer }
    .exchange:hover { background:var(--accent-soft) }
    .exchange::before,.exchange::after { content:'→'; position:absolute; top:50%; transform:translateY(-50%); color:var(--accent); font-size:20px }
    .exchange::before { left:-26px }
    .exchange::after { right:-26px }
    @media(max-width:760px) {
      .routes { max-height:none }
      .route { grid-template-columns:1fr; gap:5px; border-bottom:1px solid var(--line) }
      .exchange::before,.exchange::after { content:none }
    }
    @media print { .routes { max-height:none; overflow:visible } }
  `],
})
export class Exchanges {
  readonly applications = input.required<Endpoint[]>();
  readonly flows = input.required<Exchange[]>();
  readonly follow = output<string>();
  readonly rows = computed(() => {
    const apps = new Map(this.applications().map(a => [a.id, a]));
    return this.flows().map(flow => ({ flow, ends: [apps.get(flow.sourceId), apps.get(flow.targetId)] }));
  });
}
