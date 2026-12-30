using Emhip.Application.Migration.Review;
using Emhip.Application.Abstractions;
using Emhip.Domain.Entities;
using Emhip.Domain.Enums;
using Emhip.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Emhip.UnitTests.Migration;

public class GuestMergerTests
{
    private static readonly Guid HubId = Guid.NewGuid();
    private static readonly Guid Staff = Guid.NewGuid();

    private readonly DbContextOptions<EmhipDbContext> _options = new DbContextOptionsBuilder<EmhipDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;

    private sealed class User : ICurrentUser
    {
        public Guid StaffId => Staff;
        public Guid HubId => GuestMergerTests.HubId;
        public string DisplayName => "Manager";
        public IReadOnlyList<string> Roles => [];
        public IReadOnlyList<string> Permissions => [];
    }

    private static Guest NewGuest(string? phone = null, string? email = null) =>
        new(HubId, "Test", "Guest", new DateOnly(1980, 1, 1), Staff, true, null, phone, email);

    private static DialogAssessment Dialog(Guid guestId, int version, DateTimeOffset at)
    {
        var dialog = new DialogAssessment(guestId, version, Staff, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4);
        dialog.OverwriteAssessedAt(at);
        return dialog;
    }

    private async Task<(Guest Keep, Guest Other, MigrationReviewItem Item)> SeedAsync(Action<EmhipDbContext, Guest, Guest>? more = null)
    {
        await using var db = new EmhipDbContext(_options);
        var (keep, other) = (NewGuest(phone: "keep"), NewGuest(phone: "other", email: "other@example.test"));
        var item = new MigrationReviewItem(HubId, MigrationReviewKind.Duplicate, "Possible duplicate", [keep.Id, other.Id]);
        db.AddRange(keep, other, item);
        more?.Invoke(db, keep, other);
        await db.SaveChangesAsync();
        return (keep, other, item);
    }

    private async Task MergeAsync(MigrationReviewItem item, Guid keep, params Guid[] others)
    {
        await using var db = new EmhipDbContext(_options);
        await new MergeDuplicatesCommandHandler(db, new User(), new GuestMerger(db)).Handle(new(item.Id, keep, others), CancellationToken.None);
    }

    [Fact]
    public async Task Everything_moves_and_blanks_are_filled()
    {
        var day = DateTimeOffset.UtcNow;
        var (keep, other, item) = await SeedAsync((db, keep, other) =>
        {
            db.Contacts.Add(new Contact(other.Id, ContactType.PhoneCall, ContactOutcome.Successful, day, Staff, "call"));
            db.Documents.Add(new Document(HubId, "Letter", "Other", Staff, other.Id));
            var filled = new GuestDemographics(other.Id);
            filled.Update("Indian", null, null, true, null, null, null, null, null, null, null, null, null, null, null);
            db.AddRange(new GuestDemographics(keep.Id), filled);
            // The duplicate's assessment is the older one, so it becomes the baseline.
            db.AddRange(Dialog(keep.Id, 1, day), Dialog(other.Id, 1, day.AddYears(-1)));
        });

        await MergeAsync(item, keep.Id, other.Id);

        await using var after = new EmhipDbContext(_options);
        Assert.Equal(keep.Id, (await after.Contacts.SingleAsync()).GuestId);
        Assert.Equal(keep.Id, (await after.Documents.SingleAsync()).GuestId);
        var dialogs = await after.DialogAssessments.OrderBy(d => d.Version).ToListAsync();
        Assert.All(dialogs, d => Assert.Equal(keep.Id, d.GuestId));
        Assert.Equal([1, 2], dialogs.Select(d => d.Version));
        Assert.True(dialogs[0].AssessedAt < dialogs[1].AssessedAt);

        var guest = await after.Guests.SingleAsync(); // the duplicate is hidden
        Assert.Equal((keep.Id, "keep", "other@example.test"), (guest.Id, guest.ContactPhone, guest.ContactEmail));
        var demographics = await after.GuestDemographics.SingleAsync(d => d.GuestId == keep.Id);
        Assert.Equal(("Indian", true), (demographics.Ethnicity, demographics.InterpreterNeeded));

        var hidden = await after.Guests.IgnoreQueryFilters().SingleAsync(g => g.Id == other.Id);
        Assert.Equal((true, keep.Id), (hidden.IsDeleted, hidden.MergedIntoGuestId!.Value));
        var decided = await after.MigrationReviewItems.SingleAsync();
        Assert.Equal((MigrationReviewStatus.Merged, Staff, keep.Id), (decided.Status, decided.ResolvedByStaffId!.Value, decided.ResolvedGuestId!.Value));
    }

    [Fact]
    public async Task Two_clinical_records_are_never_merged_silently()
    {
        var (keep, other, item) = await SeedAsync((db, keep, other) => db.AddRange(new GuestClinicalProfile(keep.Id), new GuestClinicalProfile(other.Id)));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => MergeAsync(item, keep.Id, other.Id));

        Assert.Contains("clinical details", error.Message);
        await using var after = new EmhipDbContext(_options);
        Assert.Equal(2, await after.Guests.CountAsync());
        Assert.Equal(MigrationReviewStatus.Pending, (await after.MigrationReviewItems.SingleAsync()).Status);
    }

    [Fact]
    public async Task Only_the_listed_guests_can_be_merged()
    {
        var stranger = NewGuest();
        var (keep, _, item) = await SeedAsync((db, _, _) => db.Add(stranger));
        await Assert.ThrowsAsync<InvalidOperationException>(() => MergeAsync(item, keep.Id, stranger.Id));
    }

    [Fact]
    public async Task A_merge_is_final_but_keep_separate_can_be_undone()
    {
        var (keep, other, item) = await SeedAsync();
        await using (var db = new EmhipDbContext(_options))
        {
            var decide = new SetReviewDecisionCommandHandler(db, new User());
            await decide.Handle(new(item.Id, MigrationReviewStatus.KeptSeparate), CancellationToken.None);
            await decide.Handle(new(item.Id, null), CancellationToken.None);
        }

        await MergeAsync(item, keep.Id, other.Id);
        await using var after = new EmhipDbContext(_options);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetReviewDecisionCommandHandler(after, new User()).Handle(new(item.Id, null), CancellationToken.None));
    }
}
