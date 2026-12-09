import { Component, inject } from '@angular/core';
import { NotificationService } from '../../core/notifications/notification.service';

/**
 * Pilha de notificações. aria-live="polite" faz o leitor de tela anunciar a mensagem
 * sem interromper o que o usuário está fazendo.
 */
@Component({
  selector: 'app-toast-container',
  template: `
    <div class="toasts" aria-live="polite" aria-atomic="false">
      @for (toast of notifications.notifications(); track toast.id) {
        <div class="toast" [class]="'toast--' + toast.kind" role="status">
          <span>{{ toast.message }}</span>
          <button
            type="button"
            class="toast__close"
            (click)="notifications.dismiss(toast.id)"
            aria-label="Fechar notificação"
          >
            ×
          </button>
        </div>
      }
    </div>
  `,
  styleUrl: './toast-container.scss',
})
export class ToastContainer {
  protected readonly notifications = inject(NotificationService);
}
