using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Catastrophe;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.Features.Identity;
using EleosHope.Application.Features.Notifications;
using EleosHope.Application.Features.Presence;
using EleosHope.Application.Features.Providers;
using EleosHope.Application.Features.Situation;
using Microsoft.Extensions.DependencyInjection;

namespace EleosHope.Application;

public static class DependencyInjection
{
    /// <summary>Registers the vertical-slice handlers explicitly (no MediatR, no scanning).</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<CreateCaseHandler>();
        services.AddScoped<GetIncidentCatalogHandler>();
        services.AddScoped<RegisterExternalAlertHandler>();
        services.AddScoped<ListExternalAlertsHandler>();
        services.AddScoped<ImportExternalAlertsHandler>();
        services.AddScoped<AddObservationHandler>();
        services.AddScoped<GetCaseStatusHandler>();
        services.AddScoped<GetFamilyContributionResultHandler>();
        services.AddScoped<ListPendingFamilyVerificationsHandler>();
        services.AddScoped<DecideFamilyMemberVerificationHandler>();
        services.AddScoped<AnnulExpiredFamilyVerificationsHandler>();
        services.AddScoped<ListMyIncidentsHandler>();
        services.AddScoped<TrackCaseResourcesHandler>();
        services.AddScoped<RecordOutcomeHandler>();
        services.AddScoped<PublishCapacityHandler>();
        services.AddScoped<DeclareInstitutionalProfileHandler>();
        services.AddScoped<VerifyInstitutionalProfileHandler>();
        services.AddScoped<PublishTransportHandler>();
        services.AddScoped<FindResourcesHandler>();
        services.AddScoped<ResourceCatalogHandler>();
        services.AddScoped<ReportsCatalogHandler>();
        services.AddScoped<GetZonePatternDataHandler>();
        services.AddScoped<RecordPatternDialogueHandler>();
        services.AddScoped<ListPatternReviewsHandler>();
        services.AddScoped<ReserveResourceHandler>();
        services.AddScoped<AcceptCommitmentHandler>();
        services.AddScoped<DeclineInvitationHandler>();
        services.AddScoped<ConfirmResourceDepartureHandler>();
        services.AddScoped<ConfirmResourceArrivalHandler>();
        services.AddScoped<ExpireCommitmentsHandler>();
        services.AddScoped<CoordinateCaseHandler>();
        services.AddScoped<GetMyIdentityHandler>();
        services.AddScoped<IssueConsoleEmbedPassHandler>();
        services.AddScoped<ListMyNotificationsHandler>();
        services.AddScoped<EnsureProposalNoticesHandler>();
        services.AddScoped<MarkNotificationsReadHandler>();
        services.AddScoped<LinkTelegramHandler>();
        services.AddScoped<HandleTelegramUpdateHandler>();
        services.AddScoped<UpdateMyLocationHandler>();
        services.AddScoped<StopSharingLocationHandler>();
        services.AddScoped<ListOnDutyLocationsHandler>();
        services.AddScoped<SituationalRoomHandler>();
        services.AddScoped<SituationalDashboardConfigHandler>();
        return services;
    }
}
