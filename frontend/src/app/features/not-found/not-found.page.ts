import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-not-found-page',
  imports: [RouterLink],
  template: `
    <main class="not-found">
      <section class="card page__narrow stack">
        <p class="badge">Erro 404</p>
        <h1>Página não encontrada</h1>
        <p class="text-muted">O endereço pode ter mudado ou nunca ter existido.</p>
        <a class="btn btn--primary" routerLink="/">Ir para o início</a>
      </section>
    </main>
  `,
  styles: `
    .not-found {
      display: grid;
      place-items: center;
      min-height: 100dvh;
      padding: 1rem;
    }
  `,
})
export default class NotFoundPage {}
