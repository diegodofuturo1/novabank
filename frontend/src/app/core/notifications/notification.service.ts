import { Injectable, signal } from '@angular/core';

export type NotificationKind = 'success' | 'error' | 'info';

export interface Notification {
  id: number;
  kind: NotificationKind;
  message: string;
}

/** Toasts globais. O estado é um signal: o container só re-renderiza quando a lista muda. */
@Injectable({ providedIn: 'root' })
export class NotificationService {
  private nextId = 1;
  private readonly items = signal<Notification[]>([]);

  readonly notifications = this.items.asReadonly();

  success(message: string): void {
    this.show('success', message);
  }

  error(message: string): void {
    this.show('error', message, 8000);
  }

  info(message: string): void {
    this.show('info', message);
  }

  dismiss(id: number): void {
    this.items.update((list) => list.filter((item) => item.id !== id));
  }

  private show(kind: NotificationKind, message: string, durationMs = 5000): void {
    const id = this.nextId++;
    // Evita empilhar a mesma mensagem (ex.: várias requisições falhando juntas)
    this.items.update((list) =>
      list.some((item) => item.message === message) ? list : [...list, { id, kind, message }],
    );
    setTimeout(() => this.dismiss(id), durationMs);
  }
}
