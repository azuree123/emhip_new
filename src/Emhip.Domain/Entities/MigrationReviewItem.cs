using Emhip.Domain.Common;
using Emhip.Domain.Enums;

namespace Emhip.Domain.Entities;

/// <summary>
/// Something the INFORM move could not settle by itself: a possible duplicate, or a record that
/// names no client. Staff decide on the INFORM review page; the decision is kept with who made it.
/// </summary>
public class MigrationReviewItem : Entity
{
    public Guid HubId { get; private set; }
    public MigrationReviewKind Kind { get; private set; }
    public MigrationReviewStatus Status { get; private set; }

    /// <summary>"Web referral form", "Safeguarding alert", … or "Possible duplicate".</summary>
    public string Title { get; private set; } = default!;
    /// <summary>The INFORM reference of an unlinked record.</summary>
    public string? Reference { get; private set; }
    /// <summary>Everything the unlinked record says, as text.</summary>
    public string? Detail { get; private set; }
    public DateTimeOffset? RecordedAt { get; private set; }

    /// <summary>The guests of a possible duplicate, or the one name match of an unlinked record; comma-separated.</summary>
    public string? GuestIds { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }
    public Guid? ResolvedByStaffId { get; private set; }
    /// <summary>The guest kept after a merge, or the one the record was attached to.</summary>
    public Guid? ResolvedGuestId { get; private set; }

    private MigrationReviewItem() { }

    public MigrationReviewItem(
        Guid hubId, MigrationReviewKind kind, string title, IEnumerable<Guid> guestIds,
        string? reference = null, string? detail = null, DateTimeOffset? recordedAt = null)
    {
        HubId = hubId;
        Kind = kind;
        Title = title;
        GuestIds = string.Join(',', guestIds) is { Length: > 0 } ids ? ids : null;
        Reference = reference;
        Detail = detail;
        RecordedAt = recordedAt;
    }

    public IReadOnlyList<Guid> GuestIdList() =>
        GuestIds?.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList() ?? [];

    public void Resolve(MigrationReviewStatus status, Guid staffId, Guid? guestId = null)
    {
        if (Status != MigrationReviewStatus.Pending) throw new InvalidOperationException("Someone has already dealt with this item.");
        var allowed = Kind == MigrationReviewKind.Duplicate
            ? status is MigrationReviewStatus.Merged or MigrationReviewStatus.KeptSeparate
            : status is MigrationReviewStatus.Attached or MigrationReviewStatus.LeftOut;
        if (!allowed) throw new InvalidOperationException("That is not a choice for this kind of item.");

        Status = status;
        ResolvedAt = DateTimeOffset.UtcNow;
        ResolvedByStaffId = staffId;
        ResolvedGuestId = guestId;
    }

    /// <summary>"Keep separate" and "Leave out" changed nothing, so they can be reconsidered.</summary>
    public void Reopen()
    {
        if (Status is not (MigrationReviewStatus.KeptSeparate or MigrationReviewStatus.LeftOut))
            throw new InvalidOperationException("Only “Keep separate” and “Leave out” can be undone.");
        Status = MigrationReviewStatus.Pending;
        ResolvedAt = null;
        ResolvedByStaffId = null;
    }
}
