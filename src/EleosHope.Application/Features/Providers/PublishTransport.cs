using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Providers;

public sealed record PublishTransportCommand(
    // Optional and ignored for volunteers: derived from the
    // authenticated actor (ProviderProfile).
    Guid? ProviderId,
    TransportMode Mode,
    int PassengerCapacity,
    int CargoCapacityKg,
    bool WheelchairAccessible,
    double CenterLatitude,
    double CenterLongitude,
    double RadiusKm,
    DateTimeOffset AvailableFrom,
    DateTimeOffset AvailableUntil);

public sealed record PublishTransportResponse(Guid ProviderId, Guid OfferId);

public sealed class PublishTransportHandler(
    IProviderRepository providers,
    IActorRepository actors,
    IUnitOfWork unitOfWork,
    ICurrentActor current)
{
    public async Task<Result<PublishTransportResponse>> HandleAsync(
        PublishTransportCommand command, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CapacityPublish,
            ActorRole.Provider, ActorRole.Monitor, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<PublishTransportResponse>(authorized.Error);

        if (!Enum.IsDefined(command.Mode))
            return Result.Failure<PublishTransportResponse>(
                ApplicationErrors.Validation($"Unknown transport mode '{(int)command.Mode}'."));
        if (command.PassengerCapacity < 0 || command.CargoCapacityKg < 0
            || (command.PassengerCapacity == 0 && command.CargoCapacityKg == 0))
            return Result.Failure<PublishTransportResponse>(
                ApplicationErrors.Validation("Transport must carry passengers, cargo, or both."));

        var resolved = await ProviderProfile.ResolveForPublishAsync(
            providers, actors, current, command.ProviderId, cancellationToken);
        if (resolved.IsFailure)
            return Result.Failure<PublishTransportResponse>(resolved.Error);
        var provider = resolved.Value.Provider;

        var center = GeoPoint.Create(command.CenterLatitude, command.CenterLongitude);
        if (center.IsFailure)
            return Result.Failure<PublishTransportResponse>(center.Error);

        var area = ServiceArea.Create(center.Value, command.RadiusKm);
        if (area.IsFailure)
            return Result.Failure<PublishTransportResponse>(area.Error);

        var window = TimeWindow.Create(command.AvailableFrom, command.AvailableUntil);
        if (window.IsFailure)
            return Result.Failure<PublishTransportResponse>(window.Error);

        var offer = provider.PublishTransport(
            command.Mode, command.PassengerCapacity, command.CargoCapacityKg,
            command.WheelchairAccessible, area.Value, new Schedule(window.Value));

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(new PublishTransportResponse(provider.Id, offer.Id));
    }
}
