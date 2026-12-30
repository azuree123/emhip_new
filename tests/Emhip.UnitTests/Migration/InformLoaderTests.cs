using System.Text.Json;
using Emhip.Domain.Entities;
using Emhip.Domain.Enums;
using Emhip.InformImport;
using Emhip.Infrastructure.Identity;
using Emhip.Infrastructure.Persistence;
using Emhip.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Emhip.UnitTests.Migration;

public sealed class InformLoaderTests : IDisposable
{
    private static readonly Guid HubId = Guid.NewGuid();
    private static readonly DateTimeOffset Then = new(2024, 3, 5, 10, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("inform-loader").FullName;
    private readonly DbContextOptions<EmhipDbContext> _options = new DbContextOptionsBuilder<EmhipDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private InformGuest Guest(string id, bool active = true, string? note = "Talked about housing.")
    {
        var file = Path.Combine(_folder, "source.pdf");
        File.WriteAllText(file, "history");
        return new InformGuest(
            id, [], "Test", "Guest", null, null, null, null, null, null, null, false, null, Then, "U1", Then.AddDays(1), active, "U1", true,
            "Self-referral", "A friend", null, null, null, false, null, null, null, null, null, null, null, null, "Moved from INFORM.",
            [new InformNote($"{id}-n1", "U1", Then, "Casework", "PhoneCall", Then, "Successful", null, note, "INFORM ref A-1"),
             new InformNote($"{id}-n2", "U2", Then, "Activity", "InPerson", Then, "Successful", "Chair Yoga", null, null)],
            [new InformReferral($"{id}-r", "U2", "HousingAdvice", "Referred to: AFA", "InProgress", Then)],
            [new InformDialog($"{id}-d", "U1", Then, [1, 2, 3, 4, 5, 6, 7, 1, 2, 3, 4])],
            [new InformDocument($"{id}-f", "INFORM history", "Report", "INFORM history.pdf", "application/pdf", file, null, null, "Read-only")]);
    }

    private static InformPackage Package(params InformGuest[] guests) =>
        new(Then, "utf-8", "hold", [new("U1", "Current Worker", "WORKER@emhip.test"), new("U2", "Past Worker", "gone@emhip.test")], [.. guests]);

    private async Task<InformLoader> LoadAsync(InformPackage package)
    {
        await using var db = new EmhipDbContext(_options);
        var loader = new InformLoader(db, HubId, new LocalDocumentStorage(Path.Combine(_folder, "store")));
        await loader.LoadAsync(package);
        return loader;
    }

    [Fact]
    public async Task Keeps_original_dates_authors_and_gaps()
    {
        var worker = Guid.NewGuid();
        await using (var seed = new EmhipDbContext(_options))
        {
            seed.Users.Add(new ApplicationUser { Id = worker, HubId = HubId, DisplayName = "Current Worker", UserName = "w", Email = "worker@emhip.test" });
            await seed.SaveChangesAsync();
        }

        Assert.Empty((await LoadAsync(Package(Guest("G1"), Guest("G2", active: false)))).Problems);

        await using var db = new EmhipDbContext(_options);
        var guest = await db.Guests.SingleAsync(g => g.LegacyReference == "G1");
        Assert.Null(guest.DateOfBirth);
        Assert.False(guest.ConsentGiven);
        Assert.Null(guest.ConsentGivenAt);
        Assert.Equal(Then, guest.RegisteredAt);
        Assert.Equal(GuestStatus.Active, guest.Status);
        Assert.Equal(worker, guest.AssignedCmhwId);
        Assert.True(guest.AfaSupportNeeded);
        // Recording past activity must not wake up an inactive guest.
        Assert.Equal(GuestStatus.OnHold, (await db.Guests.SingleAsync(g => g.LegacyReference == "G2")).Status);

        var legacy = await db.Users.SingleAsync(u => u.UserName == InformLoader.LegacyUserName);
        Assert.False(legacy.IsActive);
        var notes = await db.CaseworkNotes.Where(n => n.GuestId == guest.Id).ToListAsync();
        Assert.Equal(worker, notes.Single(n => n.Category == CaseworkNoteCategory.Casework).AuthorStaffId);
        Assert.Equal(legacy.Id, notes.Single(n => n.Category == CaseworkNoteCategory.Activity).AuthorStaffId);
        Assert.All(notes, n => Assert.Equal(Then, n.SubmittedAt));
        Assert.All(notes, n => Assert.True(db.Contacts.Any(c => c.Id == n.ContactId && c.OccurredAt == Then)));

        var version = await db.DocumentVersions.SingleAsync(v => db.Documents.Any(d => d.Id == v.DocumentId && d.GuestId == guest.Id));
        Assert.True(File.Exists(Path.Combine(_folder, "store", version.StorageKey)));
        // History must never trigger alerts or emails.
        Assert.Empty(db.OutboxMessages);
        Assert.Empty(db.UrgentEpisodes);
    }

    [Fact]
    public async Task Running_twice_adds_nothing()
    {
        await LoadAsync(Package(Guest("G1")));
        var second = await LoadAsync(Package(Guest("G1"), Guest("G2")));

        Assert.Equal(1, second.Counts["guests already loaded, skipped"]);
        await using var db = new EmhipDbContext(_options);
        Assert.Equal(2, await db.Guests.CountAsync());
        Assert.Equal(4, await db.CaseworkNotes.CountAsync());
        Assert.Equal(2, await db.Documents.CountAsync());
    }

    [Fact]
    public async Task A_later_run_adds_only_missing_notes_and_follows_merges()
    {
        await LoadAsync(Package(Guest("G1"), Guest("G2", active: false)));
        await using (var merge = new EmhipDbContext(_options))
        {
            var (from, to) = (InformLoader.IdFor("guest", "G1"), InformLoader.IdFor("guest", "G2"));
            await new GuestMerger(merge).MergeAsync(HubId, to, [from], () => Task.CompletedTask);
            var kept = await merge.Guests.SingleAsync();
            kept.UpdateStatus(GuestStatus.OnHold);
            await merge.SaveChangesAsync();
        }

        var first = Guest("G1");
        first.Notes.Add(new InformNote("late", "U1", Then, "Activity", "InPerson", Then.AddDays(9), "Successful", "Choir", null, null));
        await LoadAsync(Package(first with { LastActivityAt = Then.AddDays(9) }, Guest("G2", active: false)));

        await using var db = new EmhipDbContext(_options);
        var guest = await db.Guests.SingleAsync();
        Assert.Equal(5, await db.CaseworkNotes.CountAsync(n => n.GuestId == guest.Id));
        Assert.Equal(5, await db.CaseworkNotes.CountAsync());
        Assert.Equal((GuestStatus.OnHold, Then.AddDays(9)), (guest.Status, guest.LastActivityAt!.Value));
    }

    [Fact]
    public async Task Review_items_point_at_the_loaded_guests_and_load_once()
    {
        var package = Package(Guest("G1"), Guest("G2")) with
        {
            Review = [new("d1", "Duplicate", "Possible duplicate", null, null, null, ["G1", "G2"]),
                      new("w1", "UnlinkedRecord", "Web referral form", "WF-1", "Name: Test", Then, [])],
        };
        await LoadAsync(package);
        await LoadAsync(package);

        await using var db = new EmhipDbContext(_options);
        Assert.Equal(2, await db.MigrationReviewItems.CountAsync());
        var ids = (await db.MigrationReviewItems.SingleAsync(i => i.Kind == MigrationReviewKind.Duplicate)).GuestIdList();
        Assert.Equal(2, await db.Guests.CountAsync(g => ids.Contains(g.Id)));
    }

    [Fact]
    public async Task A_note_longer_than_the_old_limit_is_kept_whole()
    {
        await LoadAsync(Package(Guest("G1", note: new string('x', 29_000))));
        await using var db = new EmhipDbContext(_options);
        Assert.Equal(29_000, (await db.CaseworkNotes.SingleAsync(n => n.Category == CaseworkNoteCategory.Casework)).Assessment!.Length);
    }

    [Fact]
    public async Task One_bad_value_stops_the_whole_load()
    {
        var loader = await LoadAsync(Package(Guest("G1"), Guest("G2") with { PostCode = new string('x', 21) }));
        Assert.Contains(loader.Problems, p => p.Contains("Guest.PostCode"));
        await using var db = new EmhipDbContext(_options);
        Assert.Empty(db.Guests);
    }

    [Fact]
    public void Clearing_test_guests_keeps_staff_settings_and_hub_documents()
    {
        using var db = new EmhipDbContext(new DbContextOptionsBuilder<EmhipDbContext>().UseSqlServer("Server=not-used").Options);
        var plan = GuestDataReset.Plan(db).ToDictionary(p => p.Table, p => p.Where);

        foreach (var kept in new[] { "Hubs", "AppSettings", "LookupItems", "EmailTemplates", "CustomFieldDefinitions", "AspNetUsers", "AspNetRoles", "AspNetRoleClaims" })
            Assert.DoesNotContain(kept, plan.Keys);
        foreach (var cleared in new[] { "Guests", "GuestDemographics", "Contacts", "CaseworkNotes", "UrgentEpisodes", "OutboxMessages" })
            Assert.Equal("1 = 1", plan[cleared]);
        Assert.Equal("GuestId IS NOT NULL", plan["Documents"]);
        Assert.Equal("Documents", GuestDataReset.Plan(db)[^1].Table);
    }

    /// <summary>Loads the real package when INFORM_PACKAGE names one; it holds client data, so it is never in the repo.</summary>
    [Fact]
    public async Task Real_package_loads_completely()
    {
        if (Environment.GetEnvironmentVariable("INFORM_PACKAGE") is not { } folder) return;

        await using var file = File.OpenRead(Path.Combine(folder, "package.json"));
        var package = (await JsonSerializer.DeserializeAsync<InformPackage>(file, new JsonSerializerOptions(JsonSerializerDefaults.Web)))!;
        Assert.Empty((await LoadAsync(package)).Problems);

        await using var db = new EmhipDbContext(_options);
        Assert.Equal(package.Guests.Count, await db.Guests.CountAsync());
        Assert.Equal(package.Guests.Sum(g => g.Notes.Count), await db.CaseworkNotes.CountAsync());
        Assert.Equal(package.Guests.Sum(g => g.Notes.Count), await db.Contacts.CountAsync());
        Assert.Equal(package.Guests.Sum(g => g.Referrals.Count), await db.PathwayReferrals.CountAsync());
        Assert.Equal(package.Guests.Sum(g => g.Documents.Count), await db.DocumentVersions.CountAsync());
        Assert.Equal(package.Guests.Count(g => g.DateOfBirth is null), await db.Guests.CountAsync(g => g.DateOfBirth == null));
    }
}
