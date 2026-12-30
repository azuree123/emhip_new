using Emhip.Domain.Entities;
using Emhip.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Emhip.InformImport;

/// <summary>
/// Clears the test guests before the real ones arrive. Staff accounts, roles, settings, lookups,
/// email templates, custom field definitions and hub-level documents stay.
/// </summary>
public static class GuestDataReset
{
    private static readonly HashSet<Type> Keep =
    [
        typeof(Hub), typeof(AppSetting), typeof(LookupItem), typeof(EmailTemplate), typeof(CustomFieldDefinition),
    ];

    private static readonly Dictionary<Type, string> OnlyWhere = new()
    {
        [typeof(AuditEvent)] = "GuestId IS NOT NULL",
        [typeof(Document)] = "GuestId IS NOT NULL",
        [typeof(DocumentVersion)] = "DocumentId IN (SELECT Id FROM Documents WHERE GuestId IS NOT NULL)",
        [typeof(CustomFieldValue)] = "EntityType <> 'Document'",
    };

    /// <summary>The statements, in order. A new guest table is included without anyone remembering to add it.</summary>
    public static IReadOnlyList<(string Table, string Where)> Plan(EmhipDbContext db) =>
        db.Model.GetEntityTypes()
            .Where(e => e.GetTableName() is not null && !Keep.Contains(e.ClrType)
                        && e.ClrType.Namespace?.StartsWith("Emhip.", StringComparison.Ordinal) == true
                        && e.ClrType.Namespace != "Emhip.Infrastructure.Identity")
            // Versions are found through their documents, so documents go last.
            .OrderBy(e => e.ClrType == typeof(Document))
            .Select(e => (e.GetTableName()!, OnlyWhere.GetValueOrDefault(e.ClrType, "1 = 1")))
            .Distinct()
            .ToList();

    public static async Task RunAsync(EmhipDbContext db, Action<string> log, CancellationToken cancellationToken = default)
    {
        var plan = Plan(db);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var (table, _) in plan)
            await db.Database.ExecuteSqlRawAsync($"ALTER TABLE [{table}] NOCHECK CONSTRAINT ALL", cancellationToken);
        foreach (var (table, where) in plan)
        {
            var rows = await db.Database.ExecuteSqlRawAsync($"DELETE FROM [{table}] WHERE {where}", cancellationToken);
            if (rows > 0) log($"  cleared {rows:N0} from {table}");
        }
        foreach (var (table, _) in plan)
            await db.Database.ExecuteSqlRawAsync($"ALTER TABLE [{table}] WITH CHECK CHECK CONSTRAINT ALL", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
