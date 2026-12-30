// Mirrors the DTOs in src/Emhip.Application/**/Dtos and src/Emhip.Api/Controllers/**.
// Keep field names/casing exactly in sync with the C# records (System.Text.Json's default
// camelCase output).

/** Engagement status per spec §4.7. Urgency is a separate flag, not a status. */
export type GuestStatus = 'New' | 'Active' | 'OnHold';

/** Referral classification (spec §6.2); Secondary referrals carry a subcategory. */
export type ReferralType = 'Primary' | 'Secondary';
/** "How did you hear about us?" tickboxes — sent and received as a list of these names. */
export type HeardAboutUsSource = 'Nhs' | 'OtherStatutoryServices' | 'SocialMedia' | 'Outreach' | 'Other';
export type ContactType = 'PhoneCall' | 'InPerson' | 'VideoCall' | 'TextMessage' | 'Email';
export type ContactOutcome = 'Successful' | 'NoAnswer' | 'LeftMessage' | 'Declined' | 'Rescheduled';
export type NoteColor = 'Yellow' | 'Green' | 'Orange' | 'Purple';
export type FollowUpStatus = 'Scheduled' | 'Completed' | 'Overdue' | 'Cancelled';
export type PathwayCategory =
  | 'HousingAdvice'
  | 'EmploymentSupport'
  | 'BenefitsFinancialSupport'
  | 'FoodEssentials'
  | 'ImmigrationLegalAdvice'
  | 'OtherPracticalAdvice';
export type PathwayStatus = 'Referred' | 'InProgress' | 'Completed' | 'Declined';
/** Register-flow "Pathway & allocation" — the guest's overall clinical pathway. */
export type GuestPathway = 'MentalWellbeing' | 'ClinicalSupport' | 'CommunityRecovery';

export interface KeysetPage<T> {
  /** Total rows matching the filters — present only on the first page (no cursor); carry it forward. */
  totalCount: number | null;
  items: T[];
  nextCursor: string | null;
  hasMore: boolean;
}

export interface GuestListItemDto {
  id: string;
  /** Sequential human-friendly reference; render as "G-{guestNumber}". */
  guestNumber: number;
  firstName: string;
  lastName: string;
  /** Null for a guest migrated without one. */
  dateOfBirth: string | null;
  status: GuestStatus;
  assignedCmhwName: string | null;
  registeredAt: string;
  lastContactAt: string | null;
  /** Latest pathway referral category (PathwayCategory name), or null if never referred. */
  pathwayCategory: string | null;
  /** True when the guest's latest risk assessment carries any flag. */
  hasRiskFlags: boolean;
  /** Temporary safety escalation — independent of status and pathway. */
  isUrgent: boolean;
  /** Due date (yyyy-MM-dd) of the next scheduled follow-up, or null. */
  nextContactDue: string | null;
  /** Clinical pathway — the only pathways: Mental Wellbeing, Clinical Support, Community Recovery. */
  pathway: GuestPathway | null;
}

/** Option for the guest list's "Assigned CMHW" filter — GET /guests/cmhws. */
export interface CmhwOptionDto {
  id: string;
  displayName: string;
}

export interface GuestNoteDto {
  id: string;
  body: string;
  color: string;
  isPinned: boolean;
  authorName: string;
  createdAt: string;
}

export interface GuestContactSummaryDto {
  id: string;
  /** Contact method (PhoneCall, InPerson, TextMessage, …). */
  type: string;
  outcome: string;
  occurredAt: string;
  createdByName: string;
  /** The contact type the worker chose on Add Contact; null for CPN contacts and when no type was recorded. */
  category: CaseworkNoteCategory | null;
  isCpnContact: boolean;
  /** The activity, the AFA advice given, or "Session N" / "Initial assessment" for a CPN contact. */
  detail: string | null;
}

/** One guest at a group Activity / Hospitality session; `highRisk` is their own Activity risk check. */
export interface GroupContactAttendee {
  guestId: string;
  highRisk: boolean;
}

/** POST /guests/group-contacts — one Activity or Hospitality contact logged for several guests. */
export interface LogGroupContactRequest {
  category: 'Activity' | 'Hospitality';
  occurredAt: string;
  attendees: GroupContactAttendee[];
  activityType: string | null;
  occasion: string | null;
  notes: string | null;
}

export interface GroupContactResult {
  logged: number;
  noteIds: string[];
}

/** Top-bar search autocomplete row — GET /guests/suggest?q=. */
export interface GuestSuggestionDto {
  id: string;
  guestNumber: number;
  fullName: string;
  status: GuestStatus;
}

export interface GuestOverviewDto {
  id: string;
  /** Sequential human-friendly reference; render as "G-{guestNumber}". */
  guestNumber: number;
  firstName: string;
  lastName: string;
  /** Null for a guest migrated without one. */
  dateOfBirth: string | null;
  /** False = not recorded (a migrated guest). */
  consentGiven: boolean;
  consentGivenAt: string | null;
  status: GuestStatus;
  contactPhone: string | null;
  contactEmail: string | null;
  /** Captured at registration — shown read-only in the Demographics tab's "Personal details". */
  addressLine1: string | null;
  postCode: string | null;
  assignedCmhwName: string | null;
  registeredAt: string;
  hasActiveRiskFlags: boolean;
  openFollowUpCount: number;
  pathway: GuestPathway | null;
  afaSupportNeeded: boolean;
  referralSource: string | null;
  referralType: ReferralType | null;
  referralSubcategory: string | null;
  /** "How did you hear about us?" — the ticked boxes in form order; empty when not recorded. */
  heardAboutUs: HeardAboutUsSource[] | null;
  /** The guest's own words when 'Other' is ticked. */
  heardAboutUsOther: string | null;
  isUrgent: boolean;
  urgentSince: string | null;
  lastActivityAt: string | null;
  pinnedNotes: GuestNoteDto[];
  recentContacts: GuestContactSummaryDto[];
}

export interface GuestDemographicsDto {
  guestId: string;
  ethnicity: string | null;
  nationality: string | null;
  preferredLanguage: string | null;
  interpreterNeeded: boolean;
  housingStatus: string | null;
  employmentStatus: string | null;
  maritalStatus?: string | null;
  livingGroup?: string | null;
  /** Reported separately from nationality; drives the demographics filters. */
  countryOfOrigin?: string | null;
  emergencyContactName: string | null;
  emergencyContactPhone: string | null;
  emergencyContactRelationship: string | null;
  gpName: string | null;
  gpPractice: string | null;
  nhsNumber: string | null;
}

export interface RiskAssessmentDto {
  id: string;
  version: number;
  suicidalIdeation: boolean;
  selfHarm: boolean;
  riskToOthers: boolean;
  severeDeterioration: boolean;
  safeguardingConcern: boolean;
  notes: string | null;
  assessedByName: string;
  assessedAt: string;
  otherRisk: boolean;
  otherRiskDetails: string | null;
}

export interface GuestClinicalDto {
  guestId: string;
  history: RiskAssessmentDto[];
}

export interface PathwayReferralDto {
  id: string;
  category: string;
  detail: string | null;
  status: string;
  referredByName: string;
  referredAt: string;
}

/** One entry in the append-only pathway history (what changed, why, who authorised it). */
export interface PathwayChangeDto {
  id: string;
  fromPathway: GuestPathway | null;
  toPathway: GuestPathway;
  reason: string | null;
  assignedByName: string | null;
  /** The clinically meaningful date the change took effect (yyyy-MM-dd). */
  changedOn: string;
  recordedByName: string;
  createdAt: string;
}

export interface ChangePathwayRequest {
  pathway: GuestPathway;
  /** Required — every pathway change records why it was made. */
  reason: string;
  /** Staff member who authorised the change; falls back to assignedByName for non-portal clinicians. */
  assignedByStaffId?: string | null;
  assignedByName?: string | null;
  changedOn: string;
}

// ---- CPN initial assessment (Part 1 of the Add Contact popup) ----

export type CpnAssessmentStatus = 'Draft' | 'Submitted';
export type RiskRating = 'NotApplicable' | 'Low' | 'Medium' | 'High';
export type CapacityToConsent = 'HasCapacity' | 'LacksCapacity' | 'Uncertain';
export type YesNoUnknown = 'No' | 'Yes' | 'Unknown';

/** The nine risk domains rated in Part 1, in the order the design lists them. */
export type CpnRiskDomain =
  | 'SelfHarmShortTerm'
  | 'SelfHarmLongTerm'
  | 'SuicideShortTerm'
  | 'SuicideLongTerm'
  | 'HarmToOthers'
  | 'HarmFromOthers'
  | 'RiskToChildren'
  | 'RefusingServices'
  | 'SelfNeglect';

export interface CpnRiskDomainDto {
  domain: CpnRiskDomain;
  rating: RiskRating;
  notes?: string | null;
}

/** The Part 1 field set — shared by the save payload and the read model. */
export interface CpnAssessmentInput {
  contactMethod: ContactType;
  occurredAt: string;
  /** Lookup codes from the Cpn* lookup categories. */
  methodOfAssessment?: string | null;
  othersPresent?: string | null;
  reasonForReferral?: string | null;
  referredBy?: string | null;
  currentDiagnosis?: string | null;
  diagnosisDetail?: string | null;
  currentMedication?: string | null;
  previousPresentations?: string | null;
  previousInpatientAdmission: YesNoUnknown;
  previousMhaSection: YesNoUnknown;
  talkingTherapies?: string | null;
  personalHistory?: string | null;
  familyMentalIllness?: string | null;
  appearanceAndBehaviour?: string | null;
  /** The design labels this "Speed"; its placeholder is the MSE speech domain. */
  speech?: string | null;
  moodSubjective?: string | null;
  moodObjective?: string | null;
  affect?: string | null;
  thoughtsFormAndContent?: string | null;
  perceptions?: string | null;
  cognition?: string | null;
  insight?: string | null;
  energyAndSleep?: string | null;
  appetite?: string | null;
  socialIsolation?: string | null;
  substanceUse?: string | null;
  socialCircumstances?: string | null;
  capacityToConsent: CapacityToConsent;
  capacityNotes?: string | null;
  overallRiskRating: RiskRating;
  riskDomains: CpnRiskDomainDto[];
  clinicalFormulation?: string | null;
  recommendedPlan?: string | null;
  safetyPlan?: string | null;
  followUpFrequency?: string | null;
  nextAppointmentDate?: string | null;
}

export interface CpnInitialAssessmentDto extends CpnAssessmentInput {
  id: string;
  guestId: string;
  status: CpnAssessmentStatus;
  authorName: string;
  createdAt: string;
  submittedAt: string | null;
}

export interface GuestCpnAssessmentDto {
  assessment: CpnInitialAssessmentDto | null;
  /** False once Part 1 has been submitted — the design allows only one per guest. */
  canCreate: boolean;
}

// ---- Casework notes (the SBAR clinical note behind "Add contact") ----

export type CaseworkNoteCategory = 'Casework' | 'Activity' | 'Meeting' | 'DailyLog' | 'Hospitality' | 'Afa';
export type CaseworkNoteStatus = 'Draft' | 'Submitted';
export type CaseworkRiskLevel = 'NoRiskDetected' | 'Low' | 'Medium' | 'High';

/**
 * The New Casework Note's single-choice risk assessment. The six criteria are immediate risks —
 * submitting one opens (or adds to) the guest's urgent case; NoneApply and NoteConcern do not.
 */
export type CaseworkRiskCheck =
  | 'NoneApply'
  | 'NoteConcern'
  | 'SuicidalIdeationOrSelfHarm'
  | 'RiskOfHarmToOthers'
  | 'PsychosisNotUnderMhTeam'
  | 'ImmediateRiskOfHomelessness'
  | 'NoAccessToFood'
  | 'SafeguardingConcern';

/** Which of the two CPN forms a contact uses — the design's "CPN session type" cards. */
export type CpnSessionType = 'InitialAssessment' | 'FollowUpSession';

/** An action the worker adds while writing the note ("Actions arising from this note"). */
export interface CaseworkActionInput {
  description: string;
  dueDate: string;
  assignedToStaffId?: string | null;
}

export interface CaseworkNoteActionDto {
  id: string;
  description: string;
  dueDate: string;
  isCompleted: boolean;
  assignedToName: string | null;
}

export interface CaseworkNoteInput {
  /** Null for a CPN session: the contact-type chips only appear when the CPN toggle is off. */
  category: CaseworkNoteCategory | null;
  contactMethod: ContactType;
  occurredAt: string;
  situation?: string | null;
  background?: string | null;
  /** Required to submit; drafts may leave it empty. */
  assessment?: string | null;
  recommendation?: string | null;
  riskLevel: CaseworkRiskLevel;
  riskNotes?: string | null;
  isCpnContact: boolean;
  cpnSessionType?: CpnSessionType | null;
  guestReportedChanges?: string | null;
  serviceInvolvementChanges?: string | null;
  additionalNotes?: string | null;
  /** Required to submit unless noNextContactRequired is ticked. */
  nextContactDate?: string | null;
  /** "No next contact needed" — the explicit opt-out from the mandatory next contact date. */
  noNextContactRequired: boolean;
  mdtDiscussionRequested: boolean;
  cpnReferralRequested: boolean;
  actions: CaseworkActionInput[];
  /** "Refer this guest to the CPN" — primary reason (lookup label), urgency and rationale. */
  cpnReferralReason?: string | null;
  cpnReferralUrgency?: string | null;
  cpnReferralRationale?: string | null;
  /** "Add this guest for MDT discussion" — reason and what the team should consider. */
  mdtDiscussionReason?: string | null;
  mdtDiscussionDetails?: string | null;
  /** Activity contact: the hub activity (HubActivity lookup) and/or the free-text occasion. */
  activityType?: string | null;
  occasion?: string | null;
  /** AFA contact: the type of practical advice given (AfaAdviceType lookup). */
  adviceType?: string | null;
  /** New Casework Note: the single-choice risk assessment (the Add Contact popup leaves it null). */
  riskCheck?: CaseworkRiskCheck | null;
  /** New Casework Note: how the optional AFA advice was given — submitting files an AFA contact. */
  afaContactMethod?: ContactType | null;
  /** New Casework Note: existing guest actions ticked off in this session (completed on submit). */
  completedActionIds?: string[];
}

export interface CaseworkNoteDto {
  id: string;
  guestId: string;
  category: CaseworkNoteCategory | null;
  status: CaseworkNoteStatus;
  contactMethod: ContactType;
  occurredAt: string;
  situation: string | null;
  background: string | null;
  assessment: string | null;
  recommendation: string | null;
  riskLevel: CaseworkRiskLevel;
  riskNotes: string | null;
  isCpnContact: boolean;
  cpnSessionType: CpnSessionType | null;
  /** "Follow-up session N" — the note's position in the guest's CPN series. */
  sessionNumber: number | null;
  guestReportedChanges: string | null;
  serviceInvolvementChanges: string | null;
  additionalNotes: string | null;
  nextContactDate: string | null;
  noNextContactRequired: boolean;
  mdtDiscussionRequested: boolean;
  cpnReferralRequested: boolean;
  activityType: string | null;
  occasion: string | null;
  adviceType: string | null;
  authorName: string;
  createdAt: string;
  submittedAt: string | null;
  actions: CaseworkNoteActionDto[];
  /** Files attached through the Document Management module with this note's id. */
  attachments: CaseworkNoteAttachmentDto[];
  riskCheck: CaseworkRiskCheck | null;
  afaContactMethod: ContactType | null;
  /** Ids of the existing actions ticked off in the session — re-ticked when a draft is resumed. */
  completedActionIds: string[] | null;
  /** The same actions as rows, for "Actions updated in this session" in the note history. */
  completedActions: CaseworkNoteActionDto[] | null;
  /** When the note's immediate risk opened or added to an urgent case: its follow-up deadline. */
  urgentDeadlineAt: string | null;
  /** When the note was last saved (drafts are re-saved; submitted notes never change). */
  updatedAt: string | null;
}

export interface CaseworkNoteAttachmentDto {
  documentId: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  uploadedAt: string;
  uploadedByName: string;
}

export interface GuestPathwayDto {
  guestId: string;
  currentPathway: GuestPathway | null;
  afaSupportNeeded: boolean;
  /** Append-only history, newest first. */
  changes: PathwayChangeDto[];
  referrals: PathwayReferralDto[];
}

export interface FollowUpItemDto {
  id: string;
  dueDate: string;
  status: string;
  assigneeName: string;
  notes: string | null;
  completedAt: string | null;
}

export interface GuestFollowUpsDto {
  guestId: string;
  followUps: FollowUpItemDto[];
}

export interface GuestInitialConversationDto {
  guestId: string;
  presentingIssues: string | null;
  notes: string | null;
  consentConfirmed: boolean;
  /** Mandatory answer captured at the conversation (spec §4.2). */
  immediateRisk: boolean;
  nextContactDate: string | null;
  /** The pathway classified at this conversation (the guest's current allocation). */
  pathway: GuestPathway | null;
  afaSupportNeeded: boolean;
  assignedCmhwName: string | null;
  conductedByName: string;
  conductedAt: string;
}

export interface FollowUpQueueItemDto {
  id: string;
  guestId: string;
  guestName: string;
  /** Sequential human-friendly reference; render as "G-{guestNumber}". */
  guestNumber: number;
  dueDate: string;
  status: string;
  assigneeName: string;
  isOverdue: boolean;
}

export interface UrgentCaseDto {
  guestId: string;
  guestName: string;
  /** Sequential human-friendly reference; render as "G-{guestNumber}". */
  guestNumber: number;
  suicidalIdeation: boolean;
  selfHarm: boolean;
  riskToOthers: boolean;
  severeDeterioration: boolean;
  safeguardingConcern: boolean;
  assignedCmhwName: string | null;
  escalatedAt: string;
  otherRisk: boolean;
  otherRiskDetails: string | null;
}

export interface ActiveGuestRowDto {
  guestId: string;
  name: string;
  status: string;
  lastContactAt: string | null;
  nextFollowUpDue: string | null;
}

export interface CmhwDashboardDto {
  totalActiveGuests: number;
  pendingConversationGuests: number;
  inactiveGuests: number;
  urgentGuests: number;
  activeGuests: ActiveGuestRowDto[];
  urgentBanner: UrgentCaseDto[];
  clinicalComplexity: ClinicalIndicatorDto[];
}

/** One "Clinical Complexity Indicators" tile — guests whose latest risk assessment has the flag. */
export interface ClinicalIndicatorDto {
  label: string;
  count: number;
}

export interface PathwayDistributionDto {
  category: string;
  count: number;
  percentage: number;
}

export interface MonthlyStatDto {
  year: number;
  month: number;
  newGuests: number;
  closedGuests: number;
  contacts: number;
}

export interface RecentActivityDto {
  /** Plain English, e.g. "Opened guest record" / "Viewed urgent case". */
  description: string;
  actorName: string;
  occurredAt: string;
  /** The guest the activity concerns — shown by name and linked to their record. */
  guestId: string | null;
  guestName: string | null;
  guestNumber: number | null;
}

export interface HubManagerDashboardDto {
  totalGuestsAcrossHub: number;
  totalActiveGuests: number;
  pendingConversationGuests: number;
  inactiveGuests: number;
  urgentGuests: number;
  pathwayDistribution: PathwayDistributionDto[];
  monthlyStats: MonthlyStatDto[];
  recentActivity: RecentActivityDto[];
  clinicalComplexity: ClinicalIndicatorDto[];
  demographics: GuestDemographicsBreakdownDto;
  dataQuality: DataQualityIssueTileDto[];
  /** "CPN involvement" card — live counts plus the most recently seen CPN-involved guests. */
  cpnInvolvement: CpnInvolvementDto;
  /** "Caseload per CMHW" card — the same per-worker rows as the Caseload report. */
  caseloadPerCmhw: CaseloadReportRowDto[];
}

export interface CpnInvolvementDto {
  guestsWithCpnInvolved: number;
  initialAssessmentsSubmitted: number;
  followUpSessionsLast30Days: number;
  cpnReferralsLast30Days: number;
  guests: CpnInvolvedGuestDto[];
}

export interface CpnInvolvedGuestDto {
  guestId: string;
  guestNumber: number;
  name: string;
  status: GuestStatus;
  assignedCmhwName: string | null;
  lastCpnContactAt: string | null;
  hasInitialAssessment: boolean;
  followUpSessions: number;
}

export interface PathwayCategoryTotalDto {
  category: string;
  count: number;
  percentage: number;
}

export interface PathwayReportDto {
  from: string;
  to: string;
  /** Guests currently on each of the three clinical pathways (category = GuestPathway name). */
  categoryTotals: PathwayCategoryTotalDto[];
  totalAllocated: number;
  /** Current hub-wide counts (point-in-time) — the report header KPI tiles. */
  statusCounts: GuestStatusCountsDto;
  /** Registrations per calendar month inside the range — "Guest registrations over time". */
  monthlyRegistrations: MonthlyCountDto[];
  /** Event counts inside the range — "Activity this period". */
  activity: ReportActivityDto;
  /** From recorded guest demographics — "Ethnicity breakdown". */
  ethnicityBreakdown: BreakdownSliceDto[];
}

export interface GuestStatusCountsDto {
  total: number;
  active: number;
  pendingConversation: number;
  inactive: number;
  urgent: number;
}

export interface MonthlyCountDto {
  year: number;
  month: number;
  count: number;
}

export interface ReportActivityDto {
  guestsSeen: number;
  urgentFlagsRaised: number;
  followUpEntries: number;
  contactsRecorded: number;
}

export interface BreakdownSliceDto {
  label: string;
  count: number;
  percentage: number;
}

export interface RegisterGuestRequest {
  firstName: string;
  lastName: string;
  dateOfBirth: string;
  consentGiven: boolean;
  gender?: string | null;
  contactPhone?: string | null;
  contactEmail?: string | null;
  addressLine1?: string | null;
  addressLine2?: string | null;
  postCode?: string | null;
  assignedCmhwId?: string | null;
  /** Where the guest was referred from (GP referral, CMHT, Community organisation, Self-referral, …). */
  referralSource?: string | null;
  /** Primary or Secondary referral (spec §6.2). */
  referralType?: ReferralType | null;
  /** Required by the server when referralType is 'Secondary'. */
  referralSubcategory?: string | null;
  /** "How did you hear about us?" — optional; any number of boxes. */
  heardAboutUs?: HeardAboutUsSource[];
  /** Required by the server when heardAboutUs includes 'Other'; dropped otherwise. */
  heardAboutUsOther?: string | null;
}

export interface AddContactRequest {
  type: ContactType;
  outcome: ContactOutcome;
  occurredAt: string;
  notes?: string | null;
}

export interface AddNoteRequest {
  body: string;
  color: NoteColor;
  isPinned: boolean;
}

export interface ScheduleFollowUpRequest {
  dueDate: string;
  assigneeStaffId: string;
  notes?: string | null;
}

/** One action captured on the initial conversation form (spec §4.2 actions tracker). */
export interface InitialConversationActionInput {
  description: string;
  dueDate: string;
  assignedToStaffId?: string | null;
}

export interface RecordInitialConversationRequest {
  presentingIssues?: string | null;
  notes?: string | null;
  consentConfirmed: boolean;
  /** Mandatory Yes/No (spec §4.2); true raises the urgent flag automatically. */
  immediateRisk: boolean;
  /** Mandatory pathway classification. */
  pathway: GuestPathway;
  afaSupportNeeded: boolean;
  /** Required for Wellbeing Support and Additional / Clinical Support. */
  assignedCmhwId?: string | null;
  /** Required for the same one-to-one pathways. */
  nextContactDate?: string | null;
  actions?: InitialConversationActionInput[] | null;
}

export interface RecordRiskAssessmentRequest {
  suicidalIdeation: boolean;
  selfHarm: boolean;
  riskToOthers: boolean;
  severeDeterioration: boolean;
  safeguardingConcern: boolean;
  /** Required whenever a risk is ticked (an urgent case with no notes is rejected). */
  notes?: string | null;
  otherRisk?: boolean;
  /** Required when otherRisk is set. */
  otherRiskDetails?: string | null;
}

export interface CreatePathwayReferralRequest {
  category: PathwayCategory;
  detail?: string | null;
}

export interface UpdateDemographicsRequest {
  ethnicity?: string | null;
  nationality?: string | null;
  preferredLanguage?: string | null;
  interpreterNeeded: boolean;
  housingStatus?: string | null;
  employmentStatus?: string | null;
  maritalStatus?: string | null;
  livingGroup?: string | null;
  /** Reported separately from nationality; drives the demographics filters. */
  countryOfOrigin?: string | null;
  emergencyContactName?: string | null;
  emergencyContactPhone?: string | null;
  emergencyContactRelationship?: string | null;
  gpName?: string | null;
  gpPractice?: string | null;
  nhsNumber?: string | null;
}

// ---- DIALOG assessments (Guest Workspace DIALOG tab + register-flow DIALOG scale step) ----

/** The 11 DIALOG domains, each scored 1–7. */
export interface DialogScores {
  mentalHealth: number;
  physicalHealth: number;
  jobSituation: number;
  accommodation: number;
  leisureActivities: number;
  friendshipsSocialLife: number;
  relationshipWithFamily: number;
  personalSafety: number;
  practicalHelp: number;
  medication: number;
  meetingsWithMhStaff: number;
}

export interface DialogAssessmentDto extends DialogScores {
  id: string;
  version: number;
  assessedAt: string;
  assessedByName: string;
  total: number;
}

export interface GuestDialogDto {
  baseline: DialogAssessmentDto | null;
  latest: DialogAssessmentDto | null;
  history: DialogAssessmentDto[];
}

// ---- Guest actions (Guest Workspace Action tab) ----

export interface GuestActionDto {
  id: string;
  description: string;
  dueDate: string;
  assignedToStaffId: string | null;
  assignedToName: string | null;
  isCompleted: boolean;
  isOverdue: boolean;
  createdAt: string;
  completedAt: string | null;
}

export interface GuestActionRequest {
  description: string;
  dueDate: string;
  assignedToStaffId?: string | null;
  isCompleted: boolean;
}

// ---- Clinical profile (Guest Workspace Clinical Details tab) ----

export interface ClinicalProfileDto {
  guestId: string;
  previousMhDiagnosis: boolean;
  diagnosisGroups: string | null;
  presentingProblem: string | null;
  pastMhDifficulties: string | null;
  familyMhHistory: string | null;
  longTermHealthCondition: string | null;
  physicalIllness: string | null;
  currentMedications: string | null;
  mhTeamClinician: string | null;
  socialServicesCoordinator: string | null;
  cpnInvolved: boolean;
  trustInvolvement: boolean;
  smiIndicator: boolean;
  updatedAt: string | null;
}

export type UpdateClinicalProfileRequest = Omit<ClinicalProfileDto, 'guestId' | 'updatedAt'>;

// ---- DIALOG outcome-dimensions report (reports "Outcome dimensions" chart) ----

export interface DialogOutcomesReportDto {
  guestsWithBaseline: number;
  guestsWithFollowUp: number;
  dimensions: DialogDimensionDto[];
  /** Guests in the demographic cohort the figures cover — every hub guest when unfiltered. */
  cohortGuests: number;
  /** Guests baselined in the period with no reassessment in it (the dialogAwaitingReassessment segment). */
  guestsAwaitingReassessment: number;
}

/** Averages are null when no assessments exist for that cohort. */
export interface DialogDimensionDto {
  key: string;
  label: string;
  baselineAverage: number | null;
  latestAverage: number | null;
}

// ---- Urgent cases (resolved list, CMHT contact, resolution) ----

export interface UrgentEpisodeDto {
  id: string;
  guestId: string;
  guestName: string;
  guestNumber: number;
  raisedAt: string;
  /** null until someone answers "CMHT or other NHS team notified". */
  cmhtNotified: boolean | null;
  cmhtTeam: string | null;
  resolvedAt: string | null;
  resolvedByName: string | null;
  resolutionNote: string | null;
  externalServicesInvolved: string | null;
  inpatientAdmission: boolean;
}

/** PUT urgent-cases/episodes/{id}/cmht-contact — "Called by" is taken from the login. */
export interface RecordCmhtContactRequest {
  notified: boolean;
  team?: string | null;
  contactName?: string | null;
  /** ISO date-time of the call; required when notified. */
  calledAt?: string | null;
  /** What was said. */
  notes?: string | null;
}

export interface ResolveUrgentCaseRequest {
  inpatientAdmission: boolean;
  /** "Any other external service involved" — e.g. ambulance, A&E, police. */
  externalServicesInvolved?: string | null;
  /** "Action taken to resolve" — required by the API. */
  resolutionNote: string;
  /** Older optional fields the API still accepts; the Urgent Case Record no longer asks for them. */
  pathwayAfterResolution?: GuestPathway | null;
  nextContactDate?: string | null;
  sessionFrequencyChange?: string | null;
}

// ---- Urgent Case Record ----

/** One "Urgent Case N" tab on the record screen. */
export interface UrgentEpisodeSummaryDto {
  id: string;
  episodeNumber: number;
  raisedAt: string;
  resolvedAt: string | null;
}

/** One row of the guest profile's "Urgent Case History" tab — GET /urgent-cases/{guestId}/history, newest first. */
export interface UrgentCaseHistoryRowDto {
  id: string;
  episodeNumber: number;
  raisedAt: string;
  raisedByName: string | null;
  riskFlags: string[];
  deadlineAt: string;
  isResolved: boolean;
  resolvedAt: string | null;
  resolvedByName: string | null;
  resolvedWithinWindow: boolean | null;
  /** null until the CMHT question has been answered on the record. */
  cmhtNotified: boolean | null;
  inpatientAdmission: boolean;
  /** "Action taken to resolve". */
  resolutionNote: string | null;
}

export interface UrgentCaseCmhtContactDto {
  notified: boolean;
  team: string | null;
  contactName: string | null;
  calledAt: string | null;
  notes: string | null;
  calledByName: string | null;
  recordedAt: string | null;
}

export interface UrgentCaseContactDto {
  id: string;
  occurredAt: string;
  category: CaseworkNoteCategory | null;
  isCpnContact: boolean;
  /** "Phone call", "In person", … */
  method: string;
  recordedByName: string | null;
}

export type UrgentCaseAuditKind = 'raised' | 'risk' | 'contact' | 'cmht' | 'resolved';

export interface UrgentCaseAuditEntryDto {
  kind: UrgentCaseAuditKind;
  action: string;
  staffName: string | null;
  occurredAt: string;
  detail: string | null;
}

export interface UrgentEpisodeRecordDto {
  id: string;
  guestId: string;
  guestName: string;
  guestNumber: number;
  episodeNumber: number;
  episodes: UrgentEpisodeSummaryDto[];
  responseHours: number;
  // 1. Header
  assignedCmhwName: string | null;
  pathwayAtFlag: GuestPathway | null;
  // 2. Status bar
  raisedAt: string;
  deadlineAt: string;
  isResolved: boolean;
  // 3. Flag details
  raisedByName: string | null;
  riskFlags: string[];
  urgentCaseNotes: string | null;
  // 4. Actions taken
  cmhtContact: UrgentCaseCmhtContactDto | null;
  contactsSinceFlag: UrgentCaseContactDto[];
  // 5. Resolution
  resolvedAt: string | null;
  resolvedByName: string | null;
  resolvedWithinWindow: boolean | null;
  inpatientAdmission: boolean;
  externalServicesInvolved: string | null;
  /** Only on cases resolved before the Oct 2026 record spec. */
  resolutionNote: string | null;
  // 7. System audit trail, oldest first
  auditTrail: UrgentCaseAuditEntryDto[];
}

// ---- UK GDPR: per-guest access log ----

export interface GuestAuditEntryDto {
  id: string;
  occurredAt: string;
  actorName: string;
  action: 'Read' | 'Create' | 'Update' | 'Delete' | string;
  entityName: string;
  entityId: string;
  details: string | null;
  /** Plain-English wording from the server, e.g. "Opened guest record". */
  description: string;
}

// ---- New report tabs ----

export interface PathwayAnalyticsDto {
  unallocatedGuests: number;
  pathways: PathwayAnalyticsRowDto[];
}

export interface PathwayAnalyticsRowDto {
  pathway: GuestPathway;
  totalGuests: number;
  activeGuests: number;
  urgentGuests: number;
  inactiveGuests: number;
  afaSupportCount: number;
  avgLatestDialogTotal: number | null;
}

export interface CaseloadReportRowDto {
  staffId: string;
  displayName: string;
  assignedGuests: number;
  activeGuests: number;
  urgentGuests: number;
  overdueFollowUps: number;
  /** Contacts recorded in the reporting period (the dashboard's live view: the last 30 days). */
  contactsInPeriod: number;
}

export interface DataQualityReportDto {
  totalGuests: number;
  issues: DataQualityIssueDto[];
}

export interface DataQualityIssueDto {
  key: string;
  label: string;
  count: number;
}

export interface ContactsBreakdownReportDto {
  from: string;
  to: string;
  totalContacts: number;
  byType: BreakdownSliceDto[];
  byOutcome: BreakdownSliceDto[];
}

export interface DialogTrendPointDto {
  year: number;
  month: number;
  averageTotal: number;
  assessments: number;
}

export interface ExportHistoryItemDto {
  id: string;
  exportedAt: string;
  exportedByName: string;
  exportType: string;
  fromDate: string;
  toDate: string;
}

// ---- "Guest Seen" dashboard card ----

export type GuestsSeenPeriod = 'Today' | 'Week' | 'Month' | 'Custom';

export interface GuestsSeenDto {
  period: GuestsSeenPeriod;
  from: string;
  to: string;
  distinctGuestsSeen: number;
  totalContacts: number;
  series: GuestsSeenPointDto[];
}

export interface GuestsSeenPointDto {
  date: string;
  guestsSeen: number;
}

// ---- Pathway allocation (register flow step 3) ----

export interface AllocateGuestRequest {
  pathway: GuestPathway;
  afaSupportNeeded: boolean;
  assignedCmhwId?: string | null;
}

// ---- Document management ----

export type DocumentStatus = 'Draft' | 'Active' | 'Archived';

export type DocumentStorageProvider = 'Local' | 'AwsS3' | 'S3Compatible' | 'AzureBlob' | 'GoogleCloudStorage';

export interface DocumentListItemDto {
  id: string;
  guestId: string | null;
  /** Set when the file was attached to a casework note. */
  caseworkNoteId: string | null;
  guestName: string | null;
  guestNumber: number | null;
  title: string;
  category: string;
  tags: string | null;
  status: DocumentStatus;
  currentVersionNumber: number;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  updatedAt: string;
  createdByName: string;
  retainUntil: string | null;
  /** Set while the document is checked out (locked for editing) by that staff member. */
  checkedOutByName: string | null;
  isDeleted: boolean;
  deletedAt: string | null;
  deletedByName: string | null;
}

export interface DocumentVersionDto {
  id: string;
  versionNumber: number;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  /** SHA-256 recorded at upload; the download response echoes it in X-Document-Sha256. */
  sha256: string;
  changeNote: string | null;
  uploadedByName: string;
  uploadedAt: string;
  storageProvider: DocumentStorageProvider;
  isCurrent: boolean;
}

export interface DocumentDetailDto {
  id: string;
  guestId: string | null;
  guestName: string | null;
  guestNumber: number | null;
  title: string;
  description: string | null;
  category: string;
  tags: string | null;
  status: DocumentStatus;
  currentVersionNumber: number;
  retainUntil: string | null;
  checkedOutByStaffId: string | null;
  checkedOutByName: string | null;
  checkedOutAt: string | null;
  createdByName: string;
  createdAt: string;
  updatedAt: string;
  isDeleted: boolean;
  deletedAt: string | null;
  deletedByName: string | null;
  deleteReason: string | null;
  versions: DocumentVersionDto[];
}

export interface DocumentStatsDto {
  totalDocuments: number;
  activeDocuments: number;
  archivedDocuments: number;
  deletedDocuments: number;
  totalVersions: number;
  totalSizeBytes: number;
  activeStorageProvider: string;
  byCategory: DocumentCategoryCountDto[];
}

export interface DocumentCategoryCountDto {
  category: string;
  count: number;
  sizeBytes: number;
}

export interface UploadDocumentRequest {
  file: File;
  title: string;
  category: string;
  guestId?: string | null;
  description?: string | null;
  tags?: string | null;
  /** yyyy-MM-dd; defaults from the retention setting when omitted. */
  retainUntil?: string | null;
  /** Attach to a draft casework note (the note's guest becomes the document's guest). */
  caseworkNoteId?: string | null;
}

export interface UpdateDocumentRequest {
  title: string;
  description?: string | null;
  category: string;
  tags?: string | null;
  status: DocumentStatus;
  retainUntil?: string | null;
}

// ---- Settings ----

export type SettingKind = 'Text' | 'Number' | 'Boolean' | 'Select' | 'Secret' | 'MultilineText';

export interface SettingOption {
  value: string;
  label: string;
}

export interface SettingFieldDto {
  key: string;
  section: string;
  label: string;
  description: string | null;
  kind: SettingKind;
  /** Null for secrets — they are never sent to the browser; use hasValue instead. */
  value: string | null;
  default: string | null;
  isSecret: boolean;
  hasValue: boolean;
  options: SettingOption[] | null;
  /** Show this field only when the field named here holds one of visibleWhenValues. */
  visibleWhenKey: string | null;
  visibleWhenValues: string[] | null;
}

export interface SettingsSectionDto {
  section: string;
  fields: SettingFieldDto[];
}

export interface StorageTestResultDto {
  success: boolean;
  message: string;
}

/** Non-secret settings the SPA reads at startup, keyed by setting key. */
export type PublicSettings = Record<string, string | null>;

// ---- Lookups ----

export interface LookupItemDto {
  id: string;
  category: string;
  code: string;
  label: string;
  sortOrder: number;
  isActive: boolean;
  /** Built-in options can be relabelled or deactivated, never deleted. */
  isSystem: boolean;
}

export interface CreateLookupRequest {
  category: string;
  code: string;
  label: string;
  sortOrder: number;
}

export interface UpdateLookupRequest {
  label: string;
  sortOrder: number;
  isActive: boolean;
}

// ---- Email templates ----

export interface EmailTemplateDto {
  key: string;
  name: string;
  description: string;
  subject: string;
  htmlBody: string;
  textBody: string | null;
  /** Disabled templates are skipped by their trigger; the underlying action still succeeds. */
  isEnabled: boolean;
  updatedAt: string;
  /** Placeholder names usable as {{token}} in the subject and body. */
  tokens: string[];
}

export interface UpdateEmailTemplateRequest {
  subject: string;
  htmlBody: string;
  textBody?: string | null;
  isEnabled: boolean;
}

export interface EmailPreviewDto {
  subject: string;
  htmlBody: string;
  textBody: string;
}

export interface EmailTestResultDto {
  success: boolean;
  message: string;
}

// ---- Custom fields ----

/** Forms that accept admin-defined extra fields (clinical instruments are deliberately excluded). */
export type CustomFieldEntityType = 'Guest' | 'Document' | 'Contact' | 'FollowUp' | 'GuestAction';

export type CustomFieldType = 'Text' | 'MultilineText' | 'Number' | 'Date' | 'Boolean' | 'Select' | 'MultiSelect';

export interface CustomFieldDefinitionDto {
  id: string;
  entityType: CustomFieldEntityType;
  /** Stable slug; assigned on creation and never edited. */
  key: string;
  label: string;
  fieldType: CustomFieldType;
  options: string[];
  helpText: string | null;
  isRequired: boolean;
  sortOrder: number;
  isActive: boolean;
  /** Records already holding a value — a field with answers can only be deactivated, not deleted. */
  valueCount: number;
}

/** A definition plus this record's answer, ready to render one control. */
export interface CustomFieldValueDto {
  definitionId: string;
  key: string;
  label: string;
  fieldType: CustomFieldType;
  options: string[];
  helpText: string | null;
  isRequired: boolean;
  sortOrder: number;
  text: string | null;
  number: number | null;
  date: string | null;
  boolean: boolean | null;
}

/** MultiSelect selections travel newline-separated in `text`. */
export interface CustomFieldEntry {
  definitionId: string;
  text?: string | null;
  number?: number | null;
  date?: string | null;
  boolean?: boolean | null;
}

export interface CreateCustomFieldRequest {
  entityType: CustomFieldEntityType;
  label: string;
  fieldType: CustomFieldType;
  options?: string[] | null;
  helpText?: string | null;
  isRequired: boolean;
}

export interface UpdateCustomFieldRequest {
  label: string;
  fieldType: CustomFieldType;
  options?: string[] | null;
  helpText?: string | null;
  isRequired: boolean;
  sortOrder: number;
  isActive: boolean;
}

export interface DeleteCustomFieldResult {
  /** False when the field was deactivated instead because it already holds answers. */
  deleted: boolean;
  message: string;
}

// ---- Caseload allocation history (spec §4.4) ----

export interface CaseloadAssignmentDto {
  id: string;
  fromStaffName: string | null;
  toStaffName: string | null;
  reason: string | null;
  recordedByName: string;
  recordedAt: string;
}

export interface ReassignGuestRequest {
  assignedCmhwId?: string | null;
  reason?: string | null;
}

// ---- Legacy data migration (spec §7) ----

export interface ImportRowError {
  rowNumber: number;
  column: string;
  message: string;
}

export interface ImportResultDto {
  dryRun: boolean;
  rowsRead: number;
  guestsCreated: number;
  guestsUpdated: number;
  notesCreated: number;
  dialogAssessmentsCreated: number;
  errors: ImportRowError[];
  succeeded: boolean;
}

/** Result of a contacts import (interim record): one submitted casework note + contact per row. */
export interface ImportContactsResultDto {
  dryRun: boolean;
  rowsRead: number;
  contactsCreated: number;
  /** Separate AFA contacts filed by Casework rows that gave an AFA advice type. */
  afaContactsCreated: number;
  /** Rows already on the guest's record (a re-run), or repeated within the file. */
  contactsSkipped: number;
  /** Rows recording an immediate risk. Imported contacts do not open urgent cases. */
  immediateRiskContacts: number;
  errors: ImportRowError[];
  succeeded: boolean;
}

// ---- Guest Report "Additional filters" ----

/** Age bands offered by the Guest Report filter drawer; mapped to ageMin/ageMax on the query. */
export const AGE_BANDS = [
  { label: 'Under 18', ageMin: undefined, ageMax: 17 },
  { label: '18–24', ageMin: 18, ageMax: 24 },
  { label: '25–34', ageMin: 25, ageMax: 34 },
  { label: '35–44', ageMin: 35, ageMax: 44 },
  { label: '45–54', ageMin: 45, ageMax: 54 },
  { label: '55–64', ageMin: 55, ageMax: 64 },
  { label: '65 and over', ageMin: 65, ageMax: undefined },
] as const;

export type AgeBandLabel = (typeof AGE_BANDS)[number]['label'];

// ---- Care plan (guest workspace tab) ----

export type CarePlanStatus = 'Active' | 'Completed' | 'Superseded';
export type CarePlanGoalStatus = 'NotStarted' | 'InProgress' | 'Achieved' | 'Discontinued';
/** "Has a referral to NHS services been made or discussed?" */
export type CarePlanNhsReferral = 'NotAppropriate' | 'Discussed' | 'Made' | 'Declined';

export interface CarePlanGoalDto {
  id: string;
  description: string;
  status: CarePlanGoalStatus;
  targetDate: string | null;
  progressNote: string | null;
  sortOrder: number;
}

export interface CarePlanDto {
  id: string;
  guestId: string;
  status: CarePlanStatus;
  /** "What does the guest want to work on?" — in the guest's own words. */
  guestVoice: string | null;
  /** "What support will we provide?" */
  supportArrangements: string | null;
  /** "What will the guest do between sessions?" */
  betweenSessions: string | null;
  /** Referrals made or planned, internal or external. */
  referrals: string | null;
  /** "Any other notes for the record" (older plans' summary lives here). */
  otherNotes: string | null;
  nextContactOn: string | null;
  cpnInvolvementRequired: boolean | null;
  nhsReferral: CarePlanNhsReferral | null;
  startedOn: string;
  /** The MDT (pathway) review date. */
  reviewDueOn: string | null;
  closedOn: string | null;
  isReviewOverdue: boolean;
  createdByName: string;
  createdAt: string;
  updatedAt: string;
  goals: CarePlanGoalDto[];
}

/** The active plan plus closed ones as history; `current` is null before a plan exists. */
export interface GuestCarePlansDto {
  current: CarePlanDto | null;
  history: CarePlanDto[];
}

/** Omit `id` for a new goal; goals left out of the list are removed. */
export interface CarePlanGoalInput {
  id?: string | null;
  description: string;
  status: CarePlanGoalStatus;
  targetDate?: string | null;
  progressNote?: string | null;
}

export interface SaveCarePlanRequest {
  guestVoice: string | null;
  supportArrangements: string | null;
  betweenSessions?: string | null;
  referrals?: string | null;
  otherNotes?: string | null;
  nextContactOn: string | null;
  reviewDueOn: string | null;
  cpnInvolvementRequired: boolean | null;
  nhsReferral: CarePlanNhsReferral | null;
  goals: CarePlanGoalInput[];
}

// ---- Dashboard demographics + data quality cards ----

export interface DemographicSliceDto {
  label: string;
  count: number;
  percentage: number;
}

export interface GuestDemographicsBreakdownDto {
  ethnicity: DemographicSliceDto[];
  ageGroups: DemographicSliceDto[];
  gender: DemographicSliceDto[];
  countryOfOrigin: DemographicSliceDto[];
}

export interface DataQualityIssueTileDto {
  key: string;
  label: string;
  count: number;
}

// ---- Hub-wide contact history (GET /contacts) ----

/** One row of the Contact History screen — a contact logged against any guest in the hub. */
export interface ContactHistoryRowDto {
  id: string;
  guestId: string;
  guestNumber: number;
  guestName: string;
  guestStatus: GuestStatus;
  type: string;
  outcome: string;
  occurredAt: string;
  notes: string | null;
  createdByStaffId: string;
  createdByName: string;
  assignedCmhwName: string | null;
}

/** One row of the Contact History screen (Desktop 89): a guest and their contact counts by type. */
export interface ContactsByGuestRowDto {
  guestId: string;
  guestNumber: number;
  guestName: string;
  guestStatus: GuestStatus;
  pathway: GuestPathway | null;
  assignedCmhwName: string | null;
  totalContacts: number;
  caseworkCount: number;
  activityCount: number;
  hospitalityCount: number;
  afaCount: number;
  /** CPN work is counted apart from the contact types above: sessions, plus the Part 1 assessment. */
  cpnSessionCount: number;
  cpnAssessmentCount: number;
  lastContactAt: string | null;
}

/**
 * The Contact History screen's stat tiles, over the same caseload scope as the list. The CPN
 * figures feed their own section — they are never part of `afaAndHospitality`.
 */
export interface ContactHistorySummaryDto {
  totalContacts: number;
  casework: number;
  activity: number;
  afaAndHospitality: number;
  afa: number;
  hospitality: number;
  cpnSessions: number;
  cpnAssessments: number;
  /** Distinct guests with a CPN session or initial assessment in the period. */
  cpnGuests: number;
  guestsWithContacts: number;
}

/**
 * One contact behind a Contact History tile (GET /contacts/list). `id` is the row's own record —
 * the casework note, the CPN assessment, or (in the "Total contacts" list) the contact.
 */
export interface ContactListRowDto {
  id: string;
  guestId: string;
  guestNumber: number;
  guestName: string;
  /** "Casework", "Activity", "Hospitality", "AFA", "Meeting", "Daily Log", "CPN session", "CPN initial assessment" or "Contact". */
  type: string;
  /** Activity attended / occasion, AFA advice given, or "Session N" for a CPN session. */
  detail: string | null;
  contactMethod: ContactType;
  occurredAt: string;
  loggedByName: string;
  assignedCmhwName: string | null;
}

// ---- MDT queue (Hub Manager) and CPN record ----

export type MdtQueueKind = 'CpnReferral' | 'InitialReview' | 'DiscussionRequest';
export type MdtQueueStatus = 'Pending' | 'Confirmed' | 'Declined' | 'Discussed';

export interface MdtQueueItemDto {
  id: string;
  guestId: string;
  guestNumber: number;
  guestName: string;
  guestStatus: GuestStatus;
  pathway: GuestPathway | null;
  assignedCmhwName: string | null;
  kind: MdtQueueKind;
  status: MdtQueueStatus;
  reason: string;
  details: string | null;
  urgency: string | null;
  requestedByName: string;
  requestedAt: string;
  reviewedByName: string | null;
  reviewedAt: string | null;
  reviewNote: string | null;
  assignedCpnName: string | null;
  declineReason: string | null;
}

export interface MdtQueueDto {
  pending: MdtQueueItemDto[];
  reviewed: MdtQueueItemDto[];
}

export interface CpnSessionSummaryDto {
  noteId: string;
  occurredAt: string;
  contactMethod: string;
  sessionType: CpnSessionType | null;
  sessionNumber: number | null;
  authorName: string;
  riskLevel: string;
  assessment: string | null;
}

/** GET /guests/{id}/cpn-record — the workspace "CPN Record" tab. */
export interface GuestCpnRecordDto {
  referral: MdtQueueItemDto | null;
  cpnInvolved: boolean;
  assignedCpnName: string | null;
  hasInitialAssessment: boolean;
  firstCpnContactAt: string | null;
  sessions: CpnSessionSummaryDto[];
}

// ---- "CPN Activity" report ----

export interface CpnCaseloadRowDto {
  guestId: string;
  guestNumber: number;
  guestName: string;
  guestStatus: GuestStatus;
  pathway: GuestPathway | null;
  assignedCmhwName: string | null;
  cpnName: string | null;
  dateOfReferral: string | null;
  confirmedAt: string | null;
  cpnSessions: number;
  lastCpnContactAt: string | null;
  nextContactDue: string | null;
}

export interface CpnActivityReportDto {
  from: string;
  to: string;
  guestsSeenByCpn: number;
  activeCpnCaseload: number;
  newCpnReferrals: number;
  referralsConfirmedAtMdt: number;
  referralsDeclinedAtMdt: number;
  referralsPendingReview: number;
  avgDaysReferralToContact: number | null;
  cpnContactsInRange: number;
  caseload: CpnCaseloadRowDto[];
}
