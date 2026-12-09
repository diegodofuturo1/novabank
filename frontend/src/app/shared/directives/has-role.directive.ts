import { Directive, TemplateRef, ViewContainerRef, effect, inject, input } from '@angular/core';
import { AuthStore, Role } from '../../core/auth/auth.store';

/**
 * Diretiva estrutural: renderiza o bloco só se o usuário tiver o papel.
 *   <a *appHasRole="'admin'" routerLink="/admin">Backoffice</a>
 *
 * Esconder na tela é UX, não segurança: quem protege de verdade é o backend (Fase 3).
 */
@Directive({ selector: '[appHasRole]' })
export class HasRoleDirective {
  private readonly template = inject(TemplateRef<unknown>);
  private readonly container = inject(ViewContainerRef);
  private readonly auth = inject(AuthStore);

  readonly appHasRole = input.required<Role | Role[]>();

  private rendered = false;

  constructor() {
    // Reage à mudança do input e da sessão: os dois são signals lidos aqui dentro
    // (hasRole lê auth.session()), então o effect os rastreia automaticamente.
    effect(() => {
      const allowed = this.auth.hasRole(this.appHasRole());
      if (allowed && !this.rendered) {
        this.container.createEmbeddedView(this.template);
        this.rendered = true;
      } else if (!allowed && this.rendered) {
        this.container.clear();
        this.rendered = false;
      }
    });
  }
}
