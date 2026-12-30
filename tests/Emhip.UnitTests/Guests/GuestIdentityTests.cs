using Emhip.Application.Guests.Commands;
using Emhip.Application.Reports;
using Emhip.Domain.Entities;

namespace Emhip.UnitTests.Guests;

/// <summary>Guests migrated from INFORM can arrive with no date of birth and no recorded consent.</summary>
public class GuestIdentityTests
{
    private static Guest Migrated() => new(Guid.NewGuid(), "Test", "Guest", null, Guid.NewGuid(), consentGiven: false);

    [Fact]
    public void Missing_details_can_be_filled_in_later()
    {
        var guest = Migrated();
        Assert.Null(guest.DateOfBirth);
        Assert.Null(guest.ConsentGivenAt);

        var confirmedAt = DateTimeOffset.UtcNow;
        guest.SetDateOfBirth(new DateOnly(1980, 5, 1));
        guest.ConfirmConsent(confirmedAt);
        guest.ConfirmConsent(confirmedAt.AddDays(3));

        Assert.Equal(new DateOnly(1980, 5, 1), guest.DateOfBirth);
        Assert.True(guest.ConsentGiven);
        Assert.Equal(confirmedAt, guest.ConsentGivenAt);
    }

    [Fact]
    public void Anonymising_works_without_a_date_of_birth()
    {
        var guest = Migrated();
        guest.Anonymise();
        Assert.Null(guest.DateOfBirth);
    }

    [Fact]
    public void A_missing_date_of_birth_is_reported_not_guessed() =>
        Assert.Equal("Not recorded", ReportAgeBands.LabelFor((DateOnly?)null, new DateOnly(2026, 12, 30)));

    [Theory]
    [InlineData("1900-01-01", false)]
    [InlineData("2999-01-01", false)]
    [InlineData("1980-05-01", true)]
    public void Only_a_real_past_date_is_accepted(string date, bool valid) =>
        Assert.Equal(valid, new UpdateGuestIdentityCommandValidator()
            .Validate(new UpdateGuestIdentityCommand(Guid.NewGuid(), DateOnly.Parse(date), false)).IsValid);
}
