namespace Emhip.Domain.Enums;

public enum MigrationReviewKind
{
    /// <summary>Guests with the same name and date of birth.</summary>
    Duplicate = 0,
    /// <summary>An INFORM record that does not say which client it is about.</summary>
    UnlinkedRecord = 1,
}

public enum MigrationReviewStatus
{
    Pending = 0,
    Merged = 1,
    KeptSeparate = 2,
    Attached = 3,
    LeftOut = 4,
}
