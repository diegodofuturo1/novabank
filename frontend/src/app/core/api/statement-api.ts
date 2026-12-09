import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from './api-config';
import type { Statement, StatementQuery } from './statement.models';

/** Cliente da Statement API (lado de leitura do CQRS, no MongoDB). */
@Injectable({ providedIn: 'root' })
export class StatementApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${inject(API_BASE_URL)}/statements`;

  get(accountId: string, query: StatementQuery = {}): Observable<Statement> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query)) {
      if (value !== undefined && value !== '') params = params.set(key, value);
    }
    return this.http.get<Statement>(`${this.baseUrl}/${accountId}`, { params });
  }
}
