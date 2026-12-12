import { EnvironmentProviders, makeEnvironmentProviders } from '@angular/core';

import { HubConnectionFactory } from '@core/signalr/hub-connection-factory';
import { DemoFixtureStore } from './data/demo-fixture-store';
import { coreRoutes } from './handlers/core.routes';
import { homeRoutes } from './handlers/home.routes';
import { pageRoutes } from './handlers/pages.routes';
import { reportRoutes } from './handlers/report.routes';
import { DEMO_ROUTES, DemoRouter } from './http/demo-router';
import { NoopHubConnectionFactory } from './signalr/noop-hub-connection-factory';

// the demo backend: the fixture store, the routes and hubs that never connect (the interceptor is added separately,
// see app.variant-providers.demo.ts)
export function provideDemoBackend(): EnvironmentProviders {
  return makeEnvironmentProviders([
    DemoFixtureStore,
    DemoRouter,
    { provide: DEMO_ROUTES, useValue: [...coreRoutes, ...reportRoutes, ...homeRoutes, ...pageRoutes] },
    // an instance, not useClass: the subclass would be built by the factory it inherits from HubConnectionFactory
    // (providedIn root, useFactory), i.e. the real SignalR one
    { provide: HubConnectionFactory, useValue: new NoopHubConnectionFactory() },
  ]);
}
