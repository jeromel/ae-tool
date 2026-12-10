/**
 * Adresse complète d'une route de l'interface, résolue sur la balise <base> : l'outil peut être publié sous un
 * sous-dossier (« /outil-AE/ » derrière nginx). Pour une navigation hors du routeur (rechargement complet, nouvel
 * onglet), un « /applications » absolu sortirait du sous-dossier (anomalie vue par le PO le 10/12).
 */
export function appUrl(route: string, base: string = document.baseURI): string {
  return new URL(route.replace(/^\/+/, ''), base).href;
}
