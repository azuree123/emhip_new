using System.Globalization;
using Emhip.Application.Abstractions;
using Emhip.Application.Guests.Casework;
using Emhip.Domain.Entities;
using Emhip.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Emhip.Application.Migration;

public sealed record ImportContactsResultDto(
    bool DryRun,
    int RowsRead,
    int ContactsCreated,
    int AfaContactsCreated,
    int ContactsSkipped,
    int ImmediateRiskContacts,
    IReadOnlyList<ImportRowError> Errors)
{
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>
/// Imports the contacts recorded on the interim record while the hub moved off InForm: one row per
/// contact, matched to a guest that already exists in EMHIP (imported from InForm, or from the
/// interim record's "New guests" sheet). Import the guests first.
///
/// Each row writes exactly what a submitted note writes from the guest's workspace: a submitted
/// casework note, its linked Contact, and the activity stamp that keeps the guest Active. A
/// Casework row with an AFA advice type also files the separate AFA contact, as the New Casework
/// Note does.
///
/// Two deliberate differences from a live note, because these contacts are history:
/// <list type="bullet">
/// <item>An immediate risk is recorded on the note (risk check and level) but does <b>not</b> open
/// an urgent case or alert anyone. It happened weeks ago and was escalated outside EMHIP at the
/// time; the report counts these so the Hub Manager can check each one.</item>
/// <item>No follow-ups, actions or MDT items are created.</item>
/// </list>
///
/// Re-running is safe: a row matching a contact already on the guest's record (same date and time,
/// type, method and summary) is skipped instead of duplicated.
/// </summary>
public sealed record ImportContactsCommand(string Csv, bool DryRun) : IRequest<ImportContactsResultDto>;

/// <summary>One validated row, before it is matched to a guest.</summary>
public sealed record ParsedContactRow(
    int RowNumber,
    string? GuestRef,
    string? FirstName,
    string? LastName,
    DateOnly? DateOfBirth,
    DateTimeOffset OccurredAt,
    CaseworkNoteCategory Category,
    ContactType Method,
    string? StaffMember,
    string? Activity,
    string? AfaAdviceType,
    CaseworkRiskCheck? RiskCheck,
    string? Summary,
    string? NextSteps);

/// <summary>Reads and validates one contacts row. Pure, so every rule is unit-testable.</summary>
public static class ContactImportRowParser
{
    public static readonly string[] Columns =
    [
        "guest_ref", "first_name", "last_name", "date_of_birth", "contact_date", "contact_time",
        "contact_type", "contact_method", "staff_member", "activity", "afa_advice_type", "risk_check",
        "summary", "actions_next_steps",
    ];

    /// <summary>The labels staff see on the risk check, as the interim workbook offers them.</summary>
    private static readonly Dictionary<string, CaseworkRiskCheck> RiskLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["No risk identified"] = CaseworkRiskCheck.NoneApply,
        ["None"] = CaseworkRiskCheck.NoneApply,
        ["Note a concern"] = CaseworkRiskCheck.NoteConcern,
        ["Suicidal ideation or active self-harm"] = CaseworkRiskCheck.SuicidalIdeationOrSelfHarm,
        ["Risk of harm to others"] = CaseworkRiskCheck.RiskOfHarmToOthers,
        ["Signs of psychosis — not under MH team"] = CaseworkRiskCheck.PsychosisNotUnderMhTeam,
        ["Signs of psychosis - not under MH team"] = CaseworkRiskCheck.PsychosisNotUnderMhTeam,
        ["Immediate risk of homelessness"] = CaseworkRiskCheck.ImmediateRiskOfHomelessness,
        ["No access to food"] = CaseworkRiskCheck.NoAccessToFood,
        ["Safeguarding concern"] = CaseworkRiskCheck.SafeguardingConcern,
    };

    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy"];
    private static readonly string[] TimeFormats = ["H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss", "H.mm", "HH.mm"];

    /// <summary>Contacts happened in the UK, so a typed time is UK local time.</summary>
    private static readonly TimeZoneInfo UkTime = ResolveUkTime();

    public static (ParsedContactRow? Row, List<ImportRowError> Errors) Parse(
        IReadOnlyDictionary<string, string> row, int rowNumber, DateTimeOffset now)
    {
        var errors = new List<ImportRowError>();
        void Fail(string column, string message) => errors.Add(new ImportRowError(rowNumber, column, message));

        var guestRef = Value(row, "guest_ref");
        var firstName = Value(row, "first_name");
        var lastName = Value(row, "last_name");

        DateOnly? dateOfBirth = null;
        var dobText = Value(row, "date_of_birth");
        if (dobText is not null)
        {
            if (TryParseDate(dobText, out var dob)) dateOfBirth = dob;
            else Fail("date_of_birth", $"Could not read '{dobText}' as a date.");
        }

        if (guestRef is null && (firstName is null || lastName is null || dateOfBirth is null))
        {
            Fail("guest_ref", "Give the guest_ref, or first name, last name and date of birth, so the guest can be found.");
        }

        var dateText = Value(row, "contact_date");
        DateOnly contactDate = default;
        if (dateText is null) Fail("contact_date", "Required.");
        else if (!TryParseDate(dateText, out contactDate)) Fail("contact_date", $"Could not read '{dateText}' as a date.");

        // No time given: midday, so the contact stays on its own day however a screen converts it.
        var time = new TimeOnly(12, 0);
        var timeText = Value(row, "contact_time");
        if (timeText is not null && !TimeOnly.TryParseExact(timeText, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
        {
            Fail("contact_time", $"Could not read '{timeText}' as a time. Use 24-hour time, e.g. 14:30.");
            time = new TimeOnly(12, 0);
        }

        var occurredAt = contactDate == default ? now : ToUkInstant(contactDate, time);
        if (contactDate != default && occurredAt > now.AddMinutes(5))
        {
            Fail("contact_date", "The contact date cannot be in the future.");
        }

        // Null when missing or unreadable, so the type-specific rules below stay quiet until it is fixed.
        var typeText = Value(row, "contact_type");
        CaseworkNoteCategory? category = null;
        if (typeText is null) Fail("contact_type", "Required.");
        else if (TryParseCategory(typeText, out var parsedCategory)) category = parsedCategory;
        else Fail("contact_type", $"Unknown contact type '{typeText}'. Use Casework, Activity, Hospitality, AFA or Meeting.");

        // Activity and Hospitality happen at the hub, so in person is the only sensible default.
        var methodText = Value(row, "contact_method");
        var method = ContactType.InPerson;
        if (methodText is not null)
        {
            if (!Enum.TryParse(methodText.Replace(" ", string.Empty), ignoreCase: true, out method) || !Enum.IsDefined(method))
            {
                Fail("contact_method", $"Unknown contact method '{methodText}'. Use In person, Phone call, Video call, Text message or Email.");
            }
        }
        else if (category is not (null or CaseworkNoteCategory.Activity or CaseworkNoteCategory.Hospitality))
        {
            Fail("contact_method", "Required for this contact type.");
        }

        var activity = Value(row, "activity");
        if (category == CaseworkNoteCategory.Activity && activity is null)
            Fail("activity", "Select the hub activity the guest attended.");

        var adviceType = Value(row, "afa_advice_type");
        if (category == CaseworkNoteCategory.Afa && adviceType is null)
            Fail("afa_advice_type", "Select the type of advice given.");

        var riskText = Value(row, "risk_check");
        CaseworkRiskCheck? riskCheck = null;
        if (riskText is not null)
        {
            if (RiskLabels.TryGetValue(riskText, out var parsedRisk)) riskCheck = parsedRisk;
            else Fail("risk_check", $"Unknown risk check '{riskText}'. Pick a value from the list.");
        }

        var summary = Value(row, "summary");
        var clinical = category is { } kind && CaseworkNote.IsClinicalNote(false, kind);
        if (summary is null && clinical)
            Fail("summary", "Required for Casework and Meeting contacts: it becomes the note's assessment.");
        else if (summary is null && riskCheck is not (null or CaseworkRiskCheck.NoneApply))
            Fail("summary", "Describe the risk: a contact with a risk check needs a summary.");

        var nextSteps = Value(row, "actions_next_steps");
        if (summary?.Length > 4000) Fail("summary", "Too long: keep it under 4,000 characters.");
        if (nextSteps?.Length > 4000) Fail("actions_next_steps", "Too long: keep it under 4,000 characters.");
        if (activity?.Length > 200) Fail("activity", "Too long: keep it under 200 characters.");
        if (adviceType?.Length > 200) Fail("afa_advice_type", "Too long: keep it under 200 characters.");

        if (errors.Count > 0) return (null, errors);

        return (new ParsedContactRow(
            rowNumber, guestRef, firstName, lastName, dateOfBirth, occurredAt, category!.Value, method,
            Value(row, "staff_member"), activity, adviceType, riskCheck, summary, nextSteps), errors);
    }

    public static bool TryParseCategory(string text, out CaseworkNoteCategory category)
    {
        // Daily log is a hub-level entry, not a contact with a guest, so it is not importable here.
        var ok = Enum.TryParse(text.Replace(" ", string.Empty), ignoreCase: true, out category)
            && Enum.IsDefined(category) && category != CaseworkNoteCategory.DailyLog;
        return ok;
    }

    internal static DateTimeOffset ToUkInstant(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, UkTime.GetUtcOffset(local)).ToUniversalTime();
    }

    internal static string? Value(IReadOnlyDictionary<string, string> row, string column) =>
        row.TryGetValue(column, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static bool TryParseDate(string text, out DateOnly value) =>
        DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    private static TimeZoneInfo ResolveUkTime()
    {
        foreach (var id in new[] { "Europe/London", "GMT Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        return TimeZoneInfo.Utc;
    }
}

public sealed class ImportContactsCommandHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<ImportContactsCommand, ImportContactsResultDto>
{
    private const string Provenance = "Imported from the interim record kept while moving from InForm.";

    public async Task<ImportContactsResultDto> Handle(ImportContactsCommand request, CancellationToken cancellationToken)
    {
        var errors = new List<ImportRowError>();
        var rows = CsvReader.Parse(request.Csv);

        if (rows.Count == 0)
        {
            return new ImportContactsResultDto(request.DryRun, 0, 0, 0, 0, 0,
                [new ImportRowError(0, "file", "The file is empty or has no data rows.")]);
        }

        foreach (var column in rows[0].Keys.Where(k => !ContactImportRowParser.Columns.Contains(k, StringComparer.OrdinalIgnoreCase)))
        {
            errors.Add(new ImportRowError(1, column, $"Unrecognised column '{column}' — it will be ignored."));
        }

        var now = DateTimeOffset.UtcNow;
        var parsed = new List<ParsedContactRow>();
        for (var index = 0; index < rows.Count; index++)
        {
            var (row, rowErrors) = ContactImportRowParser.Parse(rows[index], index + 2, now);
            errors.AddRange(rowErrors);
            if (row is not null) parsed.Add(row);
        }

        // ---- Match every row to a guest of this hub ----
        var refs = parsed.Where(r => r.GuestRef is not null).Select(r => r.GuestRef!).Distinct().ToList();
        var byRef = (await db.Guests
                .Where(g => g.HubId == currentUser.HubId && !g.IsDeleted && !g.IsAnonymised
                            && g.LegacyReference != null && refs.Contains(g.LegacyReference))
                .ToListAsync(cancellationToken))
            .GroupBy(g => g.LegacyReference!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var matched = new List<(ParsedContactRow Row, Guest Guest)>();
        foreach (var row in parsed)
        {
            var guest = await MatchGuestAsync(row, byRef, errors, cancellationToken);
            if (guest is not null) matched.Add((row, guest));
        }

        // ---- Skip contacts already on the record (a re-run), and repeats within the file ----
        var guestIds = matched.Select(m => m.Guest.Id).Distinct().ToList();
        var existingKeys = (await db.CaseworkNotes.AsNoTracking()
                .Where(n => guestIds.Contains(n.GuestId) && n.Status == CaseworkNoteStatus.Submitted)
                .Select(n => new { n.GuestId, n.OccurredAt, n.Category, n.ContactMethod, n.Assessment, n.AdditionalNotes })
                .ToListAsync(cancellationToken))
            .Select(n => DuplicateKey(n.GuestId, n.OccurredAt, n.Category, n.ContactMethod,
                n.Category is CaseworkNoteCategory.Casework or CaseworkNoteCategory.Meeting ? n.Assessment : n.AdditionalNotes))
            .ToHashSet();

        var created = 0;
        var afaCreated = 0;
        var skipped = 0;
        var immediateRisk = 0;

        foreach (var (row, guest) in matched)
        {
            var clinical = CaseworkNote.IsClinicalNote(false, row.Category);
            var noteText = clinical ? ClinicalAdditionalNotes(row) : ShortFormNotes(row);
            var key = DuplicateKey(guest.Id, row.OccurredAt, row.Category, row.Method, clinical ? row.Summary : noteText);
            if (!existingKeys.Add(key))
            {
                skipped++;
                continue;
            }

            if (CaseworkNote.IsImmediateRisk(row.RiskCheck)) immediateRisk++;
            created++;
            var withAfa = row.Category == CaseworkNoteCategory.Casework && row.AfaAdviceType is not null;
            if (withAfa) afaCreated++;

            if (request.DryRun) continue;

            WriteContact(row, guest, clinical, noteText, withAfa);
        }

        // Rows with problems are reported, never half-imported: the live run writes nothing unless
        // the file is clean, which is what the dry run has just told the user.
        if (!request.DryRun && errors.Count == 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        else if (!request.DryRun)
        {
            created = afaCreated = skipped = immediateRisk = 0;
        }

        // Parsing and guest matching report separately; the user fixes the file top to bottom.
        var ordered = errors.OrderBy(e => e.RowNumber).ToList();
        return new ImportContactsResultDto(request.DryRun, rows.Count, created, afaCreated, skipped, immediateRisk, ordered);
    }

    private void WriteContact(ParsedContactRow row, Guest guest, bool clinical, string? noteText, bool withAfa)
    {
        var input = new CaseworkNoteInput(
            row.Category, row.Method, row.OccurredAt,
            Situation: null, Background: null,
            Assessment: clinical ? row.Summary : null,
            Recommendation: clinical ? row.NextSteps : null,
            RiskLevel: CaseworkRiskLevel.NoRiskDetected, RiskNotes: null, IsCpnContact: false, CpnSessionType: null,
            GuestReportedChanges: null, ServiceInvolvementChanges: null, AdditionalNotes: noteText,
            NextContactDate: null, MdtDiscussionRequested: false, CpnReferralRequested: false, Actions: [],
            ActivityType: row.Category == CaseworkNoteCategory.Activity ? row.Activity : null,
            AdviceType: row.Category == CaseworkNoteCategory.Afa ? row.AfaAdviceType : null,
            RiskCheck: row.RiskCheck);

        var note = new CaseworkNote(guest.Id, currentUser.StaffId, input.Category, input.ContactMethod, input.OccurredAt);
        note.Update(
            input.Category, input.ContactMethod, input.OccurredAt,
            null, null, input.Assessment, input.Recommendation, input.RiskLevel, null, null,
            input.AdditionalNotes, null, false, false,
            riskNotes: row.RiskCheck is null or CaseworkRiskCheck.NoneApply ? null : row.Summary,
            activityType: input.ActivityType, adviceType: input.AdviceType,
            riskCheck: input.RiskCheck, afaContactMethod: withAfa ? row.Method : null);
        db.CaseworkNotes.Add(note);

        var summary = SaveCaseworkNoteCommandHandler.BuildContactSummary(input with { RiskLevel = note.RiskLevel });
        var contact = new Contact(guest.Id, row.Method, ContactOutcome.Successful, row.OccurredAt, currentUser.StaffId,
            $"{summary} — imported from the interim record");
        db.Contacts.Add(contact);
        note.Submit(contact.Id);

        if (withAfa)
        {
            var afaNote = new CaseworkNote(guest.Id, currentUser.StaffId, CaseworkNoteCategory.Afa, row.Method, row.OccurredAt);
            afaNote.Update(
                CaseworkNoteCategory.Afa, row.Method, row.OccurredAt, null, null, null, null,
                note.RiskLevel, null, null, AfaWithCaseworkNotes(row), null, false, false, adviceType: row.AfaAdviceType);
            var afaContact = new Contact(guest.Id, row.Method, ContactOutcome.Successful, row.OccurredAt, currentUser.StaffId,
                $"AFA contact — Advice given: {row.AfaAdviceType} (recorded with a casework note, imported from the interim record)");
            db.CaseworkNotes.Add(afaNote);
            db.Contacts.Add(afaContact);
            afaNote.Submit(afaContact.Id);
        }

        guest.RecordActivity(row.OccurredAt);
    }

    private async Task<Guest?> MatchGuestAsync(
        ParsedContactRow row, Dictionary<string, List<Guest>> byRef, List<ImportRowError> errors, CancellationToken cancellationToken)
    {
        if (row.GuestRef is not null)
        {
            if (!byRef.TryGetValue(row.GuestRef, out var candidates))
            {
                errors.Add(new ImportRowError(row.RowNumber, "guest_ref",
                    $"No guest in EMHIP has the reference '{row.GuestRef}'. Import the guest first, or check the reference."));
                return null;
            }

            if (candidates.Count > 1)
            {
                errors.Add(new ImportRowError(row.RowNumber, "guest_ref",
                    $"More than one guest has the reference '{row.GuestRef}'. Remove guest_ref and match on name and date of birth."));
                return null;
            }

            var guest = candidates[0];
            if (!SamePerson(row, guest))
            {
                errors.Add(new ImportRowError(row.RowNumber, "guest_ref",
                    $"'{row.GuestRef}' belongs to a guest whose name or date of birth does not match this row. Check both."));
                return null;
            }

            return guest;
        }

        var first = row.FirstName!.ToLower();
        var last = row.LastName!.ToLower();
        var matches = await db.Guests
            .Where(g => g.HubId == currentUser.HubId && !g.IsDeleted && !g.IsAnonymised
                        && g.DateOfBirth == row.DateOfBirth
                        && g.FirstName.ToLower() == first && g.LastName.ToLower() == last)
            .Take(2)
            .ToListAsync(cancellationToken);

        if (matches.Count == 1) return matches[0];

        errors.Add(new ImportRowError(row.RowNumber, "guest_ref", matches.Count == 0
            ? "No guest matches this name and date of birth. Import the guest first, or add their guest_ref."
            : "More than one guest has this name and date of birth. Add the guest_ref to say which."));
        return null;
    }

    /// <summary>Whatever identifying details the row gives must agree with the referenced guest.</summary>
    private static bool SamePerson(ParsedContactRow row, Guest guest) =>
        (row.DateOfBirth is null || row.DateOfBirth == guest.DateOfBirth)
        && (row.FirstName is null || string.Equals(row.FirstName, guest.FirstName.Trim(), StringComparison.OrdinalIgnoreCase))
        && (row.LastName is null || string.Equals(row.LastName, guest.LastName.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Casework and Meeting carry the summary as the assessment; who saw the guest goes here.</summary>
    private static string ClinicalAdditionalNotes(ParsedContactRow row) =>
        row.StaffMember is null ? Provenance : $"Seen by: {row.StaffMember}. {Provenance}";

    /// <summary>The short forms have no SBAR, so everything the row says goes in the one notes field.</summary>
    private static string ShortFormNotes(ParsedContactRow row)
    {
        var parts = new List<string>();
        if (row.Summary is not null) parts.Add(row.Summary);
        if (row.NextSteps is not null) parts.Add($"Next steps: {row.NextSteps}");
        if (row.StaffMember is not null) parts.Add($"Seen by: {row.StaffMember}.");
        parts.Add(Provenance);
        return string.Join("\n\n", parts);
    }

    /// <summary>The casework note holds the full record; its AFA contact only needs to point to it.</summary>
    private static string AfaWithCaseworkNotes(ParsedContactRow row) =>
        $"Advice given during the casework contact recorded at the same time. {ClinicalAdditionalNotes(row)}";

    private static string DuplicateKey(Guid guestId, DateTimeOffset occurredAt, CaseworkNoteCategory? category, ContactType method, string? text) =>
        $"{guestId:N}|{occurredAt.UtcTicks}|{category}|{method}|{text?.Trim()}";
}
