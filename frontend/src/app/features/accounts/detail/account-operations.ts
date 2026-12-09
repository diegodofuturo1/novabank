import { Component, computed, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import type { Account } from '../../../core/api/accounts.models';
import { ApiError } from '../../../core/api/api-error';
import { NotificationService } from '../../../core/notifications/notification.service';
import { MoneyInputDirective } from '../../../shared/forms/money-input.directive';
import { BrlPipe } from '../../../shared/pipes/brl.pipe';
import { formatBrl } from '../../../shared/utils/money';
import { FieldError } from '../../../shared/ui/field-error';
import { AppValidators } from '../../../shared/validators/validators';
import { AccountsStore } from '../data/accounts.store';

type Operation = 'deposit' | 'withdraw';

/** Mensagens por `code` do ProblemDetails: o frontend decide o texto, o backend decide a regra. */
const ERROR_MESSAGES: Record<string, string> = {
  'account.insufficient_funds': 'Saldo insuficiente para este saque.',
  'account.not_active': 'Esta conta não está ativa para movimentações.',
  concurrency_conflict: 'O saldo mudou durante a operação. Confira e tente de novo.',
  'access.not_owner': 'Somente o titular pode movimentar esta conta.',
};

@Component({
  selector: 'app-account-operations',
  imports: [ReactiveFormsModule, MoneyInputDirective, FieldError, BrlPipe],
  templateUrl: './account-operations.html',
})
export class AccountOperations {
  private readonly store = inject(AccountsStore);
  private readonly notifications = inject(NotificationService);

  readonly account = input.required<Account>();

  protected readonly submitting = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly isActive = computed(() => this.account().status === 'Active');

  protected readonly form = inject(NonNullableFormBuilder).group({
    operation: ['deposit' as Operation],
    // null = campo vazio. O validador money() exige valor > 0 com até 2 casas.
    amount: [null as number | null, [Validators.required, AppValidators.money({ max: 1_000_000 })]],
  });

  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { operation, amount } = this.form.getRawValue();
    if (amount === null) return; // já garantido pelo Validators.required; aqui estreita o tipo para number

    const id = this.account().id;
    this.submitting.set(true);
    this.formError.set(null);

    try {
      if (operation === 'deposit') {
        await this.store.deposit(id, amount);
      } else {
        await this.store.withdraw(id, amount);
      }
      this.notifications.success(
        `${operation === 'deposit' ? 'Depósito' : 'Saque'} de ${formatBrl(amount)} realizado.`,
      );
      this.form.controls.amount.reset(null);
    } catch (error) {
      if (!(error instanceof ApiError)) throw error;
      if (!error.isNetworkError && !error.isServerError) {
        this.formError.set((error.code && ERROR_MESSAGES[error.code]) || error.message);
      }
    } finally {
      this.submitting.set(false);
    }
  }
}
