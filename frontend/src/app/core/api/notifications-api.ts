import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from './api-config';
import type { DeadLetterQueue, NotificationList, ReplayResult } from './notifications.models';

/** Cliente da Notifications API: central do usuário e operação das DLQs (admin). */
@Injectable({ providedIn: 'root' })
export class NotificationsApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${inject(API_BASE_URL)}/notifications`;

  list(limit = 30): Observable<NotificationList> {
    return this.http.get<NotificationList>(this.baseUrl, {
      params: new HttpParams().set('limit', limit),
    });
  }

  markRead(id: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/read`, null);
  }

  markAllRead(): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/read-all`, null);
  }

  deadLetters(): Observable<DeadLetterQueue[]> {
    return this.http.get<DeadLetterQueue[]>(`${this.baseUrl}/admin/dead-letters`);
  }

  replay(queue: string): Observable<ReplayResult> {
    return this.http.post<ReplayResult>(
      `${this.baseUrl}/admin/dead-letters/${encodeURIComponent(queue)}/replay`,
      null,
    );
  }
}
