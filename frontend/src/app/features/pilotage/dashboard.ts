import { ElementType } from '../../design-system/molecules/element-type';
import { ProjectHeader } from '../../pages/project-header';
import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../../api';
import { Session } from '../../session';
import { RetryNotice } from '../../design-system/molecules/retry-notice';
import { byDate, frDay, sheetNotices, shortLabel, verdict, type SheetPage } from '../../project-sheet-model';
import { scope, sections, neighbours, type Matrix, type Project } from './model';

@Component({
  imports: [ElementType, ProjectHeader, RouterLink, RetryNotice],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.css',
})
export class ProjectDashboard {
  private api = inject(Api);
  readonly session = inject(Session);
  readonly id = input.required<string>();
  readonly vue = input<string>();
  readonly canStudy = computed(() => !this.session.business() && !this.api.etat);
  readonly delivery = computed(() => this.canStudy() && this.vue() === 'etude');
  readonly data = signal<Project | null>(null);
  readonly matrix = signal<Matrix | null>(null);
  readonly matrixFailed = signal(false);
  readonly related = computed(() => this.matrix() ? neighbours(this.matrix()!, this.id()) : []);
  readonly sheet = signal<SheetPage | null>(null);
  readonly notices = computed(() => sheetNotices(this.sheet()));
  readonly failed = signal(false);
  readonly studyFailed = signal(false);
  readonly retry = signal(0);
  readonly impacts = computed(() => scope(this.data()?.impacts ?? []));
  readonly blocks = computed(() => sections(this.data()?.vision ?? [], this.delivery())
    .filter(block => !this.delivery() || block.items.some(i => ['Plateau', 'WorkPackage'].includes(i.concept))));
  readonly milestones = computed(() => {
    const sheet = this.sheet();
    if (!sheet) return [];
    const changes = new Map<string, SheetPage['changes']>();
    for (const change of sheet.changes) {
      const group = changes.get(change.stepId) ?? [];
      group.push(change);
      changes.set(change.stepId, group);
    }
    return byDate(sheet.milestones).map(step => ({ ...step, changes: changes.get(step.stepId) ?? [] }));
  });
  readonly label = (name: string) => /^[SJ]\d+ · /.test(name) ? shortLabel(name) : name;
  readonly chosen = computed(() => this.sheet()?.scenarios.filter(o => o.status === 'Retenu') ?? []);
  readonly kinds: Record<string, string> = { Requirement: 'Exigence', Constraint: 'Contrainte', Deliverable: 'Livrable', Gap: 'Écart' };
  readonly checks = computed(() => this.data()?.vision?.filter(o => Object.hasOwn(this.kinds, o.concept)) ?? []);
  readonly date = frDay;
  readonly verdict = verdict;

  constructor() {
    effect(cleanup => {
      const id = encodeURIComponent(this.id());
      this.retry();
      let active = true;
      cleanup(() => { active = false; });
      this.failed.set(false);
      this.data.set(null);
      this.api.get<Project>('/projects/' + id)
        .then(p => { if (active) this.data.set(p); })
        .catch(() => { if (active) this.failed.set(true); });
    });
    effect(cleanup => {
      this.retry();
      this.studyFailed.set(false);
      this.sheet.set(null);
      this.matrix.set(null);
      this.matrixFailed.set(false);
      if (!this.delivery()) return;
      let active = true;
      cleanup(() => { active = false; });
      this.api.get<Matrix>('/projects/adherences')
        .then(m => { if (active) this.matrix.set(m); })
        .catch(() => { if (active) this.matrixFailed.set(true); });
      this.api.get<SheetPage>('/projects/' + encodeURIComponent(this.id()) + '/page')
        .then(s => { if (active) this.sheet.set(s); })
        .catch(() => { if (active) this.studyFailed.set(true); });
    });
  }

  reload() { this.retry.update(v => v + 1); }
  print() { window.print(); }
}
