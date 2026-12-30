using System.Security.Cryptography;
using System.Text;
using Emhip.Domain.Common;
using Emhip.Domain.Entities;
using Emhip.Domain.Enums;
using Emhip.Infrastructure.Identity;
using Emhip.Infrastructure.Persistence;
using Emhip.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Emhip.InformImport;

/// <summary>
/// Writes an INFORM package into EMHIP, keeping original dates and authors. Every row's id is
/// derived from its INFORM id, so running the same package twice adds nothing the second time.
///
/// The DbContext must be built without the outbox and audit interceptors: history must not raise
/// alerts or emails, and one audit entry per guest replaces one per row.
/// </summary>
public sealed class InformLoader(EmhipDbContext db, Guid hubId, LocalDocumentStorage? storage, Action<string>? log = null)
{
    public const string LegacyUserName = "inform-legacy@emhip.invalid";
    private const int BatchSize = 100;

    private Guid _legacyUserId;
    private Dictionary<string, Guid> _staff = [];
    private HashSet<Guid> _existingNotes = [];
    private HashSet<Guid> _existingReview = [];

    public SortedDictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);
    public List<string> Problems { get; } = [];

    /// <summary>Builds and checks every row without a database or storage.</summary>
    public async Task CheckAsync(InformPackage package)
    {
        _legacyUserId = IdFor("user", "legacy");
        await RunBatchesAsync(package, existing: [], save: false, CancellationToken.None);
    }

    public async Task LoadAsync(InformPackage package, CancellationToken cancellationToken = default)
    {
        if (storage is null) throw new InvalidOperationException("Loading needs somewhere to put the documents.");

        await CheckAsync(package);
        if (Problems.Count > 0) return;
        Counts.Clear();

        await MapStaffAsync(package, cancellationToken);

        // A guest is created once. A later run only adds notes that were missing, for example the
        // session entries held back until the client says what "Invited" means.
        var existing = await db.Guests.IgnoreQueryFilters().AsNoTracking()
            .ToDictionaryAsync(g => g.Id, g => g.MergedIntoGuestId ?? g.Id, cancellationToken);
        _existingNotes = (await db.CaseworkNotes.AsNoTracking().Select(n => n.Id).ToListAsync(cancellationToken)).ToHashSet();
        _existingReview = (await db.MigrationReviewItems.AsNoTracking().Select(i => i.Id).ToListAsync(cancellationToken)).ToHashSet();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await RunBatchesAsync(package, existing, save: true, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task RunBatchesAsync(InformPackage package, Dictionary<Guid, Guid> existing, bool save, CancellationToken cancellationToken)
    {
        var done = 0;
        foreach (var batch in package.Guests.Chunk(BatchSize))
        {
            foreach (var source in batch)
            {
                if (existing.TryGetValue(IdFor("guest", source.Id), out var loadedAs))
                {
                    Count("guests already loaded, skipped");
                    await AddMissingNotesAsync(FollowMerges(existing, loadedAs), source, cancellationToken);
                    continue;
                }

                await AddGuestAsync(source, save, cancellationToken);
            }

            CheckLengths();
            if (save) await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
            done += batch.Length;
            if (save && done % 500 == 0) log?.Invoke($"  {done:N0} of {package.Guests.Count:N0} guests");
        }

        await AddReviewItemsAsync(package, save, cancellationToken);
    }

    /// <summary>A guest may have been merged more than once since it was loaded.</summary>
    private static Guid FollowMerges(Dictionary<Guid, Guid> existing, Guid id)
    {
        while (existing.TryGetValue(id, out var next) && next != id) id = next;
        return id;
    }

    private async Task AddMissingNotesAsync(Guid guestId, InformGuest source, CancellationToken cancellationToken)
    {
        var missing = source.Notes.Where(n => !_existingNotes.Contains(IdFor("note", n.Id))).ToList();
        if (missing.Count == 0) return;

        foreach (var note in missing) AddNote(guestId, note);
        // Set directly: recording activity through the guest would make an inactive guest active again.
        var guest = await db.Guests.IgnoreQueryFilters().SingleAsync(g => g.Id == guestId, cancellationToken);
        if (source.LastActivityAt > (guest.LastActivityAt ?? DateTimeOffset.MinValue)) Set(guest, nameof(Guest.LastActivityAt), source.LastActivityAt);
        Count("guests already loaded, notes added");
    }

    private async Task AddReviewItemsAsync(InformPackage package, bool save, CancellationToken cancellationToken)
    {
        foreach (var source in package.Review ?? [])
        {
            var id = IdFor("review", source.Id);
            if (_existingReview.Contains(id)) continue;
            var kind = Enum.Parse<MigrationReviewKind>(source.Kind);
            db.MigrationReviewItems.Add(WithId(new MigrationReviewItem(
                hubId, kind, source.Title, source.GuestIds.Select(g => IdFor("guest", g)), source.Reference, source.Detail, source.RecordedAt), id));
            Count(kind == MigrationReviewKind.Duplicate ? "review: possible duplicates" : "review: records with no client");
        }

        CheckLengths();
        if (save) await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    /// <summary>
    /// INFORM authors who have an EMHIP account (same email) keep their name on their records.
    /// Everyone else is credited to one inactive "INFORM (legacy)" account; the note text names them.
    /// </summary>
    private async Task MapStaffAsync(InformPackage package, CancellationToken cancellationToken)
    {
        var accounts = await db.Users.AsNoTracking().Where(u => u.HubId == hubId && u.Email != null)
            .Select(u => new { u.Id, u.Email }).ToListAsync(cancellationToken);
        var byEmail = accounts.GroupBy(a => a.Email!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        _staff = package.Users.Where(u => u.Email is not null && byEmail.ContainsKey(u.Email.Trim()))
            .ToDictionary(u => u.Id, u => byEmail[u.Email!.Trim()]);
        Counts["staff matched to an EMHIP account"] = _staff.Count;

        if (await db.Users.AnyAsync(u => u.Id == _legacyUserId, cancellationToken)) return;
        db.Users.Add(new ApplicationUser
        {
            Id = _legacyUserId, HubId = hubId, DisplayName = "INFORM (legacy)", IsActive = false, LockoutEnabled = true,
            LockoutEnd = DateTimeOffset.MaxValue, SecurityStamp = Guid.NewGuid().ToString(),
            UserName = LegacyUserName, NormalizedUserName = LegacyUserName.ToUpperInvariant(),
            Email = LegacyUserName, NormalizedEmail = LegacyUserName.ToUpperInvariant(),
        });
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    private Guid Staff(string? informUserId) =>
        informUserId is not null && _staff.TryGetValue(informUserId, out var id) ? id : _legacyUserId;

    private async Task AddGuestAsync(InformGuest source, bool save, CancellationToken cancellationToken)
    {
        // Only a matched keyworker is assigned: the legacy account must not own a caseload.
        Guid? keyworker = source.Keyworker is not null && _staff.TryGetValue(source.Keyworker, out var cmhw) ? cmhw : null;
        var guest = WithId(new Guest(
            hubId, source.FirstName, source.LastName, source.DateOfBirth, Staff(source.RegisteredBy), source.ConsentGiven,
            source.Gender, source.Phone, source.Email, source.Address1, source.Address2, source.PostCode, keyworker, source.ReferralSource),
            IdFor("guest", source.Id));
        guest.ClearDomainEvents();
        guest.SetLegacyReference(source.Id);
        guest.OverwriteRegisteredAt(source.RegisteredAt);
        if (source.LastActivityAt is { } activity) guest.RecordActivity(activity);
        guest.UpdateStatus(source.Active ? GuestStatus.Active : GuestStatus.OnHold);
        if (source.HeardAboutUs is not null) guest.SetHeardAboutUs(HeardAboutUsSource.Other, source.HeardAboutUs);
        Set(guest, nameof(Guest.AfaSupportNeeded), source.AfaSupport);
        // The constructor stamps "now"; an unknown consent date must stay unknown.
        Set(guest, nameof(Guest.ConsentGivenAt), source.ConsentGiven ? source.ConsentAt : null);
        db.Guests.Add(guest);
        Count("guests");

        var demographics = new GuestDemographics(guest.Id);
        demographics.Update(
            source.Ethnicity, source.Nationality, source.Language, source.Interpreter, source.Housing, null, source.Marital, null,
            source.Country, source.KinName, source.KinPhone, source.KinRelationship, null, source.GpPractice, source.NhsNumber);
        db.GuestDemographics.Add(demographics);

        db.Notes.Add(new Note(guest.Id, _legacyUserId, source.Sticky, NoteColor.Yellow, isPinned: true));
        db.AuditEvents.Add(new AuditEvent(guest.Id, _legacyUserId, AuditAction.Create, nameof(Guest), guest.Id.ToString(), "Moved from INFORM"));

        foreach (var note in source.Notes) AddNote(guest.Id, note);

        foreach (var item in source.Referrals)
        {
            var referral = WithId(new PathwayReferral(guest.Id, Enum.Parse<PathwayCategory>(item.Category), item.Detail, Staff(item.By)), IdFor("referral", item.Id));
            referral.UpdateStatus(Enum.Parse<PathwayStatus>(item.Status));
            Set(referral, nameof(PathwayReferral.ReferredAt), item.At);
            db.PathwayReferrals.Add(referral);
            Count("referrals");
        }

        var version = 0;
        foreach (var item in source.Dialogs.OrderBy(d => d.At))
        {
            var s = item.Scores;
            if (s.Length != 11 || s.Any(score => score is < 1 or > 7))
            {
                Problems.Add($"DIALOG {item.Id}: expected 11 scores from 1 to 7.");
                continue;
            }

            var dialog = WithId(new DialogAssessment(
                guest.Id, ++version, Staff(item.By), s[0], s[1], s[2], s[3], s[4], s[5], s[6], s[7], s[8], s[9], s[10]), IdFor("dialog", item.Id));
            dialog.OverwriteAssessedAt(item.At);
            db.DialogAssessments.Add(dialog);
            Count("DIALOG assessments");
        }

        foreach (var item in source.Documents) await AddDocumentAsync(guest.Id, item, save, cancellationToken);
    }

    private void AddNote(Guid guestId, InformNote source)
    {
        var category = Enum.Parse<CaseworkNoteCategory>(source.Category);
        var method = Enum.Parse<ContactType>(source.Method);
        var author = Staff(source.By);

        var kind = category switch
        {
            CaseworkNoteCategory.DailyLog => "Daily log entry",
            CaseworkNoteCategory.Activity => $"Activity contact — {source.Activity}",
            _ => $"{category} contact",
        };
        var contact = WithId(
            new Contact(guestId, method, Enum.Parse<ContactOutcome>(source.Outcome), source.OccurredAt, author, $"{kind} — moved from INFORM"),
            IdFor("contact", source.Id));
        Set(contact, nameof(Contact.CreatedAt), source.CreatedAt);
        db.Contacts.Add(contact);

        var note = WithId(new CaseworkNote(guestId, author, category, method, source.OccurredAt), IdFor("note", source.Id));
        note.Update(
            category, method, source.OccurredAt, null, null, source.Assessment, null, CaseworkRiskLevel.NoRiskDetected, null, null,
            source.Additional, null, false, false, activityType: source.Activity);
        note.Submit(contact.Id);
        Set(note, nameof(CaseworkNote.CreatedAt), source.CreatedAt);
        Set(note, nameof(CaseworkNote.UpdatedAt), source.CreatedAt);
        Set(note, nameof(CaseworkNote.SubmittedAt), source.CreatedAt);
        db.CaseworkNotes.Add(note);
        Count($"{category} notes".ToLowerInvariant());
    }

    private async Task AddDocumentAsync(Guid guestId, InformDocument source, bool save, CancellationToken cancellationToken)
    {
        if (!File.Exists(source.Path))
        {
            Problems.Add($"Document {source.Id}: file not found.");
            return;
        }

        var author = Staff(source.By);
        var document = WithId(
            new Document(hubId, source.Title, source.Category, author, guestId, source.Description, "INFORM"), IdFor("document", source.Id));
        document.RegisterVersion(1);

        // Same layout as an upload through the app: hub/document/v1/file.
        var safeName = new string(source.FileName.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '-').ToArray());
        var key = $"{hubId:N}/{document.Id:N}/v1/{safeName}";
        var sha256 = string.Empty;
        if (save)
        {
            await using var content = File.OpenRead(source.Path);
            sha256 = Convert.ToHexString(await SHA256.HashDataAsync(content, cancellationToken)).ToLowerInvariant();
            content.Position = 0;
            await storage!.SaveAsync(content, key, source.ContentType, cancellationToken);
        }

        var version = WithId(new DocumentVersion(
            document.Id, 1, safeName, source.ContentType, new FileInfo(source.Path).Length, DocumentStorageProvider.Local, key, sha256,
            author, "Moved from INFORM"), IdFor("version", source.Id));

        // The retention date is already set from today, so the original upload date cannot shorten it.
        if (source.CreatedAt is { } createdAt)
        {
            Set(document, nameof(Document.CreatedAt), createdAt);
            Set(document, nameof(Document.UpdatedAt), createdAt);
            Set(version, nameof(DocumentVersion.UploadedAt), createdAt);
        }

        db.Documents.Add(document);
        db.DocumentVersions.Add(version);
        Count("documents");
    }

    /// <summary>Checks every pending text against its column, so a long value is reported by name instead of failing the save.</summary>
    private void CheckLengths()
    {
        foreach (var entry in db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added))
        {
            foreach (var property in entry.Properties)
            {
                if (property.CurrentValue is string value && property.Metadata.GetMaxLength() is { } max && value.Length > max)
                    Problems.Add($"{entry.Metadata.ClrType.Name}.{property.Metadata.Name} is {value.Length} characters; the limit is {max}.");
                else if (property.CurrentValue is null && !property.Metadata.IsNullable)
                    Problems.Add($"{entry.Metadata.ClrType.Name}.{property.Metadata.Name} is empty but required.");
            }
        }
    }

    private void Count(string what) => Counts[what] = Counts.GetValueOrDefault(what) + 1;

    /// <summary>The same INFORM record always gets the same EMHIP id.</summary>
    public static Guid IdFor(string kind, string informId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"inform|{kind}|{informId}")).AsSpan(0, 16));

    private static T WithId<T>(T entity, Guid id) where T : Entity
    {
        Set(entity, nameof(Entity.Id), id);
        return entity;
    }

    /// <summary>Historic values have no public setter: the app itself must never backdate a record.</summary>
    private static void Set(object entity, string property, object? value)
    {
        var info = entity.GetType().GetProperty(property)!;
        info.DeclaringType!.GetProperty(property)!.SetValue(entity, value);
    }
}
