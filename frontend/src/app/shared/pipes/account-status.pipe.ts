import { Pipe, PipeTransform } from '@angular/core';
import type { AccountStatus } from '../../core/api/accounts.models';

const LABELS: Record<AccountStatus, string> = {
  Active: 'Ativa',
  Blocked: 'Bloqueada',
  Closed: 'Encerrada',
};

/** {{ account.status | accountStatus }} → "Ativa". O Record garante que todo status tem rótulo. */
@Pipe({ name: 'accountStatus' })
export class AccountStatusPipe implements PipeTransform {
  transform(status: AccountStatus): string {
    return LABELS[status] ?? status;
  }
}
