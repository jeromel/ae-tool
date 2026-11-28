import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Api } from '../api';
import { Session } from '../session';
import { ScopeNote } from '../scope-note';
import { DATA_ROWS, LAYER_LABELS, type StepItem, dataRow, noPlaceText, triggerText, viaText } from '../chains-reading';

interface Column { id: string; name: string; kind: string; layers: Record<string, StepItem[]>; }
interface Place { kind: string; parentId: string; parentName: string; columnId: string; columnName: string; via: string | null; }
interface Detail {
  id: string; name: string; hasSteps: boolean; ordered: boolean; columns: Column[]; places: Place[];
  offChain: { nature: string | null; topCapability: string | null } | null;
  services: StepItem[]; capabilities: StepItem[]; triggers: StepItem[];
}

/**
 * Un processus sur son propre écran (EV-06, revue de Camille du 27/11 §4.5 ; maquette `maquette-processus-chaine-valeur`
 * §4 et §5). En tête (seconde revue, E7 et E11) : où il se place et « Ouvrir la carte » sur la même ligne, la capacité et
 * son domaine pour un processus hors chaîne, le service rendu, l'événement qui le déclenche. Ses étapes en chevrons, ceux
 * de la chaîne, ou une seule colonne s'il n'est pas découpé ; lignes : qui, données lues, données écrites (E12),
 * applications.
 */
@Component({
  imports: [RouterLink, NgTemplateOutlet, ScopeNote],
  // Impression en paysage (C13, recette de la 0.15.39) : en portrait, « Localiser les réseaux concernés » débordait du chevron.
  host: { class: 'print-landscape' },
  template: `
    @if (detail(); as d) {
      <h1>{{ d.name }}</h1>
      <p class="hd">
        @if (d.places.length) {
          Fait partie de :
          @for (p of d.places; track p.parentId + p.columnId; let last = $last) {
            @if (p.kind === 'chaine') {
              <a routerLink="/chaines" [queryParams]="{ chaine: p.parentId }">{{ p.parentName }}</a> › {{ p.columnName }}
            } @else {
              <a [routerLink]="['/processus', p.parentId]">{{ p.parentName }}</a> › {{ p.columnName }}
            }
            @if (p.via) { <span class="muted">, via {{ p.via }}</span> }
            @if (!last) { <span class="muted"> · </span> }
          }
        } @else {
          {{ noPlace().text }}@if (noPlace().attach && editor()) { <span class="no-print"> · <a [routerLink]="['/objets', d.id]">Rattacher</a></span> }
        }
        <span class="no-print"> · <a [routerLink]="['/objets', d.id]">Ouvrir la carte</a></span>
      </p>
      @if (d.offChain && d.capabilities.length) {
        <p class="hd"><span class="k">Capacité&nbsp;: </span>@for (c of d.capabilities; track c.id; let last = $last) {<a [routerLink]="['/objets', c.id]">{{ c.name }}</a>@if (c.via) { ({{ c.via }})}@if (!last) {, } }</p>
      }
      @if (d.services.length) {
        <p class="hd"><span class="k">Rend le service&nbsp;: </span>@for (s of d.services; track s.id; let last = $last) {<a [routerLink]="['/objets', s.id]">{{ s.name }}</a>@if (!last) {, } }</p>
      }
      @if (d.triggers.length) {
        <p class="hd"><span class="k">Déclenché par&nbsp;: </span>@for (t of d.triggers; track t.id; let last = $last) {<a [routerLink]="['/objets', t.id]">{{ trigger(t) }}</a>@if (!last) {, } }</p>
      }
      @if (!d.hasSteps) { <p class="muted small">Étapes non renseignées : ce processus est décrit d'un seul bloc.</p> }
      @else if (!d.ordered) { <p class="muted small">Ordre incomplet : l'ordre affiché n'est pas un enchaînement.</p> }

      @if (!servers()) { <app-scope-note text="Serveurs non affichés pour votre accès." /> }
      <section class="card grid-card">
        <div class="scroll-x">
          <table [class.band]="d.hasSteps && d.ordered">
            @if (d.hasSteps) {
              <thead><tr><th scope="col" class="corner"></th>
                @for (s of d.columns; track s.id; let first = $first) {
                  <th scope="col">
                    @if (d.ordered && !first) { <span class="arrow" aria-hidden="true"></span><span class="sr">puis </span> }
                    <div [class.chev-wrap]="d.ordered"><a class="step" [class.chevron]="d.ordered" [routerLink]="['/processus', s.id]">{{ s.name }}</a></div>
                  </th>
                }
              </tr></thead>
            }
            <tbody>
              @for (l of rows(); track l) {
                <tr><th scope="row">{{ label(l) }}</th>
                  @for (s of d.columns; track s.id) {
                    <td>
                      @for (i of cell(s, l); track i.id + (i.via ?? '')) {
                        <ng-container *ngTemplateOutlet="itemTpl; context: { $implicit: i, l: l, s: s }" />
                      } @empty { <ng-container *ngTemplateOutlet="gap; context: { $implicit: s.id }" /> }
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
        <!-- Sous 640 px : une carte par étape, l'une sous l'autre, ▼ entre deux étapes (maquette §4). -->
        <div class="narrow">
          @for (s of d.columns; track s.id; let last = $last) {
            <div class="ncard">
              @if (d.hasSteps) { <a class="step" [routerLink]="['/processus', s.id]">{{ s.name }}</a> }
              @for (l of rows(); track l) {
                <div class="nlabel">{{ label(l) }}</div>
                @for (i of cell(s, l); track i.id + (i.via ?? '')) {
                  <ng-container *ngTemplateOutlet="itemTpl; context: { $implicit: i, l: l, s: s }" />
                } @empty { <ng-container *ngTemplateOutlet="gap; context: { $implicit: s.id }" /> }
              }
            </div>
            @if (d.ordered && !last) { <div class="down" aria-hidden="true">▼</div> }
          }
        </div>
      </section>
    } @else if (error()) {
      <h1>Processus</h1>
      <div class="error" role="alert">{{ error() }}</div>
    } @else {
      <div class="card skeleton" aria-busy="true" aria-label="Chargement du processus">
        @for (k of [1, 2, 3]; track k) { <div class="row-bars">@for (b of [1, 2, 3, 4]; track b) { <div class="bar"></div> }</div> }
      </div>
    }
    <!-- Un objet de la grille. Ligne Serveurs (EV-06 point 3, forme de Camille) : « hébergé chez l'éditeur » en texte normal,
         lié au nœud d'hébergement s'il est modélisé ; hébergement inconnu : « Non renseigné », comme Lit et Écrit. -->
    <ng-template #itemTpl let-i let-l="l" let-s="s">
      <div class="item">
        @if (i.viaKind === 'inconnu') {
          <ng-container *ngTemplateOutlet="gap; context: { $implicit: i.viaId }" />
        } @else if (i.id) {
          <a [routerLink]="['/objets', i.id]">{{ i.name }}</a>
        } @else { {{ i.name }} }
        @if (via(i, l, s); as v) { <span class="via">{{ v }}</span> }
      </div>
    </ng-template>
    <ng-template #gap let-id><span class="gap">Non renseigné@if (editor()) {<span class="no-print"> · <a [routerLink]="['/objets', id]">Renseigner</a></span>}</span></ng-template>
  `,
  styles: `
    .hd { margin: 0 0 4px; }
    .hd .k { color: var(--muted); }
    .grid-card { padding: 12px 14px; margin-top: 10px; }
    .scroll-x { overflow-x: auto; }
    table { border-collapse: separate; border-spacing: 8px 4px; width: 100%; table-layout: fixed; }
    table.band { border-spacing: 22px 4px; }
    th, td { vertical-align: top; text-align: left; padding: 0; white-space: normal; }
    thead th { position: relative; }
    th.corner, tbody th { width: 110px; font-size: 12.5px; color: var(--muted); font-weight: 600; line-height: 1.5; position: sticky; left: 0; background: var(--card); z-index: 1; }
    .arrow { position: absolute; left: -16px; top: 25px; width: 10px; height: 14px; background: var(--accent); clip-path: polygon(0 0, 100% 50%, 0 100%); }
    .step { display: block; font-weight: 700; font-size: 13.5px; color: var(--ink); background: var(--accent-soft, #e0eef2); padding: 8px 12px; min-height: 48px; text-decoration: none; border-radius: 8px; border: 1.5px solid var(--accent); line-height: 1.25; }
    /* Chevrons de la chaîne (E7) : feuille commune (.chev-wrap, .step.chevron). */
    .step:hover { text-decoration: underline; }
    .item { font-size: 13px; line-height: 1.45; margin-bottom: 4px; }
    .via { display: block; color: var(--muted); font-size: 11.5px; }
    .gap { color: var(--muted); font-size: 12.5px; font-style: italic; }
    .narrow { display: none; }
    .ncard { border: 1px solid var(--line); border-radius: 8px; padding: 8px; }
    .nlabel { font-size: 12px; color: var(--muted); font-weight: 600; margin: 6px 0 2px; }
    .down { text-align: center; color: var(--muted); line-height: 1.6; }
    @media (max-width: 640px) { .scroll-x { display: none; } .narrow { display: block; } }
    @media print { .step, .chev-wrap { print-color-adjust: exact; } .narrow { display: none !important; } .scroll-x { display: block !important; } }
  `,
})
export class ProcessPage {
  private api = inject(Api);
  private session = inject(Session);
  id = input<string>();
  detail = signal<Detail | null>(null);
  error = signal('');
  noPlace = computed(() => noPlaceText(this.detail()?.offChain?.nature));
  /** « Rattacher » et « Renseigner » : pour qui peut modifier, jamais pour le lecteur ni à l'impression (E7). */
  editor = computed(() => this.session.can('contributeur'));
  /** Ligne Serveurs (EV-06 point 3) : servie par l'API sauf au lecteur « métier » (décision 012, C17), qui a le bandeau. */
  servers = computed(() => (this.detail()?.columns ?? []).some((c) => 'serveurs' in c.layers));
  /** Qui, données lues, données écrites (E12), « Utilise » seulement si le modèle tait le sens d'un accès, applications. */
  rows = computed(() => {
    const cols = this.detail()?.columns ?? [];
    const unknown = cols.some((c) => dataRow(c.layers['donnees'] ?? [], 'utilise').length > 0);
    return ['qui', 'lit', 'ecrit', ...(unknown ? ['utilise'] : []), 'applications', ...(this.servers() ? ['serveurs'] : [])];
  });

  constructor() {
    effect(() => {
      const id = this.id();
      this.detail.set(null);
      this.error.set('');
      if (!id) return;
      this.api.get(`/processus/${encodeURIComponent(id)}`).then((d) => this.detail.set(d))
        .catch((e) => this.error.set((e as Error).message));
    });
  }

  label(l: string): string { return DATA_ROWS[l] ?? LAYER_LABELS[l] ?? l; }
  cell(s: Column, l: string): StepItem[] {
    return l in DATA_ROWS ? dataRow(s.layers['donnees'] ?? [], l) as StepItem[] : s.layers[l] ?? [];
  }
  trigger(t: StepItem): string { return triggerText(t, this.detail()?.columns[0]?.name ?? null); }
  /** Serveurs : « via {application} » seulement si l'étape en a plusieurs (forme de Camille). Données : le sens est la ligne, rien à ajouter ; applications : « via le service … ». */
  via(i: StepItem, layer: string, s: Column): string | null {
    if (layer === 'serveurs') return (s.layers['applications']?.length ?? 0) > 1 && i.via ? `via ${i.via}` : null;
    return layer in DATA_ROWS ? null : viaText(i);
  }
}
