import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { GuestStatus } from './api-models';

export type MigrationReviewKind = 'Duplicate' | 'UnlinkedRecord';
export type MigrationReviewStatus = 'Pending' | 'Merged' | 'KeptSeparate' | 'Attached' | 'LeftOut';

export interface ReviewGuestDto {
  id: string;
  guestNumber: number;
  name: string;
  dateOfBirth: string | null;
  phone: string | null;
  postCode: string | null;
  status: GuestStatus;
  registeredAt: string;
  lastActivityAt: string | null;
  contacts: number;
}

export interface MigrationReviewItemDto {
  id: string;
  kind: MigrationReviewKind;
  status: MigrationReviewStatus;
  title: string;
  reference: string | null;
  detail: string | null;
  recordedAt: string | null;
  resolvedAt: string | null;
  resolvedGuestId: string | null;
  /** The possible duplicates, or the guest whose name matches an unlinked record. */
  guests: ReviewGuestDto[];
}

/** Maps 1:1 to MigrationReviewController — what the INFORM move left for staff to decide. */
@Injectable({ providedIn: 'root' })
export class MigrationReviewApiService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/migration-review`;

  getItems(): Observable<MigrationReviewItemDto[]> {
    return this.http.get<MigrationReviewItemDto[]>(this.base);
  }

  getPendingCount(): Observable<number> {
    return this.http.get<number>(`${this.base}/pending-count`);
  }

  /** Moves everything onto the kept guest. Cannot be undone. */
  merge(itemId: string, keepGuestId: string, mergeGuestIds: string[]): Observable<void> {
    return this.http.post<void>(`${this.base}/${itemId}/merge`, { keepGuestId, mergeGuestIds });
  }

  attach(itemId: string, guestId: string): Observable<void> {
    return this.http.post<void>(`${this.base}/${itemId}/attach`, { guestId });
  }

  decide(itemId: string, action: 'keep-separate' | 'leave-out' | 'reopen'): Observable<void> {
    return this.http.post<void>(`${this.base}/${itemId}/${action}`, {});
  }
}
