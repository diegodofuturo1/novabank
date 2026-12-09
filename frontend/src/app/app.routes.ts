import { Routes } from '@angular/router';
import { authCallbackRedirect, authGuard, guestGuard, roleGuard } from './core/auth/auth.guards';
import { Shell } from './layout/shell';

/**
 * Cada página é carregada sob demanda (lazy loading): loadComponent/loadChildren com import() dinâmico
 * gera um arquivo JS separado por rota. O bundle inicial leva só o shell e o que é comum.
 * As páginas usam `export default`, por isso o import() não precisa de `.then(m => m.Pagina)`.
 */
export const routes: Routes = [
  // Volta do Keycloak: o login já foi concluído pelo app initializer; só decide para onde ir
  { path: 'callback', redirectTo: authCallbackRedirect },
  {
    path: 'login',
    canMatch: [guestGuard],
    loadComponent: () => import('./features/auth/login.page'),
    title: 'Entrar',
  },
  {
    path: '',
    component: Shell,
    canMatch: [authGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'inicio' },
      {
        path: 'inicio',
        loadComponent: () => import('./features/dashboard/dashboard.page'),
        title: 'Início',
      },
      {
        path: 'contas/nova',
        loadComponent: () => import('./features/accounts/open-account/open-account.page'),
        title: 'Abrir conta',
      },
      {
        path: 'contas/:id/extrato',
        loadComponent: () => import('./features/statement/statement.page'),
        title: 'Extrato',
      },
      {
        path: 'contas/:id',
        loadComponent: () => import('./features/accounts/detail/account-detail.page'),
        title: 'Conta',
      },
      {
        path: 'transferir',
        loadComponent: () => import('./features/transfers/transfer.page'),
        title: 'Transferir',
      },
      {
        path: 'notificacoes',
        loadComponent: () => import('./features/notifications/notifications.page'),
        title: 'Notificações',
      },
      {
        path: 'admin',
        canMatch: [roleGuard('admin')],
        loadChildren: () => import('./features/admin/admin.routes'),
      },
    ],
  },
  {
    path: '**',
    loadComponent: () => import('./features/not-found/not-found.page'),
    title: 'Página não encontrada',
  },
];
