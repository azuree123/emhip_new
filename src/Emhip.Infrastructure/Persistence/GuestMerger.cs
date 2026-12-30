using System.Reflection;
using Emhip.Application.Abstractions;
using Emhip.Domain.Entities;
using Emhip.Domain.Enums;
using Emhip.Infrastructure.ReadModels;
using Microsoft.EntityFrameworkCore;

namespace Emhip.Infrastructure.Persistence;

/// <summary>
/// Finds the tables to move from the model itself, so a guest table added later is merged too.
/// The access log stays with the guest it was written about, and read models rebuild themselves.
/// </summary>
public sealed class GuestMerger(EmhipDbContext db) : IGuestMerger
{
    private static readonly HashSet<Type> NotMoved = [typeof(AuditEvent), typeof(UrgentCaseReadModel), typeof(GuestDemographics)];

    /// <summary>One per guest: moved when the kept guest has none, refused when both have one.</summary>
    private static readonly Dictionary<Type, string> OnePerGuest = new()
    {
        [typeof(InitialConversationRecord)] = "an initial conversation",
        [typeof(GuestClinicalProfile)] = "clinical details",
        [typeof(CpnInitialAssessment)] = "a CPN initial assessment",
    };

    private static readonly MethodInfo LoadMethod =
        typeof(GuestMerger).GetMethod(nameof(LoadAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    public Task MergeAsync(Guid hubId, Guid keepGuestId, IReadOnlyCollection<Guid> duplicateIds, Func<Task> inSameTransaction,
        CancellationToken cancellationToken = default) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await MergeCoreAsync(hubId, keepGuestId, duplicateIds.Distinct().ToList(), cancellationToken);
            await inSameTransaction();
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });

    private async Task MergeCoreAsync(Guid hubId, Guid keepId, List<Guid> duplicateIds, CancellationToken cancellationToken)
    {
        if (duplicateIds.Count == 0 || duplicateIds.Contains(keepId))
            throw new InvalidOperationException("Choose one record to keep and at least one other to merge into it.");

        var guests = await db.Guests.Where(g => g.HubId == hubId && (g.Id == keepId || duplicateIds.Contains(g.Id))).ToListAsync(cancellationToken);
        if (guests.Count != duplicateIds.Count + 1) throw new KeyNotFoundException("One of these guests no longer exists.");
        var keep = guests.Single(g => g.Id == keepId);
        var duplicates = guests.Where(g => g.Id != keepId).ToList();

        // The urgent queue is keyed by guest and runs a clock: moving an open case under it is not safe.
        if (duplicates.Any(d => d.IsUrgent))
            throw new InvalidOperationException("One of the records being merged has an open urgent case. Keep that record, or resolve the case first.");

        var all = duplicateIds.Append(keepId).ToList();
        var versioned = new List<object>();
        foreach (var type in db.Model.GetEntityTypes()
                     .Where(e => e.FindProperty("GuestId") is not null && !e.IsOwned() && !NotMoved.Contains(e.ClrType)).Select(e => e.ClrType))
        {
            var rows = await (Task<List<object>>)LoadMethod.MakeGenericMethod(type).Invoke(this, [all, cancellationToken])!;
            if (OnePerGuest.TryGetValue(type, out var what) && rows.Count > 1)
                throw new InvalidOperationException($"More than one of these records has {what}, so they cannot be merged automatically. Please contact support.");

            foreach (var row in rows) db.Entry(row).Property("GuestId").CurrentValue = keepId;
            if (type == typeof(DialogAssessment) || type == typeof(RiskAssessment)) versioned.AddRange(rows);
        }

        await MergeDemographicsAsync(keepId, duplicateIds, cancellationToken);
        await MoveCustomFieldsAsync(keepId, duplicateIds, cancellationToken);

        foreach (var duplicate in duplicates)
        {
            keep.Absorb(duplicate);
            duplicate.MarkMergedInto(keepId);
        }

        // Versions run 1, 2, 3 by date, version 1 being the baseline. Numbered in two steps because
        // (guest, version) is unique and the old numbers overlap.
        foreach (var group in versioned.GroupBy(r => r.GetType()))
        {
            var ordered = group.OrderBy(r => db.Entry(r).Property("AssessedAt").CurrentValue).ToList();
            for (var i = 0; i < ordered.Count; i++) db.Entry(ordered[i]).Property("Version").CurrentValue = 10_000 + i + 1;
        }
        await db.SaveChangesAsync(cancellationToken);
        foreach (var row in versioned)
            db.Entry(row).Property("Version").CurrentValue = (int)db.Entry(row).Property("Version").CurrentValue! - 10_000;
    }

    private async Task<List<object>> LoadAsync<T>(List<Guid> guestIds, CancellationToken cancellationToken) where T : class =>
        (await db.Set<T>().IgnoreQueryFilters().Where(e => EF.Property<Guid?>(e, "GuestId") != null && guestIds.Contains(EF.Property<Guid?>(e, "GuestId")!.Value))
            .ToListAsync(cancellationToken)).Cast<object>().ToList();

    /// <summary>The kept guest's answers win; blanks are filled from the duplicates.</summary>
    private async Task MergeDemographicsAsync(Guid keepId, List<Guid> duplicateIds, CancellationToken cancellationToken)
    {
        var rows = await db.GuestDemographics.Where(d => d.GuestId == keepId || duplicateIds.Contains(d.GuestId)).ToListAsync(cancellationToken);
        var keep = rows.SingleOrDefault(d => d.GuestId == keepId);
        if (keep is null)
        {
            keep = new GuestDemographics(keepId);
            db.GuestDemographics.Add(keep);
        }

        foreach (var other in rows.Where(d => d.GuestId != keepId))
        {
            foreach (var property in db.Entry(keep).Properties.Where(p => p.Metadata.ClrType == typeof(string)))
            {
                if (string.IsNullOrWhiteSpace(property.CurrentValue as string))
                    property.CurrentValue = db.Entry(other).Property(property.Metadata.Name).CurrentValue;
            }

            if (other.InterpreterNeeded) db.Entry(keep).Property(nameof(GuestDemographics.InterpreterNeeded)).CurrentValue = true;
        }
    }

    private async Task MoveCustomFieldsAsync(Guid keepId, List<Guid> duplicateIds, CancellationToken cancellationToken)
    {
        var values = await db.CustomFieldValues
            .Where(v => v.EntityType == CustomFieldEntityType.Guest && (v.EntityId == keepId || duplicateIds.Contains(v.EntityId)))
            .ToListAsync(cancellationToken);
        var answered = values.Where(v => v.EntityId == keepId).Select(v => v.DefinitionId).ToHashSet();
        foreach (var value in values.Where(v => v.EntityId != keepId && answered.Add(v.DefinitionId)))
            db.Entry(value).Property(nameof(CustomFieldValue.EntityId)).CurrentValue = keepId;
    }
}
