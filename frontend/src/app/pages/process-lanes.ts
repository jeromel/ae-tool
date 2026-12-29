import { ProcessPassages } from './process-passages';
import { Component, ElementRef, computed, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api, ApiError } from '../api';
import { Session } from '../session';
import { type LaneColumn, type LaneStep, LANE_BANDS, nonLinear, automaticText, cellLabel, laneLayout, lanesSubtitle, phaseHue, producedData, readData, proposedCount, anyProposed, ruptureLabel, tools, whoCell, cutRanks } from '../lanes-reading';
import { Picto } from '../picto';
import { StepDrawer } from '../step-drawer';
import { CellEditor, type CellSaved, type CellTarget } from '../cell-editor';
import { StepRemoval } from '../step-removal';
import { ObjectRename } from '../object-rename';
import { type Cell, type CellField, CELL_INFO, type Known, type StepForm, afterValue, anchorRight, arrowCell, emptyForm, nextCell, phaseFor, prefill, ruptureAt, typingKey, EMPTIABLE, autoChoices, cellForm, cellValues, emptiedNote, emptiedUndo, EMPTY_HINT, EMPTY_OTHER, EMPTY_OTHER_LINK, phaseChoice, renameTargets, planInput, type PlanResult } from '../step-form';

interface Detail { id: string; name: string; hasSteps: boolean; ordered: boolean; columns: LaneColumn[]; warnings?: string[]; relabels?: string[]; }

/**
 * Un processus en couloirs (EV-13, image de référence du PO `IMG_1814`, structure de Colbert). En tête, les phases en
 * chevrons ; puis une colonne par étape (numéro, nom, tâches) et trois bandes : Acteurs, Outils (par fonction ou par nom),
 * Données (ce que l'étape produit, sur une flèche continue). Une rupture déclarée par l'architecte sur le passage d'une
 * étape à la suivante se marque d'un trait rouge et de son nom « de → vers » ; sa raison s'affiche au survol et en pied.
 * Une cellule vide se voit vide (P4). La vue s'ajoute aux cartes du processus, elle ne les remplace pas.
 * Rien n'est fermé à la création depuis la vue (EV-14) : chaque cellule mène à l'objet qu'elle montre.
 */
@Component({
  imports: [ProcessPassages, RouterLink, Picto, StepDrawer, CellEditor, StepRemoval, ObjectRename],
  host: { class: 'print-landscape sl-page', '(document:keydown.escape)': 'escape()', '(document:keydown)': 'ctrlZ($event)', '(document:click)': 'outside($event)' },
  template: `
    @if (detail(); as d) {
      <header class="sl-head">
        <div class="sl-titles">
          <p class="sl-kicker">Processus · vue en couloirs</p>
          <h1 class="sl-title ln-title">{{ d.name }}</h1>
          <p class="sl-sub ln-subtitle">{{ subtitle() }}</p>
          @if (!d.hasSteps && !blank()) { <p class="sl-sub">Étapes non renseignées : ce processus est décrit d'un seul bloc.</p> }
          @else if (!d.ordered) { <p class="sl-sub">Ordre incomplet : l'ordre affiché n'est pas un enchaînement.</p> }
          @if (branched()) { <p class="sl-sub">Suivez les passages indiqués sous chaque nom. Les étapes de même rang appartiennent à des branches distinctes.</p> }
        </div>
        <div class="sl-pills no-print sl-act">
          <label class="sl-pill">Outils <select [value]="toolsBy()" (change)="toolsBy.set($any($event.target).value)" aria-label="Désigner les outils">
            <option value="fonction">par leur fonction</option><option value="nom">par leur nom</option></select></label>
          <!-- R2, R3 (Camille, 02/12 ; EV-18 §1) : la vue se lit ; « Modifier » ouvre le mode, « Terminer » le ferme. -->
          @if (editor() && !api.etat) {
            @if (editMode()) {
              <!-- E2 (M7) : annuler la dernière modification, la sienne, tant que personne n'a écrit depuis ; Ctrl+Z hors saisie. -->
              <!-- U1 (Camille, Haussman) : « Défaire », pas « Annuler » (qui se lirait « jeter la séance » et double le formulaire). -->
              <button type="button" class="sl-pill ln-undo" [disabled]="!undo()" (click)="undoLast()" [title]="undo() ? 'Défaire : ' + undo()!.label + ' (Ctrl+Z)' : 'Rien à défaire'"
                [attr.aria-label]="undo() ? 'Défaire : ' + undo()!.label : 'Rien à défaire'"><svg class="ln-undo-icon" viewBox="0 0 24 24" aria-hidden="true"><path d="M9 14 4 9l5-5" /><path d="M4 9h10.5a5.5 5.5 0 0 1 0 11H11" /></svg><b>Défaire</b></button>
              <button type="button" class="sl-pill ln-mode on" (click)="leave()"><b>Terminer</b></button>
            }
            @else { <button type="button" class="sl-pill ln-mode" (click)="enter()"><b>Modifier</b></button> }
          }
          <!-- R3 (Camille, 02/12) : liens texte sous les pastilles ; le titre du DICT tient sur une ligne à 1920. -->
          <!-- U2 : la confirmation, sous les boutons, quelques secondes, lue par les lecteurs d'écran. -->
          <span class="ln-undo-note" aria-live="polite">{{ editMode() ? undoNote() : '' }}</span>
          <span class="ln-links"><a [routerLink]="['/processus', d.id]">Vue en cartes</a> · <a [routerLink]="['/objets', d.id]">Ouvrir la fiche</a></span>
        </div>
      </header>

      @if (!d.hasSteps && blank()) {
        <!-- M11 (§14.3) : la vue vide dit la même chose que la vue en cartes vide, au même endroit. -->
        <div class="ln-blank"><p>Aucune étape pour l'instant.</p>
          @if (editor() && !api.etat && !drawer()) { <p class="ln-first-row"><button type="button" class="ln-first" (click)="enter(); insertAt(0)">Saisir les étapes</button> <span>{{ emptyHint }}</span></p>
            <p class="empty-other">{{ emptyOther }}<a [routerLink]="['/objets', d.id]" fragment="relations">{{ emptyOtherLink }}</a></p> }</div>
        @if (drawer(); as dr) { <app-step-drawer [processId]="d.id" [steps]="[]" [phases]="[]" [start]="dr" (saved)="saved($event)" (closed)="close()" /> }
      } @else if (layout(); as l) {
        <!-- P8 : la vue se resserre jusqu'au corps minimal lisible ; au-delà, elle défile, les noms des bandes restant fixes. -->
        <div class="ln-scroll" tabindex="0" role="region" [attr.aria-label]="'Couloirs du processus ' + d.name + ', défilement horizontal'">
        <div class="ln-grid" [style.grid-template-columns]="tracks()" [class.editing]="editable()" [style.--n]="l.steps.length" role="table" [attr.aria-label]="'Processus ' + d.name + ' en couloirs'" (keydown)="gridKey($event)">
          @if (l.phases.length) {
            <div class="ln-lab ln-lab-ph" style="grid-row: 1" aria-hidden="true"></div>
            @for (p of l.phases; track p.id) {
              <a class="ln-phase" [style.clip-path]="branched() || !d.ordered ? 'none' : null" [routerLink]="['/processus', p.id]" [style.grid-column]="(p.start + 1) + ' / span ' + p.span" style="grid-row: 1"
                [style.--trait]="trait(p.index)" [style.--sur]="sur(p.index)"><span class="ln-pin"><span class="ln-pnum">{{ p.index + 1 }}</span><span class="ln-pname">{{ p.name }}</span></span></a>
            }
          }
          <div class="ln-lab" style="grid-row: 2">{{ bands.steps }}</div>
          <div class="ln-lab" style="grid-row: 3">{{ bands.who }}</div>
          <div class="ln-lab" style="grid-row: 4">{{ bands.tools }}</div>
          <div class="ln-lab" style="grid-row: 5">{{ bands.data }}</div>
          @for (s of l.steps; track s.column.id; let i = $index, last = $last) {
            <!-- Lot 3 (forme de Camille, 01/12) : un clic sur une colonne la modifie ; un « + » entre deux colonnes insère. -->
            <div class="ln-step" [style.padding-inline.px]="s.column.gateway ? 6 : null" role="cell" [style.grid-column]="s.number + 1" style="grid-row: 2" [style.--trait]="trait(s.phase)" [style.--fond]="fond(s.phase)"
              [class.editable]="editable()" [class.on]="editing() === s.column.id || removal() === s.column.id" [class.ln-proposed]="s.column.proposed">
              @if (editable()) {
                <button type="button" class="ln-plus before no-print" (click)="insertCell(i)" [attr.aria-label]="i === 0 ? 'Insérer une étape en tête' : 'Insérer une étape entre ' + (i) + ' et ' + (i + 1)">+</button>
                @if (last) { <button type="button" class="ln-plus after no-print" (click)="insertCell(i + 1)" aria-label="Ajouter une étape à la fin">+</button> }
              }
              <!-- E1 : le numéro ouvre « Tout modifier » (le formulaire de la tranche 1a, dans le tiroir). -->
              @if (editable()) { <button type="button" class="ln-num" (click)="edit(s)" [attr.aria-label]="'Tout modifier l’étape ' + s.number" [title]="'Tout modifier l’étape ' + s.number">{{ s.number }}</button>
                <!-- E3 (maquette §4.5, §10) : le menu ⋯ de l'étape ; Suppr sur une case sélectionnée fait de même. -->
                <button type="button" class="ln-more no-print" (click)="toggleMenu(s.column.id)" aria-haspopup="menu" [attr.aria-expanded]="menu() === s.column.id"
                  [attr.aria-label]="'Actions de l’étape ' + s.number" [title]="'Actions de l’étape ' + s.number"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="5" cy="12" r="2" /><circle cx="12" cy="12" r="2" /><circle cx="19" cy="12" r="2" /></svg></button>
                @if (menu() === s.column.id) {
                  <div class="ln-menu no-print" role="menu" [attr.aria-label]="'Actions de l’étape ' + s.number">
                    <button type="button" role="menuitem" (click)="menu.set(null); edit(s)">Tout modifier</button>
                    <!-- E4 (§4.3) : renommer partout un objet de l'étape, ce qui sera touché dit avant. -->
                    @if (renameTargets(s.column); as targets) {
                      @if (targets.length) {
                        <!-- Reprise de Camille (point 2) : regroupés sous un intitulé gris, chacun avec le mot de sa ligne. -->
                        <p class="ln-menu-group" role="presentation">Renommer partout</p>
                        @for (o of targets; track o.id) {
                          <button type="button" role="menuitem" class="ln-menu-sub" (click)="askRename(o)">{{ o.word }} « {{ o.name }} »…</button>
                        }
                      }
                    }
                    <button type="button" role="menuitem" class="ln-menu-bad" (click)="askRemove(s.column.id)">Retirer l'étape</button>
                  </div>
                }
              }
              @else { <span class="ln-num">{{ s.column.rank || s.number }}</span> }
              @if (s.column.icon) { <app-picto class="ln-icon" [name]="s.column.icon" /> }
              <!-- E1 : en mode « Modifier », chaque case se sélectionne (clic), s'ouvre (double clic, F2, Entrée, frappe directe). -->
              <a class="ln-name" [routerLink]="editable() ? null : ['/objets', s.column.id]" [attr.data-cell]="i + ':name'" [class.ln-sel]="isSel(i, 'name')"
                [attr.tabindex]="editable() ? -1 : null" (click)="pick($event, i, 'name')" (dblclick)="openAt(i, 'name')">{{ s.column.name }}</a>
              @if (branched() || s.column.passages?.length) { <app-process-passages [column]="s.column" /> }
              @if (s.column.tasks?.length) { <ul class="ln-tasks" [attr.data-cell]="i + ':tasks'" [class.ln-sel]="isSel(i, 'tasks')" [attr.tabindex]="editable() ? -1 : null"
                (click)="pick($event, i, 'tasks')" (dblclick)="openAt(i, 'tasks')">@for (t of s.column.tasks; track $index) { <li>{{ t }}</li> }</ul> }
              @else if (editable()) { <span class="ln-plus-cell" [attr.data-cell]="i + ':tasks'" [class.ln-sel]="isSel(i, 'tasks')" tabindex="-1" (click)="pick($event, i, 'tasks')" (dblclick)="openAt(i, 'tasks')">+ tâche</span> }
            </div>
            @let who = whoOf(s);
            <div class="ln-cell" role="cell" [style.grid-column]="s.number + 1" style="grid-row: 3" [class.empty]="who.empty" [class.ln-proposed]="anyProposed(who.actors)"
              [attr.data-cell]="i + ':roles'" [class.ln-sel]="isSel(i, 'roles')" [attr.tabindex]="editable() ? -1 : null" (click)="pick($event, i, 'roles')" (dblclick)="openAt(i, 'roles')">
              @if (who.actors.length) { <app-picto class="ln-who-icon" name="personne" /> }
              @for (w of who.actors; track w.id; let last = $last) { <span><a [routerLink]="editable() ? null : ['/objets', w.id]" [title]="w.name">{{ label(w) }}</a>@if (!last) { + }</span> }
              @if (who.automatic) { <app-picto class="ln-who-icon auto" name="systeme" /><span class="ln-auto">{{ autoText(s.column.automaticLabel) }}</span> }
              <!-- Acteur non renseigné : case vide, comme sur l'image du PO (01/12) ; le lecteur d'écran l'entend quand même. -->
              @if (who.empty) { @if (editable()) { <span class="ln-plus-cell">+ acteur</span> } @else { <span class="ln-hidden">Acteur non renseigné</span> } }
            </div>
            @let ts = toolsOf(s);
            <!-- Famille d'outil (décision de Colbert) : bureau ou mobile ; l'outil mobile se distingue, comme sur l'image. -->
            <div class="ln-cell ln-tool" role="cell" [class.mobile]="ts.length && ts[0].family === 'mobile'" [style.grid-column]="s.number + 1" style="grid-row: 4" [class.empty]="!ts.length" [class.ln-proposed]="anyProposed(s.column.layers['applications'] ?? [])"
              [attr.data-cell]="i + ':tools'" [class.ln-sel]="isSel(i, 'tools')" [attr.tabindex]="editable() ? -1 : null" (click)="pick($event, i, 'tools')" (dblclick)="openAt(i, 'tools')">
              @for (t of ts; track t.name) { <app-picto class="ln-tool-icon" [name]="t.family === 'mobile' ? 'mobile' : 'ecran'" /><b>{{ t.name }}</b> } @empty { @if (editable()) { <span class="ln-plus-cell">+ outil</span> } @else { <span class="ln-gap">—</span> } }
            </div>
            @let rd = readOf(s, i);
            <div class="ln-cell" [class.ln-flow]="!branched() && d.ordered" role="cell" [style.grid-column]="s.number + 1" style="grid-row: 5" [class.empty]="!produced(s).length && !rd.length" [class.ln-proposed]="anyProposed(produced(s)) || anyProposed(rd)">
              <!-- Lot 3 (Colbert) : une donnée lue qui n'arrive pas par la flèche entrante, « lu : » ; la flèche garde l'écrit. -->
              @if (editable()) {
                <!-- E1 (Camille §13, 6) : en mode « Modifier », deux lignes, « lu » et « écrit », chacune sa case. -->
                <span class="ln-sub" [attr.data-cell]="i + ':reads'" [class.ln-sel]="isSel(i, 'reads')" tabindex="-1" (click)="pick($event, i, 'reads')" (dblclick)="openAt(i, 'reads')">
                  @for (x of readsOf(s); track x.id) { <span class="ln-read">lu : {{ label(x) }}</span> } @empty { <span class="ln-plus-cell">+ lu</span> }</span>
                <span class="ln-sub" [attr.data-cell]="i + ':writes'" [class.ln-sel]="isSel(i, 'writes')" tabindex="-1" (click)="pick($event, i, 'writes')" (dblclick)="openAt(i, 'writes')">
                  @for (x of produced(s); track x.id) { <span>{{ label(x) }}</span> } @empty { <span class="ln-plus-cell">+ écrit</span> }</span>
              } @else {
              @for (x of rd; track x.id) { <span class="ln-read">lu : <a [routerLink]="['/objets', x.id]" [title]="x.name">{{ label(x) }}</a></span> }
              @for (x of produced(s); track x.id) { @if (branched() || !d.ordered) { <span>écrit</span> } <a [routerLink]="['/objets', x.id]" [title]="x.name">{{ label(x) }}</a> } @empty { @if (!rd.length) { <span class="ln-gap">—</span> } }
              }
            </div>
            @if (s.rupture; as r) {
              <!-- Le trait traverse toutes les bandes, jusqu'à l'éclair (fidélité à l'image). -->
              <!-- T1 (Camille) : deux ruptures voisines, la seconde étiquette descend d'une ligne, son trait s'allonge jusqu'à elle. -->
              @let row = 6 + ranks()[i];
              <div class="ln-cut" aria-hidden="true" [style.grid-column]="s.number + 2" [style.grid-row]="'2 / ' + row"></div>
              <div class="ln-cut-label" [class.low]="row === 7" [style.grid-column]="(s.number + 1) + ' / span 2'" [style.grid-row]="row" [title]="r.reason ?? ''">
                <span class="ln-bolt" aria-hidden="true"></span><b>{{ rupture(r).title }}</b><span>{{ rupture(r).name }}</span>
              </div>
            }
          }
          @if (cell(); as c) {
            <app-cell-editor [processId]="d.id" [target]="c" [style.left.px]="pos().left" [style.top.px]="pos().top" [style.width.px]="pos().width"
              (saved)="cellSaved($event)" (cancelled)="cellCancelled()" />
          }
        </div>
        </div>
        @if (renaming(); as rn) {
          <app-object-rename [objectId]="rn.id" [name]="rn.name" (renamed)="renamed($event)" (closed)="closeRename()" />
        } @else if (removal(); as rm) {
          <app-step-removal [processId]="d.id" [stepId]="rm" (removed)="removed($event)" (closed)="closeRemoval()" />
        } @else if (drawer(); as dr) {
          <!-- Tiroir sous la grille : il recouvre le texte des ruptures le temps de la saisie, qui revient à la fermeture. -->
          <app-step-drawer [processId]="d.id" [steps]="realSteps()" [phases]="l.phases" [start]="dr" (saved)="saved($event)" (closed)="close()" />
        } @else if (ruptures().length) {
          <ol class="ln-reasons">
            @for (s of ruptures(); track s.column.id) { <li><b>{{ rupture(s.rupture!).title }} · {{ s.rupture!.rupture }}</b> : {{ s.rupture!.reason ?? 'raison non renseignée' }}</li> }
          </ol>
        }
      }
      <!-- R4 (Camille, 02/12) : ce qui vient d'être saisi n'a pas l'air validé ; dit aussi en lecture. N5 : avant les replis.
           N4 : sur une vue sans étape, c'est le processus lui-même qui est proposé. -->
      @if (proposed(); as n) {
        <p class="ln-proposed-note"><span class="ln-dash" aria-hidden="true"></span>@if (!d.hasSteps) { Ce processus est proposé, non validé } @else { {{ n }} élément{{ n > 1 ? 's' : '' }} proposé{{ n > 1 ? 's' : '' }}, non validé{{ n > 1 ? 's' : '' }} }</p>
      }
      <!-- Contrôles (EV-13, Colbert) : pour l'architecte, jamais imprimés. -->
      <!-- Repliés (Haussman, 01/12) : sur la vue de l'image, une case vide est un choix ; le contrôle ne le reproche pas en clair. -->
      @if (d.warnings?.length && !(blank() && !d.hasSteps)) {
        <details class="ln-relabels no-print sl-act"><summary>{{ d.warnings!.length }} contrôle(s) de la vue</summary>
          <ul>@for (w of d.warnings; track $index) { <li>{{ w }}</li> }</ul></details>
      }
      @if (d.relabels?.length) {
        <details class="ln-relabels no-print sl-act"><summary>{{ d.relabels!.length }} case(s) disent un autre mot que le nom de l'objet</summary>
          <ul>@for (x of d.relabels; track x) { <li>{{ x }}</li> }</ul></details>
      }
      <!-- Pied de l'image : le référentiel, qui dit s'il est un jeu de démonstration ; imprimé. -->
      @if (model()) { <p class="ln-model">{{ model() }}</p> }
      <footer class="sl-foot sl-help no-print"><span>Étapes · qui · avec quel outil · ce qui passe · où ça casse</span><span class="sl-hint">@if (layout()?.phases?.length) { clic sur une phase : ses étapes · }<kbd>F</kbd> plein écran</span></footer>
    } @else if (error()) {
      <h1>Processus</h1>
      <div class="error" role="alert">{{ error() }}</div>
    } @else {
      <div class="card skeleton" aria-busy="true" aria-label="Chargement du processus"></div>
    }
  `,
  styles: `
    :host { display: block; --lab: calc(118px * var(--e));
      /* P8, seuil provisoire (Camille le fixera) : corps de 12 px dans les cases, 11 px pour les tâches, colonnes de 105 px,
         l'écartement de l'image du PO (13 étapes sur 1 600 px) : le DICT tient à 1920 menu ouvert. */
      --fmin: 12px; --fmin-t: 11px; --cmin: 105px;
      /* Plafond (PO, Haussman, 02/12) : une colonne n'est jamais plus large que celles du DICT à 1920 (13 étapes, ~110 px),
         même typographie ; un processus court est calé à gauche (Camille, note-calage-couloirs). */
      --cmax: 110px; }
    .ln-title { font-size: calc(46px * var(--e)); }
    .ln-grid { display: grid; grid-template-columns: var(--lab) repeat(var(--n), minmax(var(--cmin), var(--cmax))); justify-content: start; column-gap: calc(8px * var(--e)); row-gap: calc(10px * var(--e));
      position: relative; }
    .ln-scroll { overflow-x: auto; overscroll-behavior-x: contain; padding-bottom: 4px; }
    /* La grille a la largeur de ses colonnes : sans cela, les noms collants s'arrêteraient au bord de l'écran. */
    .ln-scroll > .ln-grid { min-width: calc(var(--lab) + var(--n) * (var(--cmin) + 8px * var(--e))); box-sizing: border-box;
      /* La pointe de la dernière flèche de données reste dans la grille : pas de défilement pour quelques pixels. */
      padding-right: 8px; }
    .ln-scroll:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }
    .ln-lab { display: flex; align-items: center; justify-content: center; padding: 8px; border-radius: 10px; background: var(--ink); color: var(--card);
      font-family: var(--display); font-weight: 900; font-size: calc(17px * var(--e)); text-align: center;
      /* Collant : un élément collant ne sort pas de sa zone de grille ; le nom couvre donc toute sa ligne, sur la largeur
         de la première colonne, et reste à gauche quand les étapes défilent. */
      grid-column: 1 / -1; justify-self: start; width: var(--lab); box-sizing: border-box;
      position: sticky; left: 0; z-index: 3; box-shadow: calc(8px * var(--e)) 0 0 var(--bg); }
    .ln-lab-ph { background: var(--bg); box-shadow: none; }
    .ln-phase { display: flex; align-items: center; min-width: 0; min-height: calc(64px * var(--e)); container-type: inline-size;
      padding: 6px calc(16px * var(--e)) 6px calc(16px * var(--e));
      background: var(--trait, var(--accent)); color: var(--sur, #fff); text-decoration: none; font-family: var(--display); font-weight: 900;
      line-height: 1.1; clip-path: polygon(0 0, calc(100% - 26px * var(--e)) 0, 100% 50%, calc(100% - 26px * var(--e)) 100%, 0 100%, calc(20px * var(--e)) 50%);
      print-color-adjust: exact; -webkit-print-color-adjust: exact; }
    .ln-pin { display: flex; align-items: center; gap: 12px; min-width: 0; }
    .ln-pname { min-width: 0; font-size: max(var(--fmin), min(calc(21px * var(--e)), 7cqi)); hyphens: auto; }
    /* Phase d'une seule étape (13 colonnes à 1920) : le numéro au-dessus du nom, qui garde la place. */
    @container (max-width: 220px) {
      .ln-pin { flex-direction: column; gap: 3px; text-align: center; }
      .ln-pname { font-size: max(var(--fmin), min(calc(18px * var(--e)), 17cqi)); hyphens: none; }
    }
    .ln-pnum { display: grid; place-items: center; flex: none; width: calc(32px * var(--e)); height: calc(32px * var(--e)); border-radius: 999px; background: var(--card);
      color: var(--trait, var(--accent)); font-size: calc(18px * var(--e)); }
    .ln-step { display: flex; flex-direction: column; gap: 6px; min-width: 0; padding: calc(12px * var(--e)) calc(10px * var(--e)); border-radius: 12px;
      background: var(--fond, var(--accent-soft)); border-top: 5px solid var(--trait, var(--accent)); container-type: inline-size;
      print-color-adjust: exact; -webkit-print-color-adjust: exact; }
    .ln-num { display: grid; place-items: center; align-self: center; width: calc(28px * var(--e)); height: calc(28px * var(--e)); border-radius: 999px;
      background: var(--trait, var(--accent)); color: var(--card); font-weight: 900; font-size: calc(15px * var(--e)); }
    .ln-name { color: var(--ink); text-decoration: none; text-align: center; font-family: var(--display); font-weight: 900; line-height: 1.12;
      font-size: max(var(--fmin), min(calc(18px * var(--e)), 13cqi)); hyphens: manual; overflow-wrap: break-word; }
    .ln-tasks { margin: 4px 0 0; padding-left: 1.05em; color: var(--ink); font-size: max(var(--fmin-t), min(calc(15px * var(--e)), 11.5cqi)); line-height: 1.25; }
    .ln-tasks li { margin: 2px 0; }
    .ln-cell { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 3px; min-width: 0; min-height: calc(60px * var(--e));
      padding: 6px; border-radius: 10px; background: var(--card); border: 1px solid var(--line); text-align: center; font-size: max(var(--fmin), calc(14px * var(--e))); line-height: 1.2; }
    .ln-cell a { color: inherit; text-decoration: none; overflow-wrap: anywhere; }
    .ln-cell a:hover, .ln-name:hover { text-decoration: underline; }
    .ln-tool { background: var(--app-fond); border-color: transparent; font-family: var(--display); }
    /* Un mot trop long pour la colonne se coupe par césure (« cartogra-phique »), pas au hasard. */
    .ln-tool b { font-weight: 800; hyphens: auto; overflow-wrap: break-word; }
    .ln-flow { position: relative; background: none; border: 0; border-bottom: 3px solid var(--accent); border-radius: 0; color: var(--ink); justify-content: flex-end;
      padding-bottom: 8px; }
    .ln-flow::after { content: ''; position: absolute; right: -6px; bottom: -8px; border: 6.5px solid transparent; border-left: 9px solid var(--accent); }
    .ln-gap { color: var(--muted); }
    .ln-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
    .ln-subtitle { margin-top: 4px; }
    .ln-icon { --picto: calc(30px * var(--e)); align-self: center; color: var(--trait, var(--accent)); }
    .ln-who-icon { --picto: calc(20px * var(--e)); color: var(--etape-trait, var(--accent)); }
    .ln-who-icon.auto { color: var(--muted); }
    .ln-tool-icon { --picto: calc(18px * var(--e)); color: var(--app-trait); }
    .ln-tool.mobile { background: var(--donnee-fond); }
    .ln-tool.mobile .ln-tool-icon { color: var(--hote-trait); }
    .ln-model { margin: calc(12px * var(--e)) 0 0; padding: 6px 14px; border-radius: 8px; background: var(--dom-2-trait); color: var(--dom-2-sur);
      font-size: calc(14px * var(--e)); font-weight: 700; print-color-adjust: exact; -webkit-print-color-adjust: exact; }
    .ln-relabels { margin-top: 8px; color: var(--muted); font-size: calc(14px * var(--e)); }
    .ln-auto { color: var(--muted); font-style: italic; }
    /* Le trait passe devant les cases de toutes les bandes et descend jusqu'à l'éclair. */
    .ln-cut { position: relative; z-index: 2; justify-self: start; width: 0; margin-left: calc(-4px * var(--e) - 1px); margin-bottom: calc(-14px * var(--e));
      border-left: 3px solid var(--bad); pointer-events: none; print-color-adjust: exact; -webkit-print-color-adjust: exact; }
    .ln-cut-label { display: flex; flex-direction: column; align-items: center; text-align: center; color: var(--bad); font-size: max(var(--fmin), calc(14px * var(--e)));
      line-height: 1.2; cursor: help; }
    .ln-cut-label b { font-weight: 900; }
    .ln-bolt { width: calc(16px * var(--e)); height: calc(24px * var(--e)); background: var(--bad);
      clip-path: polygon(55% 0, 10% 55%, 45% 55%, 30% 100%, 90% 40%, 55% 40%, 75% 0); print-color-adjust: exact; -webkit-print-color-adjust: exact; }
    .ln-reasons { margin: calc(14px * var(--e)) 0 0; padding-left: 1.2em; color: var(--ink); font-size: calc(15px * var(--e)); columns: 2; column-gap: 32px; }
    .ln-reasons li { margin: 3px 0; break-inside: avoid; }
    @media print {
      /* L'impression garde le resserrement sur une page : pas de plancher ni de défilement (seuil d'impression : Camille). */
      :host { --e: .6; --fmin: 0px; --fmin-t: 0px; --cmin: 0px; --cmax: 76px; } /* 76 px : une colonne du DICT sur une page A4 paysage */
      .ln-scroll { overflow: visible; }
      .ln-lab { position: static; box-shadow: none; }
      .ln-grid { column-gap: 4px; row-gap: 5px; }
      .ln-cell, .ln-step { padding: 4px; }
      .ln-reasons { margin-top: 6px; }
    }
  `,
})
export class ProcessLanesPage {
  api = inject(Api);
  private session = inject(Session);
  id = input<string>();
  detail = signal<Detail | null>(null);
  error = signal('');
  /** Point 5 de la fiche : l'outil par sa fonction (comme l'image, pour un public extérieur) ou par son nom. */
  toolsBy = signal<'fonction' | 'nom'>('fonction');
  branched = computed(() => nonLinear(this.detail()?.columns ?? []));
  editor = computed(() => this.session.can('contributeur') && !this.branched());
  layout = computed(() => { const d = this.detail(); return d ? laneLayout(d.columns) : null; });
  tracks = computed(() => {
    const steps = this.layout()?.steps ?? [];
    if (!this.branched()) return null;
    // En impression, --cmin vaut zéro et les colonnes reviennent au format compact.
    return 'var(--lab) ' + steps.map(s => s.column.gateway
      ? 'minmax(min(88px, var(--cmin)), calc(var(--cmax) + .8 * var(--cmin)))'
      : 'minmax(var(--cmin), calc(var(--cmax) + 1.25 * var(--cmin)))').join(' ');
  });
  realSteps = computed(() => (this.detail()?.hasSteps ? this.layout()?.steps ?? [] : []));
  /** Un processus sans étapes ni rien de relié (« Nouveau processus ») : la vue est vide, pas une colonne vide à son nom. */
  emptyHint = EMPTY_HINT;
  emptyOther = EMPTY_OTHER;
  emptyOtherLink = EMPTY_OTHER_LINK;
  blank = computed(() => Object.values(this.detail()?.columns[0]?.layers ?? {}).every((x) => !x.length));
  /** Mode « Modifier » (R2) : hors du mode, la vue se lit et se projette, aucun clic n'ouvre une saisie. */
  editMode = signal(false);
  /** Lot 3 : le contributeur modifie la vue, en mode « Modifier » (pas dans un état projeté d'un scénario, lu seulement). */
  editable = computed(() => this.editor() && this.editMode() && !!this.detail()?.hasSteps && !this.api.etat);
  drawer = signal<{ form: StepForm; known: Known } | null>(null);
  editing = computed(() => this.drawer()?.form.stepId ?? null);
  proposed = computed(() => proposedCount(this.detail()?.columns ?? []));
  anyProposed = anyProposed;
  ruptures = computed(() => (this.layout()?.steps ?? []).filter((s) => s.rupture));
  ranks = computed(() => cutRanks(this.layout()?.steps ?? []));

  constructor() {
    effect(() => {
      const id = this.id();
      this.detail.set(null);
      this.error.set('');
      if (!id) return;
      this.drawer.set(null);
      this.editMode.set(false);
      // R10 : en arrivant de « Nouveau processus », le mode est ouvert et le tiroir attend l'étape 1.
      const q = new URLSearchParams(location.search);
      const first = q.get('premiere') === '1';
      // C1 (Camille, rendu 1b) : après un collage, la vue s'ouvre en mode « Modifier » : il reste à remplir les colonnes.
      const modify = q.get('modifier') === '1';
      this.load(id).then(() => {
        if (id !== this.id() || !this.detail() || this.api.etat || this.branched()) return;
        if (first && this.editor() && !this.detail()?.hasSteps) { this.enter(); this.insertAt(0); }
        // M11 : « Modifier » depuis la vue en cartes d'un processus vide ouvre la saisie de la première étape.
        else if (modify && this.editor() && !this.detail()?.hasSteps) { this.enter(); this.insertAt(0); }
        else if (modify && this.editor()) { this.enter(); this.select({ index: 0, field: 'roles' }); }
      });
    });
    this.api.get('/summary').then((x) => this.model.set(x?.modelName ?? '')).catch(() => undefined);
  }

  private load(id: string): Promise<void> {
    return this.api.get(`/processus/${encodeURIComponent(id)}`).then((d) => {
      if (id !== this.id()) return;
      this.detail.set(d);
      if (this.branched()) this.leave();
    }).catch((e) => this.error.set((e as Error).message));
  }

  /** « + » avant l'étape d'indice i (0 : en tête ; n : à la fin) : formulaire vide, phase de l'étape d'avant. */
  insertAt(i: number) {
    const steps = this.realSteps();
    const after = steps.length ? afterValue(steps, i) : '';
    this.drawer.set({ form: emptyForm(after, phaseFor(steps, this.layout()?.phases ?? [], after)), known: {} });
  }

  edit(s: LaneStep) { this.cell.set(null); this.removal.set(null); this.drawer.set(prefill(s.column)); }

  // ---------------------------------------------------------------------------------------- E3 : retirer
  /** Étape dont le menu ⋯ est ouvert, et étape dont le retrait est demandé (tiroir des dépendances). */
  menu = signal<string | null>(null);
  removal = signal<string | null>(null);
  toggleMenu(stepId: string) { this.menu.set(this.menu() === stepId ? null : stepId); }
  /** Un clic hors du menu ⋯ le ferme. */
  outside(e: Event) { if (this.menu() && !(e.target as HTMLElement).closest('.ln-menu, .ln-more')) this.menu.set(null); }
  // ---------------------------------------------------------------------------------------- E4 : renommer partout
  renaming = signal<{ id: string; name: string } | null>(null);
  renameTargets = renameTargets;
  askRename(o: { id: string; name: string }) { this.menu.set(null); this.cell.set(null); this.drawer.set(null); this.removal.set(null); this.renaming.set(o); }
  closeRename() { this.renaming.set(null); }
  async renamed(label: string) {
    const id = this.detail()?.id;
    this.renaming.set(null);
    if (!id) return;
    await this.load(id);
    this.refreshUndo();
    this.note(`Renommé : ${label.replace(' renommé en ', ' → ')}. « Défaire » remet le nom.`);
  }

  askRemove(stepId: string) {
    this.renaming.set(null);
    this.menu.set(null);
    this.cell.set(null);
    this.drawer.set(null);
    this.removal.set(stepId);
  }
  closeRemoval() {
    const id = this.removal();
    this.removal.set(null);
    const i = id ? this.indexOf(id) : -1;
    if (i >= 0) this.select({ index: i, field: this.sel()?.field ?? 'name' });
  }
  /** Suppr sur une case Acteurs, Outils ou Flux : la case est vidée en un geste, par le plan ; « Défaire » la remet. */
  async emptyCell(i: number, field: CellField) {
    const s = this.realSteps()[i];
    const id = this.detail()?.id;
    if (!s || !id) return;
    if (!cellValues(s.column, field).length) { this.note(`Rien à vider : la case est déjà vide.`); return; }
    const { form, known } = cellForm(s.column, field, []);
    try {
      let choices: Record<string, string> = {};
      let r: PlanResult = await this.api.post('/plan/simulation', planInput({ processId: id }, form, choices));
      const auto = autoChoices(r, known, choices);
      if (Object.keys(auto).length) { choices = auto; r = await this.api.post('/plan/simulation', planInput({ processId: id }, form, choices)); }
      if (r.problems.length || r.lines.some((l) => l.state === 'a-choisir' && !choices[l.key])) {
        this.note(`Pas vidé : ${r.problems[0] ?? 'un nom de l’étape est à choisir ; ouvrez la case.'}`);
        return;
      }
      await this.api.post('/plan/application', { ...planInput({ processId: id }, form, choices), undoLabel: emptiedUndo(field, s.number) });
      await this.load(id);
      this.refreshUndo();
      this.note(emptiedNote(field, s.number));
      const j = this.indexOf(s.column.id);
      if (j >= 0) this.select({ index: j, field });
    } catch (e) {
      this.note(`Pas vidé : ${(e as ApiError).problems?.[0] ?? (e as Error).message}`);
    }
  }
  async removed(label: string) {
    const id = this.detail()?.id;
    this.removal.set(null);
    this.sel.set(null);
    if (!id) return;
    await this.load(id);
    this.refreshUndo();
    this.note(`Retiré : ${label.replace(/ retirée$/, '')}. « Défaire » la remet.`);
  }
  close() { this.drawer.set(null); }
  enter() { this.editMode.set(true); this.refreshUndo(); }

  // ---------------------------------------------------------------------------------------- E2 : annuler
  undo = signal<{ label: string } | null>(null);
  private router = inject(Router);
  undoNote = signal('');
  private noteTimer: ReturnType<typeof setTimeout> | undefined;
  /** U2 : la confirmation reste environ 6 secondes. */
  private note(text: string) { clearTimeout(this.noteTimer); this.undoNote.set(text); this.noteTimer = setTimeout(() => this.undoNote.set(''), 6000); }
  refreshUndo() { this.api.get('/plan/annulation').then((u) => this.undo.set(u && !u.scenarioId ? u : null)).catch(() => this.undo.set(null)); }
  ctrlZ(e: KeyboardEvent) {
    if (!(e.ctrlKey || e.metaKey) || e.key.toLowerCase() !== 'z' || e.shiftKey || !this.editMode() || this.cell()) return;
    if ((e.target as HTMLElement).closest('input, textarea, select, app-step-drawer')) return;
    e.preventDefault();
    this.undoLast();
  }
  async undoLast() {
    const u = this.undo();
    const id = this.detail()?.id;
    if (!u || !id) return;
    try {
      await this.api.post('/plan/annulation', {});
      this.note(`Défait : ${u.label}.`);
      this.cell.set(null);
      this.drawer.set(null);
      this.removal.set(null);
      this.renaming.set(null);
      // L'annulation peut avoir retiré le processus lui-même (créé par collage) : on revient alors aux chaînes.
      if (u.label.startsWith('processus ')) { this.router.navigate(['/chaines']); return; }
      await this.load(id);
      if (this.error()) { this.router.navigate(['/chaines']); return; }
    } catch (e) {
      this.note(`Pas défait : ${(e as ApiError).problems?.[0] ?? (e as Error).message}`);
    }
    this.refreshUndo();
  }
  /** « Terminer » : tout est déjà enregistré ; le tiroir se ferme avec le mode. */
  leave() { this.drawer.set(null); this.renaming.set(null); this.removal.set(null); this.menu.set(null); this.cell.set(null); this.sel.set(null); this.editMode.set(false); }
  /** Échap : la saisie d'une case l'arrête elle-même ; puis le tiroir, la sélection, enfin le mode (EV-18 §1). */
  escape() {
    if (this.cell()) this.cellCancelled();
    else if (this.menu()) this.menu.set(null);
    else if (this.renaming()) this.closeRename();
    else if (this.removal()) this.closeRemoval();
    else if (this.drawer()) this.close();
    else if (this.sel()) this.sel.set(null);
    else if (this.editMode()) this.leave();
  }

  // ---------------------------------------------------------------------------------------- E1 : saisie dans la case
  /** Case sélectionnée (étape et champ) ; elle suit l'étape quand la vue se relit. */
  sel = signal<{ stepId: string; field: CellField } | null>(null);
  /** Case en saisie, et où poser le cadre (au moins 240 px, par-dessus les voisines ; la grille ne bouge pas). */
  cell = signal<CellTarget | null>(null);
  pos = signal({ left: 0, top: 0, width: 240 });
  /** Dernière modification enregistrée (E2 : « Annuler : … »). */
  lastChange = signal('');
  private host = inject(ElementRef<HTMLElement>);

  isSel(i: number, field: CellField): boolean {
    const x = this.sel();
    return !!x && x.field === field && this.realSteps()[i]?.column.id === x.stepId;
  }
  private indexOf(stepId: string): number { return this.realSteps().findIndex((s) => s.column.id === stepId); }
  private el(i: number, field: CellField): HTMLElement | null { return this.host.nativeElement.querySelector(`[data-cell="${i}:${field}"]`); }

  select(c: Cell | null) {
    const s = c && this.realSteps()[c.index];
    if (!c || !s) return;
    this.sel.set({ stepId: s.column.id, field: c.field });
    setTimeout(() => this.el(c.index, c.field)?.focus({ preventScroll: false }));
  }

  /** Clic : sélectionne la case (en mode « Modifier » seulement ; en lecture, les liens mènent aux fiches). */
  pick(e: Event, i: number, field: CellField) {
    if (!this.editable()) return;
    e.preventDefault();
    e.stopPropagation();
    this.select({ index: i, field });
  }

  openAt(i: number, field: CellField, typed = '') {
    if (!this.editable()) return;
    const s = this.realSteps()[i];
    if (!s) return;
    this.drawer.set(null);
    this.sel.set({ stepId: s.column.id, field });
    this.place(i, field);
    this.cell.set({ column: s.column, field, number: s.number, insert: null, typed });
  }

  /** « + » avant l'étape d'indice i (n : à la fin) : le cadre du nom de l'étape nouvelle, posé à cet endroit. */
  insertCell(i: number) {
    const steps = this.realSteps();
    if (!steps.length) { this.insertAt(0); return; }
    const after = afterValue(steps, i);
    this.drawer.set(null);
    this.sel.set(null);
    this.place(Math.min(i, steps.length - 1), 'name', i >= steps.length);
    this.cell.set({ column: null, field: 'name', number: i + 1, typed: '',
      insert: { after, phase: phaseFor(steps, this.layout()?.phases ?? [], after), rupture: ruptureAt(steps, after), between: this.between(i),
        phases: phaseChoice(steps, this.layout()?.phases ?? [], i) } });
  }

  /** A1 : « entre 6 « Affectation au secteur » et 7 « Prise de contact » », « en tête », « à la fin ». */
  private between(i: number): string {
    const steps = this.realSteps();
    const n = (k: number) => `${k + 1} « ${steps[k].column.name} »`;
    if (i === 0) return `en tête, avant ${n(0)}`;
    if (i >= steps.length) return `à la fin, après ${n(steps.length - 1)}`;
    return `entre ${n(i - 1)} et ${n(i)}`;
  }

  private place(i: number, field: CellField, end = false) {
    const grid = this.host.nativeElement.querySelector('.ln-grid') as HTMLElement | null;
    const target = this.el(i, field) ?? (this.host.nativeElement.querySelectorAll('.ln-step')[i] as HTMLElement | undefined) ?? null;
    if (!grid || !target) return;
    const g = grid.getBoundingClientRect();
    const r = target.getBoundingClientRect();
    const col = (this.host.nativeElement.querySelectorAll('.ln-step')[i] as HTMLElement).getBoundingClientRect();
    const width = Math.max(240, col.width);
    const right = end || anchorRight(i, this.realSteps().length);
    this.pos.set({ left: (right ? col.right - width : col.left) - g.left, top: r.top - g.top, width });
  }

  /** Touches sur la grille, hors saisie : flèches, Tab, Entrée ou F2, frappe directe. */
  gridKey(e: KeyboardEvent) {
    const x = this.sel();
    if (!this.editable() || !x || this.cell() || (e.target as HTMLElement).closest('app-cell-editor')) return;
    const c: Cell = { index: this.indexOf(x.stepId), field: x.field };
    if (c.index < 0) return;
    const n = this.realSteps().length;
    if (e.key.startsWith('Arrow')) { const to = arrowCell(n, c, e.key); if (to) { e.preventDefault(); this.select(to); } return; }
    if (e.key === 'Tab') { const to = nextCell(n, c, e.shiftKey ? -1 : 1); if (to) { e.preventDefault(); this.select(to); } return; }
    if (e.key === 'Enter' || e.key === 'F2') { e.preventDefault(); this.openAt(c.index, c.field); return; }
    // E3 (maquette §7 ; Camille et Haussman) : Suppr vide une case Acteurs, Outils ou Flux ; sur la case de l'étape (nom,
    // tâches), il ouvre le tiroir de retrait. Jamais pendant la saisie.
    if (e.key === 'Delete') { e.preventDefault(); if (EMPTIABLE.includes(c.field)) this.emptyCell(c.index, c.field); else this.askRemove(x.stepId); return; }
    if (typingKey(e)) { e.preventDefault(); this.openAt(c.index, c.field, e.key); }
  }

  cellCancelled() {
    const x = this.sel();
    this.cell.set(null);
    if (x) this.select({ index: this.indexOf(x.stepId), field: x.field });
  }

  /** Case enregistrée : la vue se relit ; Entrée garde la case, Tab ouvre la suivante (au bout, une étape nouvelle). */
  async cellSaved(r: CellSaved) {
    const t = this.cell();
    const id = this.detail()?.id;
    if (!t || !id) return;
    if (r.changed) { this.lastChange.set(r.summary); this.undoNote.set(''); await this.load(id); this.refreshUndo(); }
    this.cell.set(null);
    const i = this.indexOf(r.stepId);
    if (i < 0) return;
    const field: CellField = t.column ? t.field : 'name';
    if (r.move === 0) { this.select({ index: i, field }); return; }
    const to = nextCell(this.realSteps().length, { index: i, field }, r.move);
    if (to) { this.select(to); setTimeout(() => this.openAt(to.index, to.field)); }
    else if (r.move === 1) setTimeout(() => this.insertCell(this.realSteps().length));
    else this.select({ index: i, field });
  }
  readsOf(s: LaneStep) { return (s.column.layers['donnees'] ?? []).filter((d) => d.via === 'lu' || d.via === 'lu et écrit'); }
  cellInfo = CELL_INFO;

  /** Enregistré : la vue se relit ; après un ajout, le tiroir se rouvre pour l'étape suivante, à la suite de la nouvelle. */
  async saved(stepId: string) {
    const added = !this.drawer()?.form.stepId;
    const id = this.detail()?.id;
    if (!id) return;
    await this.load(id);
    this.refreshUndo();
    const steps = this.realSteps();
    const i = steps.findIndex((s) => s.column.id === stepId);
    if (added && i >= 0) this.insertAt(i + 1); else this.close();
  }

  autoText = automaticText;
  /** R1 : acteurs, « Système (exécution automatique) », ou une case vide quand rien n'est renseigné. */
  whoOf(s: LaneStep) { return whoCell(s.column.layers['qui'] ?? [], s.column.automatic); }
  toolsOf(s: LaneStep) { return tools(s.column.layers['applications'] ?? [], this.toolsBy()); }
  produced(s: LaneStep) { return producedData(s.column.layers['donnees'] ?? []); }
  /** Données lues hors flèche entrante (l'étape d'avant, dans l'ordre affiché, phases comprises). */
  readOf(s: LaneStep, i: number) { if (this.branched() || !this.detail()?.ordered) return this.readsOf(s); const prev = this.layout()?.steps[i - 1]; return readData(s.column.layers['donnees'] ?? [], prev ? prev.column.layers['donnees'] ?? [] : null); }
  rupture = ruptureLabel;
  label = cellLabel;
  bands = LANE_BANDS;
  subtitle = computed(() => lanesSubtitle(this.toolsBy()));
  /** Nom du référentiel, en pied (« Hydréane … (jeu de démonstration) »). */
  model = signal('');
  /** Teinte d'une phase (`phaseHue`) : jetons des domaines, clair et sombre. */
  trait(phase: number | null): string | null { const h = phaseHue(phase); return h ? `var(--dom-${h}-trait)` : null; }
  sur(phase: number | null): string | null { const h = phaseHue(phase); return h ? `var(--dom-${h}-sur)` : null; }
  fond(phase: number | null): string | null { const h = phaseHue(phase); return h ? `var(--dom-${h}-fond)` : null; }
}
