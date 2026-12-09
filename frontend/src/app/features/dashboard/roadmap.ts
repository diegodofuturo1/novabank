import { Component } from '@angular/core';

interface Upcoming {
  title: string;
  description: string;
  phase: number;
}

/** Bloco carregado sob demanda via @defer no dashboard (mostra o que vem nas próximas fases). */
@Component({
  selector: 'app-roadmap',
  template: `
    <section class="card" aria-labelledby="roadmap-title">
      <h2 id="roadmap-title" class="card__title">Em breve no NovaBank</h2>
      <ul class="roadmap">
        @for (item of items; track item.title) {
          <li class="roadmap__item">
            <span class="badge">Fase {{ item.phase }}</span>
            <div>
              <strong>{{ item.title }}</strong>
              <p class="text-muted">{{ item.description }}</p>
            </div>
          </li>
        }
      </ul>
    </section>
  `,
  styles: `
    .roadmap {
      display: grid;
      gap: 1rem;
      padding: 0;
      list-style: none;
    }

    .roadmap__item {
      display: flex;
      align-items: flex-start;
      gap: 0.75rem;
    }
  `,
})
export class Roadmap {
  protected readonly items: Upcoming[] = [
    { phase: 3, title: 'Login seguro', description: 'Keycloak com OAuth2, PKCE e JWT.' },
    {
      phase: 4,
      title: 'Transferências',
      description: 'Entre contas, com idempotência e antifraude.',
    },
    { phase: 5, title: 'Extrato em tempo real', description: 'Notificações push via SignalR.' },
    { phase: 9, title: 'Comprovante em PDF', description: 'Gerado por uma função serverless.' },
  ];
}
