using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Cases;

public sealed record NeedInput(NeedType Type, int Quantity, string? Note = null);

public sealed record ResourceAtSceneInput(NeedType Type, int Quantity, string? Note = null);

public sealed record CreateCaseCommand(
    double Latitude,
    double Longitude,
    string PublicArea,
    int PeopleCount,
    UrgencyLevel Urgency,
    ConsentStatus Consent,
    IReadOnlyList<NeedInput> Needs,
    IReadOnlyList<ResourceAtSceneInput> ResourcesAtScene,
    string? Description = null,
    string? UrgencyReason = null,
    string? ConsentNote = null);

/// <summary>
/// Case id, public view and the logistics confirmation the agent relays
/// to its person; the exact location never leaves the server here.
/// </summary>
public sealed record CreateCaseResponse(
    Guid CaseId,
    PublicCaseView PublicView,
    IReadOnlyList<NeedInput> RemainingNeeds,
    LogisticsConfirmation Logistics);

public sealed class CreateCaseHandler(
    ICareCaseRepository cases,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<CreateCaseResponse>> HandleAsync(
        CreateCaseCommand command, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReport,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<CreateCaseResponse>(authorized.Error);

        var exactLocation = GeoPoint.Create(command.Latitude, command.Longitude);
        if (exactLocation.IsFailure)
            return Result.Failure<CreateCaseResponse>(exactLocation.Error);

        var publicLocation = PublicLocation.Create(command.PublicArea);
        if (publicLocation.IsFailure)
            return Result.Failure<CreateCaseResponse>(publicLocation.Error);

        var consent = command.Consent switch
        {
            ConsentStatus.Granted => Consent.Granted(command.ConsentNote),
            ConsentStatus.Refused => Consent.Refused(command.ConsentNote),
            _ => Consent.Unknown(),
        };

        var now = clock.UtcNow;
        var reported = CareCase.Report(
            current.ActorId, exactLocation.Value, publicLocation.Value, command.PeopleCount,
            Urgency.Of(command.Urgency, command.UrgencyReason), consent, now);
        if (reported.IsFailure)
            return Result.Failure<CreateCaseResponse>(reported.Error);

        var careCase = reported.Value;
        foreach (var need in command.Needs)
        {
            var added = careCase.AddNeed(need.Type, need.Quantity, need.Note);
            if (added.IsFailure)
                return Result.Failure<CreateCaseResponse>(added.Error);
        }
        foreach (var resource in command.ResourcesAtScene)
        {
            var added = careCase.AddResourceAtScene(current.ActorId, resource.Type, resource.Quantity, resource.Note);
            if (added.IsFailure)
                return Result.Failure<CreateCaseResponse>(added.Error);
        }
        if (!string.IsNullOrWhiteSpace(command.Description))
        {
            var observed = careCase.AddObservation(current.ActorId, now, command.Description);
            if (observed.IsFailure)
                return Result.Failure<CreateCaseResponse>(observed.Error);
        }

        await cases.AddAsync(careCase, cancellationToken);
        // Outbox: publish before saving so the event row shares the transaction.
        await events.PublishAsync(new CaseReported(
            Guid.NewGuid(), now, careCase.Id, current.ActorId,
            careCase.PublicLocation.Area, command.Urgency, command.PeopleCount), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var remaining = careCase.RemainingNeeds()
            .Select(n => new NeedInput(n.Type, n.Quantity, n.Note))
            .ToList();
        var logistics = new LogisticsConfirmation(
            "received",
            "Report received by Eleos. Resources already at the scene are " +
            "counted; coordination mobilises only the remaining needs. No " +
            "commitment is confirmed yet.",
            ["Tell the person the report arrived and help is being arranged.",
             "Stay with the person if it is safe and they consent.",
             "Check get_case_status for commitments, who brings what and by when."],
            []);
        return Result.Success(new CreateCaseResponse(
            careCase.Id, careCase.ToPublicView(), remaining, logistics));
    }
}
