using Emhip.Application.Migration.Review;
using Emhip.Domain.Authorization;
using Emhip.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Emhip.Api.Controllers;

/// <summary>What the INFORM move left for people to decide: possible duplicates and records that name no client.</summary>
[ApiController]
[Route("migration-review")]
[Authorize(Policy = Permissions.Guests.MigrationReview)]
public sealed class MigrationReviewController(IMediator mediator) : ControllerBase
{
    public sealed record MergeRequest(Guid KeepGuestId, Guid[] MergeGuestIds);
    public sealed record AttachRequest(Guid GuestId);

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MigrationReviewItemDto>>> Get(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetMigrationReviewQuery(), cancellationToken));

    [HttpGet("pending-count")]
    public async Task<ActionResult<int>> PendingCount(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new CountPendingReviewQuery(), cancellationToken));

    /// <summary>Moves everything onto the kept guest. Cannot be undone.</summary>
    [HttpPost("{itemId:guid}/merge")]
    public Task<IActionResult> Merge(Guid itemId, [FromBody] MergeRequest request, CancellationToken cancellationToken) =>
        RunAsync(new MergeDuplicatesCommand(itemId, request.KeepGuestId, request.MergeGuestIds), cancellationToken);

    [HttpPost("{itemId:guid}/attach")]
    public Task<IActionResult> Attach(Guid itemId, [FromBody] AttachRequest request, CancellationToken cancellationToken) =>
        RunAsync(new AttachUnlinkedRecordCommand(itemId, request.GuestId), cancellationToken);

    [HttpPost("{itemId:guid}/keep-separate")]
    public Task<IActionResult> KeepSeparate(Guid itemId, CancellationToken cancellationToken) =>
        RunAsync(new SetReviewDecisionCommand(itemId, MigrationReviewStatus.KeptSeparate), cancellationToken);

    [HttpPost("{itemId:guid}/leave-out")]
    public Task<IActionResult> LeaveOut(Guid itemId, CancellationToken cancellationToken) =>
        RunAsync(new SetReviewDecisionCommand(itemId, MigrationReviewStatus.LeftOut), cancellationToken);

    [HttpPost("{itemId:guid}/reopen")]
    public Task<IActionResult> Reopen(Guid itemId, CancellationToken cancellationToken) =>
        RunAsync(new SetReviewDecisionCommand(itemId, null), cancellationToken);

    private async Task<IActionResult> RunAsync(IRequest command, CancellationToken cancellationToken)
    {
        await mediator.Send(command, cancellationToken);
        return NoContent();
    }
}
