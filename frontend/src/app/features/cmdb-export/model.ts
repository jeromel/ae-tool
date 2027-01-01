export interface Step { scenarioId:string; stepId:string; label:string }
export interface Options {
  columns:{key:string; label:string}[];
  projects:{id:string; name:string; steps:Step[]}[];
}
export interface Preview { label:string; headers:string[]; rows:string[][]; total:number; warnings:string[]; token:string }
export interface Draft {
  mode:'selection' | 'current' | 'target' | 'delta';
  objectIds:string[];
  projectId:string | null;
  step:Step | null;
  columns:string[];
}

export function request(draft: Draft) {
  const {mode, step} = draft;
  const objectIds = mode === 'selection' ? [...new Set(draft.objectIds)] : [];
  const projectId = mode === 'selection' ? null : draft.projectId;
  if (mode === 'selection' ? !objectIds.length : !projectId) return null;
  const projected = mode === 'target' || mode === 'delta';
  if (projected && (!step?.stepId || !step.scenarioId)) return null;
  const columns = [...new Set(draft.columns)];
  if (mode === 'delta' && !columns.includes('@change')) columns.unshift('@change');
  if (!columns.length) return null;
  return {mode, objectIds, projectId, columns, ...(projected ? {scenarioId:step!.scenarioId,stepId:step!.stepId} : {})};
}

export function initialColumns(columns: Options['columns']): string[] {
  return columns.some(column => column.key === '@id') ? ['@id'] : [];
}
