using Emhip.Application.Abstractions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Emhip.Application.Guests.Commands;

/// <summary>
/// Fills the two gaps a guest migrated from INFORM can have: no date of birth and no recorded
/// consent. A null date leaves the stored one alone; consent can be confirmed here, not withdrawn.
/// Returns false when the guest is not in the caller's hub.
/// </summary>
public sealed record UpdateGuestIdentityCommand(Guid GuestId, DateOnly? DateOfBirth, bool ConfirmConsent) : IRequest<bool>;

public sealed class UpdateGuestIdentityCommandValidator : AbstractValidator<UpdateGuestIdentityCommand>
{
    public UpdateGuestIdentityCommandValidator()
    {
        RuleFor(x => x.GuestId).NotEmpty();
        RuleFor(x => x.DateOfBirth)
            .Must(dob => dob is null || (dob < DateOnly.FromDateTime(DateTime.UtcNow) && dob > new DateOnly(1900, 1, 1)))
            .WithMessage("Enter a real date of birth, in the past.");
    }
}

public sealed class UpdateGuestIdentityCommandHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<UpdateGuestIdentityCommand, bool>
{
    public async Task<bool> Handle(UpdateGuestIdentityCommand request, CancellationToken cancellationToken)
    {
        var guest = await db.Guests.FirstOrDefaultAsync(
            g => g.Id == request.GuestId && g.HubId == currentUser.HubId && !g.IsDeleted, cancellationToken);
        if (guest is null) return false;

        if (request.DateOfBirth is { } dateOfBirth) guest.SetDateOfBirth(dateOfBirth);
        if (request.ConfirmConsent) guest.ConfirmConsent(DateTimeOffset.UtcNow);

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
