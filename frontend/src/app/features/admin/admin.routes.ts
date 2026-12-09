import { Routes } from '@angular/router';

/** Rotas filhas do backoffice, carregadas sob demanda (loadChildren) só para quem é admin. */
export default [
  {
    path: '',
    loadComponent: () => import('./accounts-list.page'),
    title: 'Backoffice',
  },
  {
    path: 'filas',
    loadComponent: () => import('./dead-letters.page'),
    title: 'Filas de notificação',
  },
] satisfies Routes;
