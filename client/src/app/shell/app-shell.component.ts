import { Component, ElementRef, OnInit, computed, effect, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Subject, catchError, debounceTime, distinctUntilChanged, of, switchMap } from 'rxjs';
import { GuestStatus, GuestSuggestionDto } from '../core/api-models';
import { AuthService } from '../core/auth.service';
import { GuestsApiService } from '../core/guests-api.service';
import { IdleTimeoutService } from '../core/idle-timeout.service';
import { Permissions } from '../core/permissions';
import { MdtApiService } from '../core/mdt-api.service';
import { MigrationReviewApiService } from '../core/migration-review-api.service';
import { SettingsApiService } from '../core/settings-api.service';
import { UrgentCasesApiService } from '../core/urgent-cases-api.service';
import { UrgentCasesHubService } from '../core/urgent-cases-hub.service';

interface NavItem {
  label: string;
  route: string;
  iconPath: string;
  iconViewBox: string;
  badge?: () => number | null;
  /** Any-of permission list — item is hidden unless the signed-in user holds at least one. Omit for items everyone with a session can see (e.g. Dashboard). */
  permissions?: string[];
  /** Kept out of the menu while the route itself stays reachable (e.g. Documents). */
  hidden?: boolean;
  /** Shown only while its badge has something to count. */
  whenBadged?: boolean;
}

interface NavSection {
  label: string;
  items: NavItem[];
}

/**
 * Sidebar + header shell shared by all 9 screens — ported from the sidebar/header markup
 * repeated at the top of every screen in project/screens/Components.bundle.js (identical
 * across Dashboard, GuestDataSheet, Desktop34/46/50, etc.). Per the handoff README, the real
 * app uses this persistent left-nav instead of the prototype's top screen-switcher bar.
 */
@Component({
  selector: 'app-shell',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app-shell.component.html',
  styleUrl: './app-shell.component.scss',
  host: {
    // Clicking anywhere outside the search box closes the suggestions dropdown.
    '(document:click)': 'onDocumentClick($event)',
    // Ctrl + K (⌘K on a Mac) jumps to the guest search from anywhere in the app.
    '(document:keydown)': 'onGlobalKeydown($event)',
  },
})
export class AppShellComponent implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly urgentCasesApi = inject(UrgentCasesApiService);
  private readonly urgentCasesHub = inject(UrgentCasesHubService);
  private readonly guestsApi = inject(GuestsApiService);
  private readonly mdtApi = inject(MdtApiService);
  private readonly migrationReviewApi = inject(MigrationReviewApiService);
  private readonly settingsApi = inject(SettingsApiService);
  /** Automatic sign-out after inactivity — started with the shell, warned about in the header. */
  readonly idle = inject(IdleTimeoutService);

  readonly currentUser = this.auth.current;
  readonly urgentCaseCount = signal<number | null>(null);
  /** Pending MDT queue items — the badge on the Hub Manager's "MDT Queue" nav item. */
  readonly mdtPendingCount = signal<number | null>(null);
  /** Undecided items on the INFORM review page. Its menu entry shows only while there are some. */
  readonly informReviewCount = signal<number | null>(null);
  readonly canManageMdt = this.auth.hasPermission(Permissions.Mdt.Manage);
  // Design meta line reads "Tuesday 13 May 2025" (no comma) — built manually because
  // en-GB toLocaleDateString inserts a comma after the weekday.
  readonly today = (() => {
    const now = new Date();
    const weekday = now.toLocaleDateString('en-GB', { weekday: 'long' });
    const month = now.toLocaleDateString('en-GB', { month: 'long' });
    return `${weekday} ${now.getDate()} ${month} ${now.getFullYear()}`;
  })();
  readonly mobileNavOpen = signal(false);

  readonly searchTerm = signal('');
  readonly canSearchGuests = this.auth.hasPermission(Permissions.Guests.View);
  readonly canViewUrgentCases = this.auth.hasPermission(Permissions.UrgentCases.View);
  /** Drives the header gear — hidden outright rather than disabled when the user can't open Settings. */
  readonly canViewSettings = this.auth.hasPermission(Permissions.Settings.View);

  // --- Search autocomplete state ---------------------------------------------------------
  /** null = nothing fetched for the current query (under 2 chars or cleared); [] = fetched, no matches. */
  readonly suggestions = signal<GuestSuggestionDto[] | null>(null);
  readonly suggestionsOpen = signal(false);
  /** Keyboard/hover highlight within the dropdown; -1 = none. */
  readonly activeSuggestionIndex = signal(-1);
  readonly suggestionsVisible = computed(() => this.suggestionsOpen() && this.suggestions() !== null);

  private readonly searchBox = viewChild<ElementRef<HTMLElement>>('searchBox');
  private readonly searchInput = viewChild<ElementRef<HTMLInputElement>>('searchInput');
  private readonly suggestQuery$ = new Subject<string>();

  constructor() {
    // A live escalation may add a case and a resolution removes one — refresh the badge count
    // whenever either arrives.
    effect(() => {
      const escalation = this.urgentCasesHub.latestEscalation();
      const resolution = this.urgentCasesHub.latestResolution();
      if ((escalation || resolution) && this.canViewUrgentCases) {
        this.urgentCasesApi.getActive().subscribe((cases) => this.urgentCaseCount.set(cases.length));
      }
    });

    // Debounced typeahead: min 2 chars, switchMap cancels stale in-flight requests.
    this.suggestQuery$
      .pipe(
        debounceTime(250),
        distinctUntilChanged(),
        switchMap((q) =>
          q.length < 2 ? of(null) : this.guestsApi.suggest(q).pipe(catchError(() => of<GuestSuggestionDto[]>([]))),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((results) => {
        this.suggestions.set(results);
        this.activeSuggestionIndex.set(-1);
      });
  }

  readonly visibleSections = computed(() =>
    this.allSections
      .map((section) => ({
        ...section,
        items: section.items.filter(
          (item) => !item.hidden && (!item.whenBadged || item.badge?.()) && (!item.permissions || this.auth.hasAnyPermission(item.permissions)),
        ),
      }))
      .filter((section) => section.items.length > 0),
  );

  private readonly allSections: NavSection[] = [
    {
      label: 'OVERVIEW',
      items: [
        {
          label: 'Dashboard',
          route: '/dashboard',
          iconViewBox: '0 0 15 16.664',
          iconPath:
            'M 9.394 0 C 9.225 -0.005 9.061 0.059 8.94 0.177 C 8.818 0.294 8.75 0.456 8.75 0.625 L 8.75 7.289 C 8.75 7.634 9.03 7.914 9.375 7.914 L 16.039 7.914 C 16.208 7.914 16.369 7.845 16.487 7.724 C 16.605 7.603 16.668 7.439 16.663 7.27 C 16.545 3.308 13.356 0.118 9.394 0 Z M 10 6.664 L 10 1.302 C 12.785 1.673 14.991 3.879 15.362 6.664 L 10 6.664 Z M 7.5 2.317 C 7.5 2.141 7.426 1.974 7.297 1.855 C 7.167 1.737 6.994 1.678 6.819 1.694 C 2.996 2.039 0 5.251 0 9.164 C 0 13.306 3.358 16.664 7.5 16.664 C 11.413 16.664 14.625 13.668 14.969 9.845 C 14.985 9.67 14.927 9.497 14.808 9.367 C 14.69 9.237 14.523 9.164 14.347 9.164 L 7.5 9.164 L 7.5 2.317 Z M 1.25 9.164 C 1.25 6.14 3.397 3.617 6.25 3.039 L 6.25 9.789 C 6.25 10.134 6.53 10.414 6.875 10.414 L 13.625 10.414 C 13.046 13.266 10.524 15.414 7.5 15.414 C 4.048 15.414 1.25 12.615 1.25 9.164 Z',
        },
        // Per the design (nodes 356:1140/356:1438), "Guest" sits in the OVERVIEW section
        // directly under Dashboard, before the CASE MANAGEMENT heading.
        {
          label: 'Guest',
          route: '/guests',
          iconViewBox: '0 0 14.996 16.667',
          iconPath:
            'M 6.248 2.5 C 6.248 3.034 6.583 3.49 7.055 3.669 C 7.346 3.74 7.65 3.74 7.941 3.669 C 8.412 3.49 8.748 3.034 8.748 2.5 C 8.748 1.81 8.188 1.25 7.498 1.25 C 6.807 1.25 6.248 1.81 6.248 2.5 Z M 5.02 2.832 C 5.005 2.724 4.998 2.613 4.998 2.5 C 4.998 1.119 6.117 0 7.498 0 C 8.878 0 9.998 1.119 9.998 2.5 C 9.998 2.613 9.99 2.724 9.976 2.832 L 12.373 1.815 C 13.326 1.411 14.429 1.852 14.841 2.801 C 15.254 3.754 14.812 4.858 13.857 5.263 L 10.833 6.547 L 10.833 9.644 L 12.395 14.181 C 12.732 15.16 12.212 16.227 11.233 16.564 C 10.254 16.901 9.187 16.381 8.849 15.401 L 7.498 11.476 L 6.146 15.401 C 5.809 16.38 4.742 16.901 3.763 16.564 C 2.784 16.227 2.264 15.16 2.601 14.18 L 4.166 9.633 L 4.166 6.548 L 1.139 5.263 C 0.183 4.858 -0.258 3.754 0.155 2.801 C 0.566 1.852 1.67 1.411 2.623 1.815 L 5.02 2.832 Z',
          permissions: [Permissions.Guests.View],
        },
      ],
    },
    {
      // The source Figma file spells this "CASE MANGEMENT"; corrected at the customer's request.
      label: 'CASE MANAGEMENT',
      items: [
        {
          label: 'Urgent Cases',
          route: '/urgent-cases',
          iconViewBox: '0 0 16.667 16.667',
          iconPath:
            'M 1.25 8.333 C 1.25 4.421 4.421 1.25 8.333 1.25 C 12.245 1.25 15.417 4.421 15.417 8.333 C 15.417 12.245 12.245 15.417 8.333 15.417 C 4.421 15.417 1.25 12.245 1.25 8.333 Z M 8.333 0 C 3.731 0 0 3.731 0 8.333 C 0 12.936 3.731 16.667 8.333 16.667 C 12.936 16.667 16.667 12.936 16.667 8.333 C 16.667 3.731 12.936 0 8.333 0 Z M 8.328 3.874 C 8.286 3.569 8.025 3.333 7.708 3.333 C 7.363 3.333 7.083 3.613 7.083 3.958 L 7.083 8.958 L 7.089 9.043 C 7.13 9.348 7.392 9.583 7.708 9.583 L 11.042 9.583 L 11.126 9.578 C 11.431 9.536 11.667 9.275 11.667 8.958 C 11.667 8.613 11.387 8.333 11.042 8.333 L 8.333 8.333 L 8.333 3.958 L 8.328 3.874 Z',
          badge: () => this.urgentCaseCount(),
          permissions: [Permissions.UrgentCases.View],
        },
        {
          // Three-person group glyph — the multidisciplinary team. Filled outer shapes only.
          label: 'MDT Queue',
          route: '/mdt-queue',
          iconViewBox: '0 0 16 16',
          iconPath:
            'M 8 2 A 2.2 2.2 0 1 1 7.99 2 Z M 3.2 4.2 A 1.7 1.7 0 1 1 3.19 4.2 Z M 12.8 4.2 A 1.7 1.7 0 1 1 12.79 4.2 Z M 8 7.2 C 10.3 7.2 12 8.6 12 10.4 L 12 13 L 4 13 L 4 10.4 C 4 8.6 5.7 7.2 8 7.2 Z M 3.2 8.4 C 3.6 8.4 4 8.5 4.3 8.6 C 3.5 9.3 3 10.2 3 11.2 L 3 12.4 L 0.4 12.4 L 0.4 10.6 C 0.4 9.4 1.6 8.4 3.2 8.4 Z M 12.8 8.4 C 14.4 8.4 15.6 9.4 15.6 10.6 L 15.6 12.4 L 13 12.4 L 13 11.2 C 13 10.2 12.5 9.3 11.7 8.6 C 12 8.5 12.4 8.4 12.8 8.4 Z',
          badge: () => this.mdtPendingCount(),
          permissions: [Permissions.Mdt.Manage],
        },
        {
          // Clipboard with ticks: what the INFORM move left for staff to decide.
          label: 'INFORM Review',
          route: '/inform-review',
          iconViewBox: '0 0 16 16',
          iconPath:
            'M 5 1 L 11 1 L 11 2 L 14 2 L 14 16 L 2 16 L 2 2 L 5 2 Z M 3.2 3.2 L 3.2 14.8 L 12.8 14.8 L 12.8 3.2 L 11 3.2 L 11 4.2 L 5 4.2 L 5 3.2 Z M 7 12 L 4.4 9.4 L 5.3 8.5 L 7 10.2 L 10.7 6.5 L 11.6 7.4 Z',
          badge: () => this.informReviewCount(),
          permissions: [Permissions.Guests.MigrationReview],
          whenBadged: true,
        },
        {
          // Speech bubble drawn as a filled outer shape with an opposite-wound inner subpath,
          // matching the other nav glyphs. Hub-wide log of every contact recorded on a guest.
          label: 'Contact History',
          route: '/contact-history',
          iconViewBox: '0 0 16 16',
          iconPath:
            'M 1 1 L 15 1 L 15 11 L 6 11 L 3 14 L 3 11 L 1 11 Z M 2.2 2.2 L 2.2 9.8 L 4.2 9.8 L 4.2 11.2 L 5.6 9.8 L 13.8 9.8 L 13.8 2.2 Z',
          permissions: [Permissions.Guests.View],
        },
        {
          // Outlined page with a folded corner — drawn as one filled path with an
          // opposite-wound inner subpath, matching the other nav glyphs.
          // Hidden from the menu at the customer's request: documents are worked from a guest's
          // Documents tab, where the guest link is automatic. The /documents page still exists.
          label: 'Documents',
          route: '/documents',
          iconViewBox: '0 0 16 16',
          iconPath:
            'M 3 0 L 9.8 0 L 14 4.2 L 14 16 L 3 16 Z M 4.2 1.2 L 4.2 14.8 L 12.8 14.8 L 12.8 5.4 L 9.2 5.4 L 9.2 1.2 Z',
          permissions: [Permissions.Documents.View],
          hidden: true,
        },
      ],
    },
    {
      label: 'ADMIN',
      items: [
        {
          label: 'Hub Workers',
          route: '/hub-workers',
          iconViewBox: '0 0 17.083 16.667',
          iconPath:
            'M 7.083 2.5 C 7.083 3.881 5.964 5 4.583 5 C 3.203 5 2.083 3.881 2.083 2.5 C 2.083 1.119 3.203 0 4.583 0 C 5.964 0 7.083 1.119 7.083 2.5 Z M 5.833 2.5 C 5.833 1.81 5.274 1.25 4.583 1.25 C 3.893 1.25 3.333 1.81 3.333 2.5 C 3.333 3.19 3.893 3.75 4.583 3.75 C 5.274 3.75 5.833 3.19 5.833 2.5 Z M 14.167 4.583 C 14.167 5.734 13.234 6.667 12.083 6.667 C 10.933 6.667 10 5.734 10 4.583 C 10 3.433 10.933 2.5 12.083 2.5 C 13.234 2.5 14.167 3.433 14.167 4.583 Z',
          permissions: [Permissions.Admin.ManageUsers],
        },
        {
          label: 'Roles & Permissions',
          route: '/hub-workers/roles',
          iconViewBox: '0 0 16 16',
          iconPath:
            'M 8 0 L 14 2.667 L 14 7.111 C 14 11.022 11.44 14.578 8 16 C 4.56 14.578 2 11.022 2 7.111 L 2 2.667 L 8 0 Z M 8 1.769 L 3.556 3.7 L 3.556 7.111 C 3.556 10.204 5.42 12.988 8 14.213 C 10.58 12.988 12.444 10.204 12.444 7.111 L 12.444 3.7 L 8 1.769 Z',
          permissions: [Permissions.Admin.ManageRoles],
        },
        {
          label: 'Reports',
          route: '/reports',
          iconViewBox: '0 0 15 16.670',
          iconPath:
            'M 12.914 2.189 L 12.917 3.958 L 12.917 10.833 L 12.083 10.833 L 12.083 1.875 C 12.083 0.839 11.244 0 10.208 0 L 2.708 0 C 1.673 0 0.833 0.839 0.833 1.875 L 0.833 5.316 C 0.331 5.652 0 6.225 0 6.875 L 0 13.958 C 0 15.454 1.213 16.667 2.708 16.667 L 4.681 16.667 C 4.719 16.669 4.757 16.67 4.796 16.67 L 10.208 16.67 C 10.265 16.67 10.321 16.669 10.377 16.667 L 12.292 16.667 C 13.787 16.667 15 15.454 15 13.958 L 15 12.708 C 15 12.058 14.669 11.485 14.167 11.149 L 14.167 3.958 C 14.167 3.141 13.644 2.446 12.914 2.189 Z',
          permissions: [Permissions.Reports.View],
        },
        {
          // Same gear glyph the header icon button uses.
          label: 'Settings',
          route: '/settings',
          iconViewBox: '0 0 15.603 16.250',
          iconPath:
            'M 7.81 0 C 8.422 0.007 9.031 0.078 9.628 0.211 C 9.889 0.269 10.084 0.486 10.113 0.752 L 10.255 2.024 C 10.32 2.608 10.813 3.051 11.401 3.051 C 11.559 3.052 11.715 3.019 11.861 2.954 L 13.028 2.441 C 13.271 2.335 13.555 2.393 13.736 2.586 C 14.58 3.487 15.208 4.568 15.573 5.746 C 15.652 6 15.561 6.277 15.347 6.435 L 14.313 7.197 C 14.018 7.414 13.843 7.758 13.843 8.125 C 13.843 8.491 14.018 8.835 14.313 9.052 L 15.349 9.815 C 15.563 9.973 15.654 10.249 15.575 10.504 C 15.21 11.682 14.582 12.762 13.739 13.663 C 13.558 13.857 13.274 13.915 13.032 13.809 L 11.86 13.295 C 11.524 13.149 11.139 13.17 10.822 13.353 C 10.506 13.536 10.295 13.859 10.254 14.223 L 10.114 15.495 C 10.084 15.758 9.894 15.974 9.637 16.035 C 8.43 16.322 7.172 16.322 5.965 16.035 C 5.709 15.974 5.518 15.758 5.489 15.495 L 5.348 14.225 C 5.307 13.862 5.096 13.54 4.779 13.357 C 4.462 13.175 4.078 13.154 3.744 13.299 L 2.572 13.813 C 2.329 13.919 2.045 13.861 1.864 13.667 C 1.021 12.765 0.393 11.684 0.028 10.504 C -0.051 10.25 0.04 9.974 0.254 9.816 L 1.29 9.053 C 1.586 8.836 1.76 8.492 1.76 8.125 C 1.76 7.759 1.586 7.415 1.29 7.198 L 0.255 6.436 C 0.04 6.278 -0.051 6.001 0.028 5.747 C 0.394 4.568 1.022 3.488 1.865 2.587 C 2.047 2.394 2.33 2.335 2.573 2.442 L 3.74 2.955 C 4.076 3.102 4.462 3.08 4.78 2.894 C 5.097 2.71 5.308 2.387 5.349 2.023 L 5.49 0.752 C 5.52 0.486 5.715 0.269 5.976 0.211 C 6.574 0.078 7.184 0.007 7.81 0 Z M 7.811 1.25 C 7.432 1.254 7.055 1.287 6.682 1.348 L 6.591 2.162 C 6.506 2.92 6.067 3.593 5.409 3.974 C 4.747 4.361 3.94 4.408 3.237 4.099 L 2.489 3.77 C 2.012 4.349 1.633 5.001 1.366 5.701 L 2.031 6.191 C 2.646 6.643 3.01 7.361 3.01 8.125 C 3.01 8.889 2.646 9.608 2.031 10.06 L 1.365 10.55 C 1.632 11.252 2.012 11.905 2.489 12.485 L 3.243 12.154 C 3.941 11.849 4.743 11.894 5.403 12.274 C 6.063 12.655 6.504 13.326 6.59 14.085 L 6.681 14.905 C 7.422 15.031 8.18 15.031 8.921 14.905 L 9.012 14.086 C 9.096 13.327 9.536 12.653 10.197 12.271 C 10.858 11.889 11.661 11.844 12.361 12.15 L 13.115 12.481 C 13.591 11.902 13.97 11.25 14.238 10.549 L 13.573 10.059 C 12.957 9.607 12.593 8.889 12.593 8.125 C 12.593 7.361 12.957 6.642 13.572 6.19 L 14.236 5.701 C 13.969 5.001 13.589 4.348 13.113 3.77 L 12.366 4.098 C 12.061 4.233 11.732 4.302 11.399 4.301 C 10.174 4.3 9.147 3.378 9.013 2.162 L 8.922 1.347 C 8.551 1.287 8.177 1.254 7.811 1.25 Z M 7.8 5 C 9.526 5 10.925 6.399 10.925 8.125 C 10.925 9.851 9.526 11.25 7.8 11.25 C 6.074 11.25 4.675 9.851 4.675 8.125 C 4.675 6.399 6.074 5 7.8 5 Z M 7.8 6.25 C 6.765 6.25 5.925 7.089 5.925 8.125 C 5.925 9.16 6.765 10 7.8 10 C 8.836 10 9.675 9.16 9.675 8.125 C 9.675 7.089 8.836 6.25 7.8 6.25 Z',
          permissions: [Permissions.Settings.View],
        },
      ],
    },
    {
      label: 'HELP',
      items: [
        {
          // Question mark in a circle — filled ring with an opposite-wound inner subpath, matching
          // the other nav glyphs. Opens the embedded EMHIP Support form; everyone can see it.
          label: 'Support',
          route: '/support',
          iconViewBox: '0 0 16 16',
          iconPath:
            'M 8 0 A 8 8 0 1 1 7.99 0 Z M 8 1.2 A 6.8 6.8 0 1 0 8.01 1.2 Z M 8 3.6 C 9.5 3.6 10.6 4.6 10.6 5.9 C 10.6 6.9 10 7.5 9.2 7.9 C 8.8 8.1 8.6 8.4 8.6 8.8 L 8.6 9.4 L 7.4 9.4 L 7.4 8.7 C 7.4 7.9 7.8 7.3 8.5 6.9 C 9.1 6.6 9.4 6.3 9.4 5.9 C 9.4 5.2 8.8 4.8 8 4.8 C 7.2 4.8 6.6 5.3 6.6 6 L 5.4 6 C 5.4 4.6 6.5 3.6 8 3.6 Z M 8 10.6 A 0.85 0.85 0 1 1 7.99 10.6 Z',
        },
      ],
    },
  ];

  ngOnInit(): void {
    // Display settings (idle sign-out minutes, upload limits, organisation name, urgent window)
    // come from the server once per session; until they arrive the built-in defaults apply.
    this.settingsApi.loadPublicSettings().subscribe({ error: () => undefined });
    this.idle.start();
    // The urgent-cases endpoints and hub are [Authorize]d — only touch them when permitted.
    if (this.canViewUrgentCases) {
      this.urgentCasesApi.getActive().subscribe((cases) => this.urgentCaseCount.set(cases.length));
      this.urgentCasesHub.connect();
    }
    if (this.auth.hasPermission(Permissions.Guests.MigrationReview)) {
      this.migrationReviewApi.getPendingCount().subscribe({
        next: (count) => this.informReviewCount.set(count || null),
        error: () => this.informReviewCount.set(null),
      });
    }
    if (this.canManageMdt) {
      this.mdtApi.getQueue().subscribe({
        next: (queue) => this.mdtPendingCount.set(queue.pending.length || null),
        error: () => this.mdtPendingCount.set(null),
      });
    }
  }

  onSearchInput(value: string): void {
    this.searchTerm.set(value);
    const q = value.trim();
    this.suggestQuery$.next(q);
    if (q.length < 2) {
      // Under the server's 2-char minimum nothing is shown — drop any stale list immediately.
      this.suggestions.set(null);
      this.activeSuggestionIndex.set(-1);
    } else {
      this.suggestionsOpen.set(true);
    }
  }

  onSearchFocus(): void {
    // Re-focusing with a still-valid query re-opens the previously fetched list.
    if (this.searchTerm().trim().length >= 2 && this.suggestions() !== null) {
      this.suggestionsOpen.set(true);
    }
  }

  onSearchKeydown(event: KeyboardEvent): void {
    const items = this.suggestions();
    switch (event.key) {
      case 'ArrowDown':
      case 'ArrowUp': {
        if (!this.suggestionsVisible() || !items || items.length === 0) {
          return;
        }
        event.preventDefault();
        this.activeSuggestionIndex.update((i) =>
          event.key === 'ArrowDown' ? (i + 1) % items.length : i <= 0 ? items.length - 1 : i - 1,
        );
        break;
      }
      case 'Enter': {
        const i = this.activeSuggestionIndex();
        if (this.suggestionsVisible() && items && i >= 0 && i < items.length) {
          event.preventDefault();
          this.selectSuggestion(items[i]);
        } else {
          // Fallback: preserve the original Enter behavior (guest list filtered by ?q=).
          this.submitSearch();
        }
        break;
      }
      case 'Escape': {
        if (this.suggestionsVisible()) {
          event.preventDefault();
          this.closeSuggestions();
        }
        break;
      }
    }
  }

  selectSuggestion(suggestion: GuestSuggestionDto): void {
    this.searchTerm.set('');
    // Reset distinctUntilChanged state so re-typing the same query fetches again.
    this.suggestQuery$.next('');
    this.suggestions.set(null);
    this.closeSuggestions();
    void this.router.navigate(['/guests', suggestion.id]);
  }

  closeSuggestions(): void {
    this.suggestionsOpen.set(false);
    this.activeSuggestionIndex.set(-1);
  }

  /** Ctrl + K / ⌘K focuses the header search, as its hint keys advertise. An open modal
   *  dialog keeps focus — the search sits behind its backdrop. */
  onGlobalKeydown(event: KeyboardEvent): void {
    // `key` can be missing on synthetic keydowns (e.g. Chrome autofill).
    if (event.key?.toLowerCase() !== 'k' || !(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey) return;
    const input = this.searchInput()?.nativeElement;
    if (!input || document.querySelector('[aria-modal="true"]')) return;
    event.preventDefault(); // the browser's own Ctrl + K moves focus to its address bar
    input.focus();
    input.select();
  }

  onDocumentClick(event: MouseEvent): void {
    const box = this.searchBox()?.nativeElement;
    if (this.suggestionsOpen() && box && !box.contains(event.target as Node)) {
      this.closeSuggestions();
    }
  }

  /** Same humanization the guest data sheet's status pills use. */
  statusLabel(status: GuestStatus): string {
    return status === 'OnHold' ? 'Inactive' : status;
  }

  submitSearch(): void {
    const q = this.searchTerm().trim();
    this.closeSuggestions();
    void this.router.navigate(['/guests'], { queryParams: q ? { q } : {} });
  }

  goToUrgentCases(): void {
    void this.router.navigateByUrl('/urgent-cases');
  }

  toggleMobileNav(): void {
    this.mobileNavOpen.update((open) => !open);
  }

  closeMobileNav(): void {
    this.mobileNavOpen.set(false);
  }

  logout(): void {
    this.auth.logout();
    this.router.navigateByUrl('/login');
  }
}
