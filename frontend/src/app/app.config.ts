import { ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withComponentInputBinding, withHashLocation } from '@angular/router';
import { isStatic } from './static-data';
import { routes } from './app.routes';
import { Session } from './session';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // En file://, pas d'adresse réécrite par un serveur : les routes passent dans le fragment (#/objets/…).
    isStatic() ? provideRouter(routes, withComponentInputBinding(), withHashLocation()) : provideRouter(routes, withComponentInputBinding()),
    // La session est connue avant le premier affichage : les gardes de routes en dépendent.
    provideAppInitializer(() => inject(Session).refresh()),
  ],
};
