import { DemoRoute, fixtureRoute } from '../http/demo-route';

// what the app reads at startup and in its shell (nav bar, bell, data health)
export const coreRoutes: DemoRoute[] = [
  fixtureRoute('api/auth/me'),
  // scan on demand is off in the demo, so its hub never starts and its actions stay hidden
  fixtureRoute('api/backend-settings'),
  // the GitHub releases are public facts: their dates stay as published
  fixtureRoute('api/app-versions', { shiftDates: false }),
  fixtureRoute('api/app-versions/latest', { shiftDates: false }),
  fixtureRoute('api/app-versions/current-version'),
  fixtureRoute('api/kubernetes-contexts'),
  fixtureRoute('api/watcher-status'),
  fixtureRoute('api/alerts'),
  fixtureRoute('api/severities'),
];
