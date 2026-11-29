/**
 * Couleurs du thème lues dans la feuille commune (EV-09), pour les dessins SVG : leurs attributs n'acceptent pas var(),
 * et une image téléchargée doit garder ses couleurs. Le repli sert hors navigateur (tests) ou si le jeton manque.
 */
export function themeColor(token: string, fallback: string): string {
  try {
    const v = getComputedStyle(document.documentElement).getPropertyValue(token).trim();
    return v || fallback;
  } catch {
    return fallback;
  }
}

/** Les jetons dont un dessin a besoin, lus une fois à sa construction. */
export function themePalette() {
  const c = (t: string, f: string) => themeColor(t, f);
  return {
    ink: c('--ink', '#1e1b4b'), muted: c('--muted', '#5b5a7a'), line: c('--line', '#ecebf7'), surface: c('--surface', '#f6f5ff'),
    card: c('--card', '#ffffff'), accent: c('--accent', '#5b4ff5'), signal: c('--signal', '#ffc21a'), warn: c('--warn', '#b84605'),
    ok: c('--ok', '#13865c'),
    donnee: [c('--donnee-fond', '#fff6d6'), c('--donnee-trait', '#c99a06')] as [string, string],
    application: [c('--app-fond', '#e2f4fd'), c('--app-trait', '#12a8f3')] as [string, string],
    etape: [c('--etape-fond', '#e4fbf3'), c('--etape-trait', '#13865c')] as [string, string],
    hote: [c('--hote-fond', '#fff1e6'), c('--hote-trait', '#f08a3c')] as [string, string],
    poste: [c('--poste-fond', '#f2e4fb'), c('--poste-trait', '#962ee1')] as [string, string],
  };
}
