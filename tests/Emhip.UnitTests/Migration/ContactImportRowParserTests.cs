using Emhip.Application.Migration;
using Emhip.Domain.Enums;
using Xunit;

namespace Emhip.UnitTests.Migration;

public class ContactImportRowParserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private static Dictionary<string, string> Row(params (string Column, string Value)[] overrides)
    {
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["guest_ref"] = "INT-0001",
            ["first_name"] = "Jordan",
            ["last_name"] = "Fielding",
            ["date_of_birth"] = "1988-03-14",
            ["contact_date"] = "2026-12-10",
            ["contact_time"] = "14:30",
            ["contact_type"] = "Casework",
            ["contact_method"] = "Phone call",
            ["staff_member"] = "Sam Patel",
            ["risk_check"] = "No risk identified",
            ["summary"] = "Talked through housing worries.",
            ["actions_next_steps"] = "Call next week.",
        };
        foreach (var (column, value) in overrides) row[column] = value;
        return row;
    }

    private static (ParsedContactRow? Row, List<ImportRowError> Errors) Parse(Dictionary<string, string> row) =>
        ContactImportRowParser.Parse(row, 2, Now);

    [Fact]
    public void Reads_a_complete_casework_row()
    {
        var (row, errors) = Parse(Row());

        Assert.Empty(errors);
        Assert.NotNull(row);
        Assert.Equal(CaseworkNoteCategory.Casework, row.Category);
        Assert.Equal(ContactType.PhoneCall, row.Method);
        Assert.Equal(CaseworkRiskCheck.NoneApply, row.RiskCheck);
        Assert.Equal(new DateOnly(1988, 3, 14), row.DateOfBirth);
    }

    [Fact]
    public void A_typed_time_is_uk_local_time()
    {
        // 10 Dec is GMT: 14:30 local is 14:30 UTC. 10 Jul is BST: 14:30 local is 13:30 UTC.
        var (winter, _) = Parse(Row());
        var (summer, _) = Parse(Row(("contact_date", "2026-07-10")));

        Assert.Equal(new DateTimeOffset(2026, 12, 10, 14, 30, 0, TimeSpan.Zero), winter!.OccurredAt);
        Assert.Equal(new DateTimeOffset(2026, 7, 10, 13, 30, 0, TimeSpan.Zero), summer!.OccurredAt);
    }

    [Fact]
    public void A_missing_time_defaults_to_midday()
    {
        var (row, errors) = Parse(Row(("contact_time", "")));

        Assert.Empty(errors);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero), row!.OccurredAt);
    }

    [Fact]
    public void Accepts_uk_dates()
    {
        var (row, errors) = Parse(Row(("contact_date", "10/12/2026"), ("date_of_birth", "14/03/1988")));

        Assert.Empty(errors);
        Assert.Equal(new DateOnly(1988, 3, 14), row!.DateOfBirth);
        Assert.Equal(10, row.OccurredAt.Day);
    }

    [Fact]
    public void Rejects_a_future_contact()
    {
        var (_, errors) = Parse(Row(("contact_date", "2026-12-20")));

        Assert.Contains(errors, e => e.Column == "contact_date" && e.Message.Contains("future"));
    }

    [Fact]
    public void Needs_a_guest_ref_or_name_and_date_of_birth()
    {
        var (_, missing) = Parse(Row(("guest_ref", ""), ("date_of_birth", "")));
        var (byName, nameErrors) = Parse(Row(("guest_ref", "")));

        Assert.Contains(missing, e => e.Column == "guest_ref");
        Assert.Empty(nameErrors);
        Assert.Null(byName!.GuestRef);
    }

    [Fact]
    public void Casework_needs_a_summary_and_a_method()
    {
        var (_, errors) = Parse(Row(("summary", ""), ("contact_method", "")));

        Assert.Contains(errors, e => e.Column == "summary");
        Assert.Contains(errors, e => e.Column == "contact_method");
    }

    [Fact]
    public void Activity_defaults_to_in_person_and_needs_the_activity()
    {
        var (_, missing) = Parse(Row(("contact_type", "Activity"), ("contact_method", ""), ("summary", "")));
        var (row, errors) = Parse(Row(("contact_type", "Activity"), ("contact_method", ""), ("summary", ""), ("activity", "Coffee morning")));

        Assert.Contains(missing, e => e.Column == "activity");
        Assert.Empty(errors);
        Assert.Equal(ContactType.InPerson, row!.Method);
    }

    [Fact]
    public void Afa_needs_the_advice_type()
    {
        var (_, errors) = Parse(Row(("contact_type", "AFA"), ("summary", "")));

        Assert.Contains(errors, e => e.Column == "afa_advice_type");
    }

    [Fact]
    public void An_unknown_type_does_not_raise_type_specific_errors()
    {
        var (_, errors) = Parse(Row(("contact_type", "Coffee"), ("summary", ""), ("contact_method", "")));

        Assert.Single(errors);
        Assert.Equal("contact_type", errors[0].Column);
    }

    [Fact]
    public void Daily_log_is_not_a_guest_contact()
    {
        var (_, errors) = Parse(Row(("contact_type", "Daily log")));

        Assert.Contains(errors, e => e.Column == "contact_type");
    }

    [Theory]
    [InlineData("Suicidal ideation or active self-harm", CaseworkRiskCheck.SuicidalIdeationOrSelfHarm)]
    [InlineData("Signs of psychosis - not under MH team", CaseworkRiskCheck.PsychosisNotUnderMhTeam)]
    [InlineData("safeguarding concern", CaseworkRiskCheck.SafeguardingConcern)]
    [InlineData("Note a concern", CaseworkRiskCheck.NoteConcern)]
    public void Reads_the_risk_check_labels(string label, CaseworkRiskCheck expected)
    {
        var (row, errors) = Parse(Row(("risk_check", label)));

        Assert.Empty(errors);
        Assert.Equal(expected, row!.RiskCheck);
    }

    [Fact]
    public void A_risk_needs_a_summary_even_on_a_short_form()
    {
        var (_, errors) = Parse(Row(
            ("contact_type", "Hospitality"), ("summary", ""), ("risk_check", "No access to food")));

        Assert.Contains(errors, e => e.Column == "summary");
    }

    [Fact]
    public void Rejects_an_unknown_risk_label()
    {
        var (_, errors) = Parse(Row(("risk_check", "Very risky")));

        Assert.Contains(errors, e => e.Column == "risk_check");
    }
}
