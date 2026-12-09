import { Component, inject } from '@angular/core';
import { LoadingService } from '../../core/http/loading';

/** Barra fina no topo enquanto houver requisição HTTP em andamento (alimentada pelo loadingInterceptor). */
@Component({
  selector: 'app-progress-bar',
  template: `
    @if (loading.isLoading()) {
      <div class="bar" role="progressbar" aria-label="Carregando"></div>
    }
  `,
  styles: `
    .bar {
      position: fixed;
      inset: 0 0 auto;
      z-index: 60;
      height: 3px;
      background: linear-gradient(90deg, transparent, var(--color-primary), transparent);
      background-size: 50% 100%;
      animation: slide 1s linear infinite;
    }

    @keyframes slide {
      from {
        background-position: -50% 0;
      }
      to {
        background-position: 150% 0;
      }
    }
  `,
})
export class ProgressBar {
  protected readonly loading = inject(LoadingService);
}
