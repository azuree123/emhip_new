namespace Emhip.InformImport;

/// <summary>package.json, as docs/migration/prepare_inform_package.py writes it.</summary>
public sealed record InformPackage(DateTimeOffset SnapshotAt, string Encoding, string Invited, List<InformUser> Users, List<InformGuest> Guests,
    List<InformReviewItem>? Review = null);

/// <summary>Something for staff to decide in EMHIP. GuestIds are INFORM ids.</summary>
public sealed record InformReviewItem(
    string Id, string Kind, string Title, string? Reference, string? Detail, DateTimeOffset? RecordedAt, List<string> GuestIds);

public sealed record InformUser(string Id, string? Name, string? Email);

public sealed record InformGuest(
    string Id, List<string> MergedIds, string FirstName, string LastName, DateOnly? DateOfBirth, string? Gender, string? Phone, string? Email,
    string? Address1, string? Address2, string? PostCode, bool ConsentGiven, DateTimeOffset? ConsentAt,
    DateTimeOffset RegisteredAt, string RegisteredBy, DateTimeOffset? LastActivityAt, bool Active, string? Keyworker, bool AfaSupport,
    string? ReferralSource, string? HeardAboutUs, string? Ethnicity, string? Nationality, string? Language, bool Interpreter,
    string? Marital, string? Country, string? Housing, string? GpPractice, string? NhsNumber,
    string? KinName, string? KinPhone, string? KinRelationship, string Sticky,
    List<InformNote> Notes, List<InformReferral> Referrals, List<InformDialog> Dialogs, List<InformDocument> Documents);

public sealed record InformNote(
    string Id, string By, DateTimeOffset CreatedAt, string Category, string Method, DateTimeOffset OccurredAt, string Outcome,
    string? Activity, string? Assessment, string? Additional);

public sealed record InformReferral(string Id, string By, string Category, string Detail, string Status, DateTimeOffset At);

public sealed record InformDialog(string Id, string By, DateTimeOffset At, int[] Scores);

public sealed record InformDocument(
    string Id, string Title, string Category, string FileName, string ContentType, string Path, string? By, DateTimeOffset? CreatedAt, string Description);
