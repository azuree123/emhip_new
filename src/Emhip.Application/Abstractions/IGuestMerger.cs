namespace Emhip.Application.Abstractions;

/// <summary>Moves everything recorded on duplicate guests onto the one being kept. Cannot be undone.</summary>
public interface IGuestMerger
{
    /// <summary>
    /// <paramref name="inSameTransaction"/> runs just before the final save, so the decision and the
    /// merge succeed or fail together.
    /// </summary>
    Task MergeAsync(Guid hubId, Guid keepGuestId, IReadOnlyCollection<Guid> duplicateIds, Func<Task> inSameTransaction,
        CancellationToken cancellationToken = default);
}
