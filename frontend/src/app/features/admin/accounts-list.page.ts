import { Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { CpfInputDirective } from '../../shared/forms/cpf-input.directive';
import { AccountStatusPipe } from '../../shared/pipes/account-status.pipe';
import { BrlPipe } from '../../shared/pipes/brl.pipe';
import { AdminNav } from './admin-nav';
import { AdminAccountsStore } from './data/admin-accounts.store';

/** Backoffice: todas as contas, com filtro por CPF e paginação. Só para o papel admin (roleGuard). */
@Component({
  selector: 'app-accounts-list-page',
  imports: [
    RouterLink,
    DatePipe,
    ReactiveFormsModule,
    CpfInputDirective,
    BrlPipe,
    AccountStatusPipe,
    AdminNav,
  ],
  providers: [AdminAccountsStore],
  templateUrl: './accounts-list.page.html',
})
export default class AccountsListPage {
  protected readonly store = inject(AdminAccountsStore);
  protected readonly cpfFilter = new FormControl('', { nonNullable: true });
  protected readonly caption = computed(
    () => `Contas, página ${this.store.page()} de ${this.store.totalPages()}`,
  );

  constructor() {
    this.cpfFilter.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe((cpf) => this.store.setCpf(cpf));
  }
}
