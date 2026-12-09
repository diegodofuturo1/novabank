import { Routes } from '@angular/router';

/** Rotas filhas do backoffice, carregadas sob demanda (loadChildren) só para quem é admin. */
export default [
  {
    path: '',
    loadComponent: () => import('./accounts-list.page'),
    title: 'Backoffice',
  },
] satisfies Routes;
