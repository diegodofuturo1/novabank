import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from './api-config';
import type {
  Account,
  AccountPage,
  Balance,
  ListAccountsQuery,
  OpenAccountRequest,
  Recipient,
} from './accounts.models';

/** Cliente HTTP tipado da Accounts API. Só fala HTTP: estado e regras de tela ficam nos stores. */
@Injectable({ providedIn: 'root' })
export class AccountsApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${inject(API_BASE_URL)}/accounts`;

  open(request: OpenAccountRequest): Observable<Account> {
    return this.http.post<Account>(this.baseUrl, request);
  }

  get(id: string): Observable<Account> {
    return this.http.get<Account>(`${this.baseUrl}/${id}`);
  }

  list(query: ListAccountsQuery = {}): Observable<AccountPage> {
    let params = new HttpParams();
    if (query.cpf) params = params.set('cpf', query.cpf);
    if (query.page) params = params.set('page', query.page);
    if (query.pageSize) params = params.set('pageSize', query.pageSize);
    return this.http.get<AccountPage>(this.baseUrl, { params });
  }

  /** Confere agência + número de outra conta antes de transferir (404 se não existir ou não estiver ativa). */
  findRecipient(branch: string, number: string): Observable<Recipient> {
    const params = new HttpParams().set('branch', branch).set('number', number);
    return this.http.get<Recipient>(`${this.baseUrl}/recipient`, { params });
  }

  deposit(id: string, amount: number): Observable<Balance> {
    return this.http.post<Balance>(`${this.baseUrl}/${id}/deposits`, { amount });
  }

  withdraw(id: string, amount: number): Observable<Balance> {
    return this.http.post<Balance>(`${this.baseUrl}/${id}/withdrawals`, { amount });
  }
}
