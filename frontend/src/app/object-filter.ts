export interface ObjectFilter { layer: string; type: string; status: string; q: string }
export const maxFilterBytes = 16384;
const keys = ['layer', 'type', 'status', 'q'] as const;

export function readFilter(text: string): ObjectFilter {
  const value = JSON.parse(text);
  if (!value || value.version !== 1 || Object.keys(value).length !== keys.length + 1 ||
      keys.some(k => typeof value[k] !== 'string' || /[\u0000-\u001f]/.test(value[k])) ||
      !keys.some(k => value[k].trim()) || new TextEncoder().encode(text).length > maxFilterBytes)
    throw new Error('Filtre incompatible');
  const { layer, type, status, q } = value;
  return { layer, type, status, q };
}
