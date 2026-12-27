import { Routes } from '@angular/router';

// the routes that exist only in development. The production and demo builds replace this file (angular.json) with
// app.dev-routes.prod.ts, so none of these pages reach their bundles.

export const devRoutes: Routes = [
  {
    path: 'test1',
    loadComponent: () => import('@features/playground/tests.component').then((m) => m.TestsComponent),
    data: { title: 'Test1' },
  },
];
