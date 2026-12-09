import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ApiError } from '../../../core/api/api-error';
import { AuthStore } from '../../../core/auth/auth.store';
import { NotificationService } from '../../../core/notifications/notification.service';
import { CpfInputDirective } from '../../../shared/forms/cpf-input.directive';
import { applyServerErrors } from '../../../shared/forms/server-errors';
import { FieldError } from '../../../shared/ui/field-error';
import { AppValidators } from '../../../shared/validators/validators';
import { AccountsStore } from '../data/accounts.store';

/** Mesmo limite do backend (AccountErrors.HolderNameMaxLength). */
const HOLDER_NAME_MAX = 120;

@Component({
  selector: 'app-open-account-page',
  imports: [ReactiveFormsModule, RouterLink, CpfInputDirective, FieldError],
  templateUrl: './open-account.page.html',
})
export default class OpenAccountPage {
  private readonly accounts = inject(AccountsStore);
  private readonly notifications = inject(NotificationService);
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthStore);

  protected readonly holderNameMax = HOLDER_NAME_MAX;
  protected readonly submitting = signal(false);
  protected readonly formError = signal<string | null>(null);

  // Cliente abre conta para o próprio CPF (campo travado); admin pode abrir para qualquer CPF.
  protected readonly form = inject(NonNullableFormBuilder).group({
    cpf: [
      { value: this.auth.session()?.cpf ?? '', disabled: !this.auth.isAdmin() },
      [Validators.required, AppValidators.cpf],
    ],
    holderName: [
      this.auth.session()?.name ?? '',
      [Validators.required, AppValidators.notBlank, Validators.maxLength(HOLDER_NAME_MAX)],
    ],
  });

  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting.set(true);
    this.formError.set(null);
    try {
      // getRawValue inclui campos desabilitados (o CPF travado do cliente)
      const { cpf, holderName } = this.form.getRawValue();
      const account = await this.accounts.open({ cpf, holderName: holderName.trim() });
      this.notifications.success(`Conta ${account.number} aberta com sucesso!`);
      await this.router.navigate(['/contas', account.id]);
    } catch (error) {
      this.handleError(error);
    } finally {
      this.submitting.set(false);
    }
  }

  private handleError(error: unknown): void {
    if (!(error instanceof ApiError)) throw error;
    if (error.isNetworkError || error.isServerError) return; // o interceptor já avisou

    // 409 sem esse code = unique_violation do banco (duas aberturas simultâneas para o mesmo CPF)
    if (error.code === 'account.cpf_already_has_account' || error.status === 409) {
      this.formError.set('Este CPF já possui uma conta no NovaBank.');
      return;
    }
    if (!applyServerErrors(this.form, error)) {
      this.formError.set(error.message);
    }
  }
}
