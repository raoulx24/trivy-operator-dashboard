import { provideHttpClient, withInterceptors, withXhr } from '@angular/common/http';
import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
  provideZoneChangeDetection,
} from '@angular/core';
import { Title } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';

import { provideApiConfiguration } from '@api/api-configuration';
import { httpErrorLoggingInterceptor } from '@core/interceptors/http-error-logging.interceptor';
import { kubernetesContextInterceptor } from '@core/interceptors/kubernetes-context.interceptor';
import { sessionExpiredInterceptor } from '@core/interceptors/session-expired.interceptor';
import { provideLogging } from '@core/logging/provide-logging';
import { LocalStoragePersistenceService } from '@core/persistence/local-storage-persistence.service';
import { PersistenceService } from '@core/persistence/persistence.service';
import { DarkModeService } from '@core/services/dark-mode.service';
import { MainAppInitService, initializeAppFactory } from '@core/services/main-app-init.service';
import { MessageService } from '@openng/optimus-ui/api';
import { provideOptimus } from '@openng/optimus-ui/config';
import { environment } from '../environments/environment';
import { routes } from './app.routes';
import { variantInterceptors, variantProviders, variantRouterFeatures } from './app.variant-providers';
import { trivyOperatorDashboardPreset } from './themes/trivy-operator-dashboard.preset';

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideBrowserGlobalErrorListeners(),
    provideHttpClient(
      withXhr(),
      withInterceptors([
        httpErrorLoggingInterceptor,
        kubernetesContextInterceptor,
        sessionExpiredInterceptor,
        ...variantInterceptors,
      ]),
    ),
    provideRouter(routes, ...variantRouterFeatures),
    provideApiConfiguration(environment.baseUrl),
    { provide: PersistenceService, useClass: LocalStoragePersistenceService },
    MainAppInitService,
    Title,
    MessageService,
    provideLogging(),
    provideAppInitializer(() => initializeAppFactory(inject(MainAppInitService))),
    provideOptimus({
      ripple: true,
      theme: {
        preset: trivyOperatorDashboardPreset,
        options: {
          darkModeSelector: `.${DarkModeService.DARK_MODE_SELECTOR}`,
          cssLayer: {
            name: 'optimus',
            order: 'tailwind, optimus, app-layer',
          },
        },
      },
    }),
    ...variantProviders,
  ],
};
