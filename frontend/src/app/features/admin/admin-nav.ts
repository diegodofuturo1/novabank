import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';

/** Abas do backoffice. */
@Component({
  selector: 'app-admin-nav',
  imports: [RouterLink, RouterLinkActive],
  template: `
    <nav class="tabs" aria-label="Backoffice">
      <a
        class="tabs__link"
        routerLink="/admin"
        routerLinkActive="tabs__link--active"
        [routerLinkActiveOptions]="{ exact: true }"
        ariaCurrentWhenActive="page"
        >Contas</a
      >
      <a
        class="tabs__link"
        routerLink="/admin/filas"
        routerLinkActive="tabs__link--active"
        ariaCurrentWhenActive="page"
        >Filas de notificação</a
      >
    </nav>
  `,
  styles: `
    .tabs {
      display: flex;
      gap: 0.25rem;
      margin-bottom: 1rem;
      border-bottom: 1px solid var(--color-border);
    }

    .tabs__link {
      padding: 0.5rem 1rem;
      border-bottom: 3px solid transparent;
      color: var(--color-text-muted);
      font-weight: 600;
      text-decoration: none;
    }

    .tabs__link--active {
      border-bottom-color: var(--color-primary);
      color: var(--color-primary);
    }
  `,
})
export class AdminNav {}
