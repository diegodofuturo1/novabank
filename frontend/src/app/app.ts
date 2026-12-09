import { Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { ThemeService } from './core/theme/theme.service';
import { ProgressBar } from './shared/ui/progress-bar';
import { ToastContainer } from './shared/ui/toast-container';

/** Raiz: elementos globais (barra de progresso e toasts) e o outlet das rotas. */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, ProgressBar, ToastContainer],
  template: `
    <app-progress-bar />
    <router-outlet />
    <app-toast-container />
  `,
})
export class App {
  constructor() {
    // Instancia o serviço logo no início para aplicar o tema salvo antes da primeira pintura
    inject(ThemeService);
  }
}
