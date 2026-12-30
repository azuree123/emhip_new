import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import {
  AddContactRequest,
  GuestCarePlansDto,
  GuestContactSummaryDto,
  SaveCarePlanRequest,
  CaseloadAssignmentDto,
  ReassignGuestRequest,
  GuestNoteDto,
  ChangePathwayRequest,
  CaseworkNoteInput,
  CpnAssessmentInput,
  GuestCpnAssessmentDto,
  GuestCpnRecordDto,
  CaseworkNoteDto,
  GroupContactResult,
  LogGroupContactRequest,
  AddNoteRequest,
  AllocateGuestRequest,
  ClinicalProfileDto,
  CmhwOptionDto,
  CreatePathwayReferralRequest,
  DialogScores,
  GuestActionDto,
  GuestActionRequest,
  GuestClinicalDto,
  GuestDemographicsDto,
  GuestDialogDto,
  GuestFollowUpsDto,
  GuestInitialConversationDto,
  GuestListItemDto,
  GuestOverviewDto,
  GuestPathwayDto,
  GuestStatus,
  GuestSuggestionDto,
  KeysetPage,
  PathwayCategory,
  RecordInitialConversationRequest,
  RecordRiskAssessmentRequest,
  RegisterGuestRequest,
  ScheduleFollowUpRequest,
  UpdateClinicalProfileRequest,
  UpdateDemographicsRequest,
  GuestAuditEntryDto,
} from './api-models';

/** Maps 1:1 to GuestsController — see ARCHITECTURE.md "API surface". */
@Injectable({ providedIn: 'root' })
export class GuestsApiService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/guests`;

  getGuestList(opts: {
    q?: string;
    status?: GuestStatus;
    pathway?: PathwayCategory;
    /** true = only guests whose latest risk assessment has flags; false = only guests without. */
    risk?: boolean;
    /** Staff GUID from getCmhwOptions() — filters to guests assigned to that CMHW. */
    cmhw?: string;
    /** Only guests whose last contact falls within the past N days. */
    lastActivityDays?: number;
    /** true = only guests currently flagged urgent (spec §3.3); false = only non-urgent. */
    urgent?: boolean;
    /** Demographic filters behind the Guest Report's "Additional filters" drawer. */
    ethnicity?: string;
    gender?: string;
    countryOfOrigin?: string;
    /** Inclusive age bounds in years, derived from date of birth server-side. */
    ageMin?: number;
    ageMax?: number;
    /** A GuestSegments key — the drill-through behind a dashboard/report count. */
    segment?: string;
    /** Clinical pathway (MentalWellbeing / ClinicalSupport / CommunityRecovery) — not `pathway`. */
    clinicalPathway?: string;
    /** The Reports screen's period: guests registered on these inclusive days (yyyy-MM-dd). */
    registeredFrom?: string;
    registeredTo?: string;
    /** The window a report segment ending "InPeriod" is measured over (yyyy-MM-dd); all time when unset. */
    periodFrom?: string;
    periodTo?: string;
    /** Exact referral source — the Reports Overview's referral-source rows. */
    referralSource?: string;
    cursor?: string;
    pageSize?: number;
  }): Observable<KeysetPage<GuestListItemDto>> {
    let params = new HttpParams();
    if (opts.q) params = params.set('q', opts.q);
    if (opts.status) params = params.set('status', opts.status);
    if (opts.pathway) params = params.set('pathway', opts.pathway);
    // risk=false is a real filter (low-risk only), so test for undefined rather than truthiness.
    if (opts.risk !== undefined) params = params.set('risk', opts.risk);
    if (opts.cmhw) params = params.set('cmhw', opts.cmhw);
    if (opts.lastActivityDays) params = params.set('lastActivityDays', opts.lastActivityDays);
    if (opts.urgent !== undefined) params = params.set('urgent', opts.urgent);
    if (opts.ethnicity) params = params.set('ethnicity', opts.ethnicity);
    if (opts.gender) params = params.set('gender', opts.gender);
    if (opts.countryOfOrigin) params = params.set('countryOfOrigin', opts.countryOfOrigin);
    if (opts.ageMin !== undefined) params = params.set('ageMin', opts.ageMin);
    if (opts.ageMax !== undefined) params = params.set('ageMax', opts.ageMax);
    if (opts.segment) params = params.set('segment', opts.segment);
    if (opts.clinicalPathway) params = params.set('clinicalPathway', opts.clinicalPathway);
    if (opts.registeredFrom) params = params.set('registeredFrom', opts.registeredFrom);
    if (opts.registeredTo) params = params.set('registeredTo', opts.registeredTo);
    if (opts.periodFrom) params = params.set('periodFrom', opts.periodFrom);
    if (opts.periodTo) params = params.set('periodTo', opts.periodTo);
    if (opts.referralSource) params = params.set('referralSource', opts.referralSource);
    if (opts.cursor) params = params.set('cursor', opts.cursor);
    if (opts.pageSize) params = params.set('pageSize', opts.pageSize);
    return this.http.get<KeysetPage<GuestListItemDto>>(this.base, { params });
  }

  /** Top-bar search autocomplete — matches names or "G-1001" references within the caller's hub. */
  suggest(q: string, limit = 8): Observable<GuestSuggestionDto[]> {
    const params = new HttpParams().set('q', q).set('limit', limit);
    return this.http.get<GuestSuggestionDto[]>(`${this.base}/suggest`, { params });
  }

  /** CMHW options for the guest list's "Assigned CMHW" filter — current hub only. */
  getCmhwOptions(): Observable<CmhwOptionDto[]> {
    return this.http.get<CmhwOptionDto[]>(`${this.base}/cmhws`);
  }

  register(request: RegisterGuestRequest): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(this.base, request);
  }

  getOverview(guestId: string): Observable<GuestOverviewDto> {
    return this.http.get<GuestOverviewDto>(`${this.base}/${guestId}/overview`);
  }

  getDemographics(guestId: string): Observable<GuestDemographicsDto> {
    return this.http.get<GuestDemographicsDto>(`${this.base}/${guestId}/demographics`);
  }

  updateDemographics(guestId: string, request: UpdateDemographicsRequest): Observable<void> {
    return this.http.put<void>(`${this.base}/${guestId}/demographics`, request);
  }

  /** Adds a missing date of birth or confirms consent (guests migrated from INFORM). */
  updateIdentity(guestId: string, request: { dateOfBirth: string | null; confirmConsent: boolean }): Observable<void> {
    return this.http.put<void>(`${this.base}/${guestId}/identity`, request);
  }

  getClinical(guestId: string): Observable<GuestClinicalDto> {
    return this.http.get<GuestClinicalDto>(`${this.base}/${guestId}/clinical`);
  }

  recordRiskAssessment(guestId: string, request: RecordRiskAssessmentRequest): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/risk-assessments`, request);
  }

  getPathway(guestId: string): Observable<GuestPathwayDto> {
    return this.http.get<GuestPathwayDto>(`${this.base}/${guestId}/pathway`);
  }

  createPathwayReferral(guestId: string, request: CreatePathwayReferralRequest): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/pathway`, request);
  }

  getFollowUps(guestId: string): Observable<GuestFollowUpsDto> {
    return this.http.get<GuestFollowUpsDto>(`${this.base}/${guestId}/followups`);
  }

  scheduleFollowUp(guestId: string, request: ScheduleFollowUpRequest): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/followups`, request);
  }

  getInitialConversation(guestId: string): Observable<GuestInitialConversationDto> {
    return this.http.get<GuestInitialConversationDto>(`${this.base}/${guestId}/initial-conversation`);
  }

  recordInitialConversation(guestId: string, request: RecordInitialConversationRequest): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/initial-conversation`, request);
  }

  addContact(guestId: string, request: AddContactRequest): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/contacts`, request);
  }

  /** All quick notes for the guest, pinned first. */
  getNotes(guestId: string): Observable<GuestNoteDto[]> {
    return this.http.get<GuestNoteDto[]>(`${this.base}/${guestId}/notes`);
  }

  addNote(guestId: string, request: AddNoteRequest): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/notes`, request);
  }

  /** Pinned notes surface on the guest overview. */
  setNotePinned(guestId: string, noteId: string, isPinned: boolean): Observable<void> {
    return this.http.put<void>(`${this.base}/${guestId}/notes/${noteId}/pin`, { isPinned });
  }

  /**
   * Part 1 of the CPN record, plus whether a new one may be started. `canCreate` is false once a
   * Part 1 has been submitted — the design allows exactly one per guest.
   */
  /** CPN Record tab — referral, allocation and every CPN contact logged since. */
  getCpnRecord(guestId: string): Observable<GuestCpnRecordDto> {
    return this.http.get<GuestCpnRecordDto>(`${this.base}/${guestId}/cpn-record`);
  }

  getCpnAssessment(guestId: string): Observable<GuestCpnAssessmentDto> {
    return this.http.get<GuestCpnAssessmentDto>(`${this.base}/${guestId}/cpn-assessment`);
  }

  /**
   * Saves Part 1. `submit: false` keeps it as a resumable draft; submitting finalises it, writes
   * the linked contact and schedules the next appointment.
   */
  saveCpnAssessment(guestId: string, input: CpnAssessmentInput, submit: boolean): Observable<{ id: string }> {
    const params = new HttpParams().set('submit', submit);
    return this.http.put<{ id: string }>(`${this.base}/${guestId}/cpn-assessment`, input, { params });
  }

  /** Casework notes (SBAR clinical records), newest first. */
  getCaseworkNotes(guestId: string): Observable<CaseworkNoteDto[]> {
    return this.http.get<CaseworkNoteDto[]>(`${this.base}/${guestId}/casework-notes`);
  }

  /**
   * Saves a casework note. `submit: false` keeps it as a draft; submitting writes the linked
   * contact, the actions arising, and the next-contact follow-up.
   */
  saveCaseworkNote(guestId: string, input: CaseworkNoteInput, submit: boolean): Observable<{ id: string }> {
    const params = new HttpParams().set('submit', submit);
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/casework-notes`, input, { params });
  }

  /** One Activity / Hospitality contact for several guests — a submitted note and contact on each record. */
  logGroupContact(request: LogGroupContactRequest): Observable<GroupContactResult> {
    return this.http.post<GroupContactResult>(`${this.base}/group-contacts`, request);
  }

  updateCaseworkNote(guestId: string, noteId: string, input: CaseworkNoteInput, submit: boolean): Observable<void> {
    const params = new HttpParams().set('submit', submit);
    return this.http.put<void>(`${this.base}/${guestId}/casework-notes/${noteId}`, input, { params });
  }

  /** Discards a draft; submitted notes are part of the clinical record and cannot be deleted. */
  deleteCaseworkNote(guestId: string, noteId: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${guestId}/casework-notes/${noteId}`);
  }

  /** Removes a file from a draft note (soft-deletes the document). Author only. */
  removeCaseworkNoteAttachment(guestId: string, noteId: string, documentId: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${guestId}/casework-notes/${noteId}/attachments/${documentId}`);
  }

  // ---- UK GDPR: accountability and data-subject rights ----

  /** Who has viewed or changed the record, newest first (guests.audit.view). */
  getAccessLog(guestId: string, limit = 200): Observable<GuestAuditEntryDto[]> {
    const params = new HttpParams().set('limit', limit);
    return this.http.get<GuestAuditEntryDto[]>(`${this.base}/${guestId}/access-log`, { params });
  }

  /** Subject-access export — the complete record as a JSON file, logged server-side as a disclosure. */
  exportRecord(guestId: string): Observable<Blob> {
    return this.http.get(`${this.base}/${guestId}/export`, { responseType: 'blob' });
  }

  /** Irreversibly anonymises the record (right to erasure / end of retention). */
  anonymise(guestId: string, reason: string): Observable<void> {
    return this.http.post<void>(`${this.base}/${guestId}/anonymise`, { reason });
  }

  /** Care Plan tab — the active plan with goals, plus closed plans as history. */
  getCarePlan(guestId: string): Observable<GuestCarePlansDto> {
    return this.http.get<GuestCarePlansDto>(`${this.base}/${guestId}/care-plan`);
  }

  /** Updates the active plan; goals omitted from the list are removed. */
  saveCarePlan(guestId: string, request: SaveCarePlanRequest): Observable<{ id: string }> {
    return this.http.put<{ id: string }>(`${this.base}/${guestId}/care-plan`, request);
  }

  /** "Create New Plan" — supersedes the active plan, if any, and starts a fresh one. */
  createCarePlan(guestId: string, request: SaveCarePlanRequest): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/care-plan`, request);
  }

  /** "Export Plan" — plain-text copy of one plan; the server logs the export. */
  exportCarePlan(guestId: string, carePlanId: string): Observable<Blob> {
    return this.http.get(`${this.base}/${guestId}/care-plan/${carePlanId}/export`, { responseType: 'blob' });
  }

  /** Closes the active plan; closed plans become read-only history. */
  closeCarePlan(guestId: string, status: 'Completed' | 'Superseded'): Observable<void> {
    return this.http.post<void>(`${this.base}/${guestId}/care-plan/close`, { status });
  }

  /** Contact History tab — every recorded contact, newest first. */
  getContactHistory(guestId: string, cursor?: string, pageSize = 25): Observable<KeysetPage<GuestContactSummaryDto>> {
    let params = new HttpParams().set('pageSize', pageSize);
    if (cursor) params = params.set('cursor', cursor);
    return this.http.get<KeysetPage<GuestContactSummaryDto>>(`${this.base}/${guestId}/contacts`, { params });
  }

  /** Reassigns the guest's CMHW and logs it (spec §4.4). */
  reassign(guestId: string, request: ReassignGuestRequest): Observable<void> {
    return this.http.post<void>(`${this.base}/${guestId}/reassign`, request);
  }

  /** Append-only allocation history for the guest. */
  getCaseloadHistory(guestId: string): Observable<CaseloadAssignmentDto[]> {
    return this.http.get<CaseloadAssignmentDto[]>(`${this.base}/${guestId}/caseload-history`);
  }

  /** "Change Pathway" — moves the guest and appends the pathway-history entry. */
  changePathway(guestId: string, request: ChangePathwayRequest): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/pathway-changes`, request);
  }

  /** DIALOG tab — baseline (version 1), latest and full history. */
  getDialog(guestId: string): Observable<GuestDialogDto> {
    return this.http.get<GuestDialogDto>(`${this.base}/${guestId}/dialog`);
  }

  /** Records the next DIALOG version; scores are 1–7 per domain. */
  recordDialogAssessment(guestId: string, scores: DialogScores): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/dialog-assessments`, scores);
  }

  getActions(guestId: string): Observable<GuestActionDto[]> {
    return this.http.get<GuestActionDto[]>(`${this.base}/${guestId}/actions`);
  }

  addAction(guestId: string, request: GuestActionRequest): Observable<{ id: string }> {
    return this.http.post<{ id: string }>(`${this.base}/${guestId}/actions`, request);
  }

  updateAction(guestId: string, actionId: string, request: GuestActionRequest): Observable<void> {
    return this.http.put<void>(`${this.base}/${guestId}/actions/${actionId}`, request);
  }

  deleteAction(guestId: string, actionId: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${guestId}/actions/${actionId}`);
  }

  getClinicalProfile(guestId: string): Observable<ClinicalProfileDto> {
    return this.http.get<ClinicalProfileDto>(`${this.base}/${guestId}/clinical-profile`);
  }

  updateClinicalProfile(guestId: string, request: UpdateClinicalProfileRequest): Observable<void> {
    return this.http.put<void>(`${this.base}/${guestId}/clinical-profile`, request);
  }

  /** Register flow "Pathway & allocation" step. */
  allocate(guestId: string, request: AllocateGuestRequest): Observable<void> {
    return this.http.post<void>(`${this.base}/${guestId}/allocation`, request);
  }
}
