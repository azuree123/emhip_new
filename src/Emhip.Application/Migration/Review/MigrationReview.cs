using System.Text;
using Emhip.Application.Abstractions;
using Emhip.Application.Documents;
using Emhip.Domain.Entities;
using Emhip.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Emhip.Application.Migration.Review;

public sealed record ReviewGuestDto(
    Guid Id, int GuestNumber, string Name, DateOnly? DateOfBirth, string? Phone, string? PostCode, GuestStatus Status,
    DateTimeOffset RegisteredAt, DateTimeOffset? LastActivityAt, int Contacts);

/// <summary><c>Guests</c>: the possible duplicates, or the guest whose name matches an unlinked record.</summary>
public sealed record MigrationReviewItemDto(
    Guid Id, MigrationReviewKind Kind, MigrationReviewStatus Status, string Title, string? Reference, string? Detail,
    DateTimeOffset? RecordedAt, DateTimeOffset? ResolvedAt, Guid? ResolvedGuestId, IReadOnlyList<ReviewGuestDto> Guests);

public sealed record GetMigrationReviewQuery : IRequest<IReadOnlyList<MigrationReviewItemDto>>;

public sealed class GetMigrationReviewQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<GetMigrationReviewQuery, IReadOnlyList<MigrationReviewItemDto>>
{
    public async Task<IReadOnlyList<MigrationReviewItemDto>> Handle(GetMigrationReviewQuery request, CancellationToken cancellationToken)
    {
        var items = await db.MigrationReviewItems.AsNoTracking().Where(i => i.HubId == currentUser.HubId).ToListAsync(cancellationToken);
        var ids = items.SelectMany(i => i.GuestIdList()).Distinct().ToList();
        // A merged-away guest is filtered out here, so a finished item shows only who is left.
        var guests = await db.Guests.AsNoTracking().Where(g => g.HubId == currentUser.HubId && ids.Contains(g.Id))
            .Select(g => new ReviewGuestDto(
                g.Id, g.GuestNumber, g.FirstName + " " + g.LastName, g.DateOfBirth, g.ContactPhone, g.PostCode, g.Status,
                g.RegisteredAt, g.LastActivityAt, db.Contacts.Count(c => c.GuestId == g.Id)))
            .ToDictionaryAsync(g => g.Id, cancellationToken);

        return items
            .Select(i => new MigrationReviewItemDto(
                i.Id, i.Kind, i.Status, i.Title, i.Reference, i.Detail, i.RecordedAt, i.ResolvedAt, i.ResolvedGuestId,
                i.GuestIdList().Where(guests.ContainsKey).Select(id => guests[id]).OrderBy(g => g.RegisteredAt).ToList()))
            .OrderBy(i => i.Kind).ThenBy(i => i.Guests.Count == 0).ThenBy(i => i.Title).ThenBy(i => i.Guests.FirstOrDefault()?.Name ?? i.Reference)
            .ToList();
    }
}

/// <summary>For the menu badge, so opening the app does not read the records themselves.</summary>
public sealed record CountPendingReviewQuery : IRequest<int>;

public sealed class CountPendingReviewQueryHandler(IAppDbContext db, ICurrentUser currentUser) : IRequestHandler<CountPendingReviewQuery, int>
{
    public Task<int> Handle(CountPendingReviewQuery request, CancellationToken cancellationToken) =>
        db.MigrationReviewItems.CountAsync(i => i.HubId == currentUser.HubId && i.Status == MigrationReviewStatus.Pending, cancellationToken);
}

public sealed record MergeDuplicatesCommand(Guid ItemId, Guid KeepGuestId, IReadOnlyList<Guid> MergeGuestIds) : IRequest;

public sealed class MergeDuplicatesCommandHandler(IAppDbContext db, ICurrentUser currentUser, IGuestMerger merger)
    : IRequestHandler<MergeDuplicatesCommand>
{
    public async Task Handle(MergeDuplicatesCommand request, CancellationToken cancellationToken)
    {
        var group = (await ReviewItems.LoadAsync(db, currentUser, request.ItemId, cancellationToken)).GuestIdList();
        if (!group.Contains(request.KeepGuestId) || request.MergeGuestIds.Any(id => !group.Contains(id)))
            throw new InvalidOperationException("Only the guests listed together can be merged.");

        await merger.MergeAsync(currentUser.HubId, request.KeepGuestId, request.MergeGuestIds,
            async () => (await ReviewItems.LoadAsync(db, currentUser, request.ItemId, cancellationToken))
                .Resolve(MigrationReviewStatus.Merged, currentUser.StaffId, request.KeepGuestId),
            cancellationToken);
    }
}

/// <summary>Files the record as a text document on the chosen guest.</summary>
public sealed record AttachUnlinkedRecordCommand(Guid ItemId, Guid GuestId) : IRequest;

public sealed class AttachUnlinkedRecordCommandHandler(IAppDbContext db, ICurrentUser currentUser, ISender sender)
    : IRequestHandler<AttachUnlinkedRecordCommand>
{
    public async Task Handle(AttachUnlinkedRecordCommand request, CancellationToken cancellationToken)
    {
        var item = await ReviewItems.LoadAsync(db, currentUser, request.ItemId, cancellationToken);
        // Resolved first: the upload saves both together, and a refused upload saves neither.
        item.Resolve(MigrationReviewStatus.Attached, currentUser.StaffId, request.GuestId);

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes($"{item.Title} {item.Reference}\n\n{item.Detail}")).ToArray();
        await sender.Send(new UploadDocumentCommand(
            $"INFORM {item.Title} {item.Reference}".Trim(), "Other", $"INFORM-{item.Reference ?? "record"}.txt", "text/plain",
            new MemoryStream(bytes), bytes.Length, request.GuestId, "Attached from the INFORM review page.", "INFORM"), cancellationToken);
    }
}

/// <summary>"Keep separate", "Leave out", or null to put a decision back.</summary>
public sealed record SetReviewDecisionCommand(Guid ItemId, MigrationReviewStatus? Decision) : IRequest;

public sealed class SetReviewDecisionCommandHandler(IAppDbContext db, ICurrentUser currentUser) : IRequestHandler<SetReviewDecisionCommand>
{
    public async Task Handle(SetReviewDecisionCommand request, CancellationToken cancellationToken)
    {
        var item = await ReviewItems.LoadAsync(db, currentUser, request.ItemId, cancellationToken);
        switch (request.Decision)
        {
            case null: item.Reopen(); break;
            case MigrationReviewStatus.KeptSeparate or MigrationReviewStatus.LeftOut: item.Resolve(request.Decision.Value, currentUser.StaffId); break;
            default: throw new InvalidOperationException("Merging and attaching have their own actions.");
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

internal static class ReviewItems
{
    public static async Task<MigrationReviewItem> LoadAsync(IAppDbContext db, ICurrentUser currentUser, Guid id, CancellationToken cancellationToken) =>
        await db.MigrationReviewItems.FirstOrDefaultAsync(i => i.Id == id && i.HubId == currentUser.HubId, cancellationToken)
        ?? throw new KeyNotFoundException("This review item no longer exists.");
}
