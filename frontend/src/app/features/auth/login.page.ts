import { Component, inject, input } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthStore, Role } from '../../core/auth/auth.store';
import { CpfInputDirective } from '../../shared/forms/cpf-input.directive';
import { FieldError } from '../../shared/ui/field-error';
import { AppValidators } from '../../shared/validators/validators';

/**
 * Login SIMULADO: não há senha nem servidor de identidade ainda.
 * Na Fase 3 este formulário dá lugar ao redirecionamento para o Keycloak (OAuth2 + PKCE).
 */
@Component({
  selector: 'app-login-page',
  imports: [ReactiveFormsModule, CpfInputDirective, FieldError],
  templateUrl: './login.page.html',
  styleUrl: './login.page.scss',
})
export default class LoginPage {
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);

  /** Vem da query string (?returnUrl=/contas/nova) graças a withComponentInputBinding(). */
  readonly returnUrl = input<string>();

  /**
   * NonNullableFormBuilder: os controles voltam ao valor inicial no reset (nunca null),
   * e o tipo de form.getRawValue() é inferido: { name: string; cpf: string; role: Role }.
   */
  protected readonly form = inject(NonNullableFormBuilder).group({
    name: ['', [Validators.required, AppValidators.notBlank, Validators.maxLength(120)]],
    cpf: ['', [Validators.required, AppValidators.cpf]],
    role: ['customer' as Role],
  });

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { name, cpf, role } = this.form.getRawValue();
    this.auth.login({ name: name.trim(), cpf, role });
    void this.router.navigateByUrl(this.safeReturnUrl());
  }

  /** Só aceita caminho interno: evita "open redirect" (?returnUrl=https://site-malicioso). */
  private safeReturnUrl(): string {
    const url = this.returnUrl();
    return url?.startsWith('/') && !url.startsWith('//') ? url : '/inicio';
  }
}
