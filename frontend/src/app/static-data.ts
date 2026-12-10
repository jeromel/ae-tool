/**
 * Refonte statique (décision 026, option A) : la même interface, ouverte sans serveur. Chaque lecture de l'API est une
 * réponse calculée d'avance, posée dans `data/<jalon>/<clé>.js`, un script classique qui appelle `__aeData`. Un script
 * classique se charge en file://, un fetch ou un module non.
 */
declare global {
  interface Window {
    __AE_STATIQUE__?: boolean;
    __aeData?: (key: string, body: unknown) => void;
  }
}

export const isStatic = (): boolean => typeof window !== 'undefined' && window.__AE_STATIQUE__ === true;

/** Nom de fichier d'une route : la route encodée, « % » remplacé par « ~ » (sûr sur tout système de fichiers). */
export function dataKey(path: string): string {
  return encodeURIComponent(path.replace(/^\//, '')).replace(/[!'()*.]/g, (c) => '%' + c.charCodeAt(0).toString(16).toUpperCase()).replace(/%/g, '~');
}

const waiting = new Map<string, (body: unknown) => void>();

/** Lit une réponse calculée d'avance ; null si elle n'a pas été calculée (l'appelant en fait un 404). */
export function readStatic(path: string, jalon: string): Promise<unknown | null> {
  const key = dataKey(path);
  window.__aeData ??= (k, body) => waiting.get(k)?.(body);
  return new Promise((resolve) => {
    const script = document.createElement('script');
    waiting.set(key, (body) => { waiting.delete(key); script.remove(); resolve(body); });
    script.onerror = () => { waiting.delete(key); script.remove(); resolve(null); };
    script.src = `data/${jalon}/${key}.js`;
    document.head.appendChild(script);
  });
}
