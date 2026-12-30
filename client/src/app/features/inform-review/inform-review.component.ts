import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable, catchError, of } from 'rxjs';
import { GuestSuggestionDto } from '../../core/api-models';
import { MigrationReviewApiService, MigrationReviewItemDto, MigrationReviewKind, ReviewGuestDto } from '../../core/migration-review-api.service';
import { GuestPickerComponent } from '../../shared/guest-picker.component';
import { formatDate, statusChip } from '../guest-workspace/guest-workspace.util';

/** The confirmation that is open: both actions put records on a guest and cannot be undone. */
type Dialog =
  | { kind: 'merge'; item: MigrationReviewItemDto; keep: ReviewGuestDto; others: ReviewGuestDto[] }
  | { kind: 'attach'; item: MigrationReviewItemDto; guestId: string; guestLabel: string };

/**
 * "INFORM review" — what the move from INFORM could not settle by itself. Guests with the same
 * name and date of birth are merged or kept separate; records that name no client are attached
 * to a guest or left out. Decided items stay listed.
 */
@Component({
  selector: 'app-inform-review',
  standalone: true,
  imports: [FormsModule, RouterLink, GuestPickerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './inform-review.component.html',
  styleUrls: ['../mdt-queue/mdt-queue.component.scss', './inform-review.component.scss'],
})
export class InformReviewComponent {
  private readonly api = inject(MigrationReviewApiService);

  protected readonly items = signal<MigrationReviewItemDto[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly tab = signal<MigrationReviewKind>('Duplicate');
  protected readonly showDone = signal(false);
  protected readonly saving = signal(false);
  protected readonly dialog = signal<Dialog | null>(null);
  protected readonly dialogError = signal<string | null>(null);

  /** The guest to keep in each duplicate group, by item id; the one with most contacts until changed. */
  protected readonly keepChoice = signal<Record<string, string>>({});
  protected readonly expanded = signal<ReadonlySet<string>>(new Set());

  protected readonly pendingCounts = computed(() => {
    const pending = (this.items() ?? []).filter((i) => i.status === 'Pending');
    return {
      Duplicate: pending.filter((i) => i.kind === 'Duplicate').length,
      UnlinkedRecord: pending.filter((i) => i.kind === 'UnlinkedRecord').length,
    };
  });
  private readonly inTab = computed(() => (this.items() ?? []).filter((i) => i.kind === this.tab()));
  protected readonly pending = computed(() => this.inTab().filter((i) => i.status === 'Pending'));
  protected readonly done = computed(() => this.inTab().filter((i) => i.status !== 'Pending'));

  protected readonly formatDate = formatDate;
  protected readonly statusChip = statusChip;

  constructor() {
    this.load();
  }

  private load(): void {
    this.error.set(null);
    this.api
      .getItems()
      .pipe(
        catchError(() => {
          this.error.set('Unable to load the INFORM review list right now.');
          return of(this.items());
        }),
      )
      .subscribe((items) => this.items.set(items));
  }

  protected keepId(item: MigrationReviewItemDto): string {
    return this.keepChoice()[item.id] ?? [...item.guests].sort((a, b) => b.contacts - a.contacts)[0]?.id ?? '';
  }

  protected chooseKeep(item: MigrationReviewItemDto, guestId: string): void {
    this.keepChoice.update((choices) => ({ ...choices, [item.id]: guestId }));
  }

  protected toggleDetail(item: MigrationReviewItemDto): void {
    this.expanded.update((open) => {
      const next = new Set(open);
      if (!next.delete(item.id)) next.add(item.id);
      return next;
    });
  }

  protected openMerge(item: MigrationReviewItemDto): void {
    const keep = item.guests.find((g) => g.id === this.keepId(item));
    if (!keep) return;
    this.openDialog({ kind: 'merge', item, keep, others: item.guests.filter((g) => g.id !== keep.id) });
  }

  protected openAttach(item: MigrationReviewItemDto, guest: ReviewGuestDto): void {
    this.openDialog({ kind: 'attach', item, guestId: guest.id, guestLabel: `${guest.name} · G-${guest.guestNumber}` });
  }

  protected openAttachPicked(item: MigrationReviewItemDto, guest: GuestSuggestionDto): void {
    this.openDialog({ kind: 'attach', item, guestId: guest.id, guestLabel: `${guest.fullName} · G-${guest.guestNumber}` });
  }

  private openDialog(dialog: Dialog): void {
    this.dialogError.set(null);
    this.dialog.set(dialog);
  }

  protected closeDialog(): void {
    if (!this.saving()) this.dialog.set(null);
  }

  protected confirm(): void {
    const d = this.dialog();
    if (!d) return;
    this.run(
      d.kind === 'merge'
        ? this.api.merge(d.item.id, d.keep.id, d.others.map((g) => g.id))
        : this.api.attach(d.item.id, d.guestId),
    );
  }

  protected decide(item: MigrationReviewItemDto, action: 'keep-separate' | 'leave-out' | 'reopen'): void {
    this.run(this.api.decide(item.id, action));
  }

  private run(request: Observable<void>): void {
    this.saving.set(true);
    this.dialogError.set(null);
    request.subscribe({
      next: () => {
        this.saving.set(false);
        this.dialog.set(null);
        this.load();
      },
      error: (response: HttpErrorResponse) => {
        this.saving.set(false);
        // The server says why, for example that both records have clinical details.
        const message = response.error?.detail ?? 'That could not be saved. Please try again.';
        if (this.dialog()) this.dialogError.set(message);
        else this.error.set(message);
      },
    });
  }

  protected outcome(item: MigrationReviewItemDto): string {
    switch (item.status) {
      case 'Merged':
        return 'Merged';
      case 'KeptSeparate':
        return 'Kept separate';
      case 'Attached':
        return 'Attached to a guest';
      default:
        return 'Left out';
    }
  }

  protected canReopen(item: MigrationReviewItemDto): boolean {
    return item.status === 'KeptSeparate' || item.status === 'LeftOut';
  }
}
