import { afterNextRender, ElementRef, inject, Injector } from '@angular/core';
import { Router } from '@angular/router';

/** Capturer la destination précédente à la création, retrouver son lien après la lecture asynchrone. */
export function injectReturnFocus() {
  const host = inject<ElementRef<HTMLElement>>(ElementRef);
  const injector = inject(Injector);
  let previous = inject(Router).lastSuccessfulNavigation()?.finalUrl?.root.children['primary']?.segments;
  return (attributes: Record<string, string>) => {
    const area = previous?.[0]?.path;
    const id = previous?.[1]?.path;
    previous = undefined;
    const attribute = area && attributes[area];
    if (!attribute || !id) return;
    afterNextRender(() => {
      const link = host.nativeElement.querySelector<HTMLElement>('[' + attribute + '="' + CSS.escape(id) + '"]');
      link?.focus({ preventScroll: true });
      link?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
    }, { injector });
  };
}
