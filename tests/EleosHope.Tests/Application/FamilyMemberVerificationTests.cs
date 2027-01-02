using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Domain.Audit.Enums;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Microsoft.Extensions.Options;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Verificación del segundo miembro por confirmación del primero
/// (Arlex, 2027-01-01, opción 2, spec v4.4): each member reports
/// through their own agent. A declared household member reporting
/// the same event sums requirements at once with no access; the
/// first household reporter is asked whether that person is of
/// their house, with their name as the minimum to recognise them.
/// Only their explicit confirmation verifies the second member
/// with access; rejection or silence leaves them external, seeing
/// nothing of the family.
/// </summary>
public class FamilyMemberVerificationTests
{
    private static readonly DateTimeOffset Now =
        new(2027, 1, 1, 18, 19, 0, TimeSpan.Zero);

    private sealed class World
    {
        public FakeCareCaseRepository Cases { get; } = new();
        public FakeActorRepository Actors { get; } = new();
        public FakeCaseUnificationAuditLog Audit { get; } = new();
        public FakeEventPublisher Events { get; } = new();
        public FakeClock Clock { get; } = new(Now);
        public FakeCommitmentRepository Commitments { get; } = new();
        public FakeProviderRepository Providers { get; } = new();

        public Actor Person(string name)
        {
            var actor = Actor.Register(
                $"subject-{name}", name, ActorRole.Volunteer).Value;
            Actors.Store[actor.Id] = actor;
            return actor;
        }

        public CreateCaseHandler CreateFor(Guid actorId) => new(
            Cases, new FakeUnitOfWork(), Events, Clock,
            new FakeCurrentActor(actorId, ActorRole.Monitor, Scopes.CasesReport),
            Audit, Actors);

        public ListPendingFamilyVerificationsHandler ListFor(Guid actorId) => new(
            Cases, Actors,
            new FakeCurrentActor(actorId, ActorRole.Monitor, Scopes.CasesReadOwn));

        // Deciding requires the report scope (Copilot PR #79);
        // listing stays read-own (ListFor above).
        public DecideFamilyMemberVerificationHandler DecideFor(Guid actorId) => new(
            Cases, Actors, new FakeUnitOfWork(), Events, Clock,
            new FakeCurrentActor(actorId, ActorRole.Monitor, Scopes.CasesReport),
            Audit);

        public DecideFamilyMemberVerificationHandler DecideReadOnlyFor(
            Guid actorId) => new(
            Cases, Actors, new FakeUnitOfWork(), Events, Clock,
            new FakeCurrentActor(actorId, ActorRole.Monitor, Scopes.CasesReadOwn),
            Audit);

        public AnnulExpiredFamilyVerificationsHandler Sweep() => new(
            Cases, new FakeUnitOfWork(), Events, Clock, Audit,
            Commitments, Providers);

        public GetFamilyContributionResultHandler ResultFor(Guid actorId) => new(
            Cases,
            new FakeCurrentActor(actorId, ActorRole.Monitor, Scopes.CasesReadOwn));

        public GetCaseStatusHandler StatusFor(Guid actorId) => new(
            Cases, new FakeCommitmentRepository(),
            new FakeProviderRepository(), Actors, Clock,
            new FakeCurrentActor(actorId, ActorRole.Monitor, Scopes.CasesReadOwn),
            Options.Create(new CoverageOptions()));
    }

    private static CreateCaseCommand FamilyReport(
        FamilyLink link, NeedInput[]? needs = null, double lat = 39.5028) => new(
        lat, -0.4186, "Benimàmet", 4, UrgencyLevel.High,
        ConsentStatus.Granted,
        needs ?? [new NeedInput(NeedType.Food, 4)],
        [],
        Layer: IncidentLayer.Family,
        EventType: IncidentEventType.HouseholdWithoutFood,
        Language: "es",
        Variables:
        [
            new IncidentVariableInput("householdSize", NumberValue: 4),
            new IncidentVariableInput("hasMinors", BoolValue: true),
        ],
        FamilyLink: link);

    private static async Task<(World World, Actor Mother, Actor Son,
        Guid CaseId, Guid ContributionId)> PendingWorld()
    {
        var world = new World();
        var mother = world.Person("María");
        var son = world.Person("José");
        var first = await world.CreateFor(mother.Id)
            .HandleAsync(FamilyReport(FamilyLink.HouseholdMember));
        Assert.True(first.IsSuccess);
        var second = await world.CreateFor(son.Id).HandleAsync(FamilyReport(
            FamilyLink.HouseholdMember,
            needs: [new NeedInput(NeedType.Blanket, 2)], lat: 39.50283));
        Assert.True(second.IsSuccess);
        return (world, mother, son, first.Value.CaseId,
            second.Value.ContributionId!.Value);
    }

    [Fact]
    public async Task SecondMember_SumsAtOnceNoAccess_FirstMemberAskedByName()
    {
        var (world, mother, son, caseId, contributionId) = await PendingWorld();

        // Summed immediately, one report, no access for the son.
        var standing = Assert.Single(world.Cases.Store.Values);
        Assert.Contains(standing.Needs, n => n.Type == NeedType.Blanket);
        Assert.False(standing.IsReporter(son.Id));
        var status = await world.StatusFor(son.Id)
            .HandleAsync(new GetCaseStatusQuery(caseId));
        Assert.True(status.IsFailure);

        // The first member is asked, with the name as the minimum.
        var requested = Assert.Single(
            world.Events.Published.OfType<FamilyMemberVerificationRequested>());
        Assert.Equal(mother.Id, requested.FirstReporterActorId);
        Assert.Equal(son.Id, requested.PendingActorId);
        Assert.Equal("José", requested.PendingDisplayName);
        Assert.Equal(contributionId, requested.ContributionId);
        Assert.Contains(world.Audit.Store, e => e.Decision
            == CaseUnificationDecision.FamilyMemberVerificationRequested);

        var pending = await world.ListFor(mother.Id)
            .HandleAsync(new ListPendingFamilyVerificationsQuery());
        Assert.True(pending.IsSuccess);
        var item = Assert.Single(pending.Value.Pending);
        Assert.Equal("José", item.PersonName);
        Assert.Contains("¿José es de tu casa?", item.Question);
        Assert.Equal(caseId, item.CaseId);

        // The son only learns the question is pending, no case id.
        var result = await world.ResultFor(son.Id)
            .HandleAsync(new GetFamilyContributionResultQuery(contributionId));
        Assert.True(result.IsSuccess);
        Assert.Equal("verification_pending", result.Value.ResultState);
        Assert.Equal("pending", result.Value.VerificationState);
        Assert.Null(result.Value.CaseId);
    }

    [Fact]
    public async Task FirstMemberConfirms_SecondVerifiedWithAccess()
    {
        var (world, mother, son, caseId, contributionId) = await PendingWorld();

        var decided = await world.DecideFor(mother.Id).HandleAsync(
            new DecideFamilyMemberVerificationCommand(contributionId, true));
        Assert.True(decided.IsSuccess);
        Assert.Equal("confirmed", decided.Value.Decision);
        Assert.False(decided.Value.AlreadyDecided);

        var standing = world.Cases.Store[caseId];
        Assert.True(standing.IsReporter(son.Id));
        Assert.Contains(world.Audit.Store, e => e.Decision
            == CaseUnificationDecision.FamilyMemberVerified);
        var notice = Assert.Single(
            world.Events.Published.OfType<FamilyMemberVerificationDecided>());
        Assert.True(notice.Confirmed);
        Assert.Equal(son.Id, notice.PendingActorId);

        // Access now: status readable, result names the case.
        var status = await world.StatusFor(son.Id)
            .HandleAsync(new GetCaseStatusQuery(caseId));
        Assert.True(status.IsSuccess);
        var result = await world.ResultFor(son.Id)
            .HandleAsync(new GetFamilyContributionResultQuery(contributionId));
        Assert.Equal("verified_household_member", result.Value.ResultState);
        Assert.Equal(caseId, result.Value.CaseId);

        // Nothing pending anymore; repeating the yes is idempotent,
        // flipping to no is refused.
        var pending = await world.ListFor(mother.Id)
            .HandleAsync(new ListPendingFamilyVerificationsQuery());
        Assert.Empty(pending.Value.Pending);
        var again = await world.DecideFor(mother.Id).HandleAsync(
            new DecideFamilyMemberVerificationCommand(contributionId, true));
        Assert.True(again.IsSuccess);
        Assert.True(again.Value.AlreadyDecided);
        var flip = await world.DecideFor(mother.Id).HandleAsync(
            new DecideFamilyMemberVerificationCommand(contributionId, false));
        Assert.True(flip.IsFailure);
        Assert.Equal("family_verification.already_decided", flip.Error.Code);

        // A later report from the verified member unifies with access.
        var third = await world.CreateFor(son.Id).HandleAsync(FamilyReport(
            FamilyLink.HouseholdMember,
            needs: [new NeedInput(NeedType.Transport, 1)], lat: 39.50283));
        Assert.True(third.IsSuccess);
        Assert.True(third.Value.Unified);
        Assert.Equal(caseId, third.Value.CaseId);
    }

    [Fact]
    public async Task FirstMemberRejects_SecondStaysExternal_NeverAskedAgain()
    {
        var (world, mother, son, caseId, contributionId) = await PendingWorld();

        var decided = await world.DecideFor(mother.Id).HandleAsync(
            new DecideFamilyMemberVerificationCommand(contributionId, false));
        Assert.True(decided.IsSuccess);
        Assert.Equal("rejected", decided.Value.Decision);

        var standing = world.Cases.Store[caseId];
        Assert.False(standing.IsReporter(son.Id));
        // Requirements already summed stay summed.
        Assert.Contains(standing.Needs, n => n.Type == NeedType.Blanket);
        Assert.Contains(world.Audit.Store, e => e.Decision
            == CaseUnificationDecision.FamilyMemberVerificationRejected);

        var status = await world.StatusFor(son.Id)
            .HandleAsync(new GetCaseStatusQuery(caseId));
        Assert.True(status.IsFailure);
        var result = await world.ResultFor(son.Id)
            .HandleAsync(new GetFamilyContributionResultQuery(contributionId));
        Assert.Equal("added_to_family_report", result.Value.ResultState);
        Assert.Equal("rejected", result.Value.VerificationState);
        Assert.Null(result.Value.CaseId);

        // Reporting again sums again but asks nothing new, and
        // the answer keeps the rejected state instead of
        // resetting to not_requested (Copilot PR #80).
        var again = await world.CreateFor(son.Id).HandleAsync(FamilyReport(
            FamilyLink.HouseholdMember,
            needs: [new NeedInput(NeedType.Transport, 1)], lat: 39.50283));
        Assert.True(again.IsSuccess);
        Assert.True(again.Value.AddedToFamilyReport);
        Assert.False(again.Value.FamilyVerificationPending);
        Assert.Equal("rejected", again.Value.FamilyVerificationState);
        Assert.Equal(contributionId, again.Value.ContributionId);
        Assert.Single(
            world.Events.Published.OfType<FamilyMemberVerificationRequested>());
    }

    [Fact]
    public async Task NeighborOrRelative_NeverPutToTheQuestion()
    {
        var world = new World();
        var mother = world.Person("María");
        await world.CreateFor(mother.Id)
            .HandleAsync(FamilyReport(FamilyLink.HouseholdMember));

        foreach (var link in new[]
                 {
                     FamilyLink.Neighbor, FamilyLink.Relative,
                     FamilyLink.ExternalMonitor
                 })
        {
            var other = world.Person($"Persona {link}");
            var report = await world.CreateFor(other.Id).HandleAsync(
                FamilyReport(link,
                    needs: [new NeedInput(NeedType.Transport, 1)],
                    lat: 39.50283));
            Assert.True(report.IsSuccess);
            Assert.True(report.Value.AddedToFamilyReport);
            Assert.False(report.Value.FamilyVerificationPending);
        }
        Assert.Empty(
            world.Events.Published.OfType<FamilyMemberVerificationRequested>());
        var pending = await world.ListFor(mother.Id)
            .HandleAsync(new ListPendingFamilyVerificationsQuery());
        Assert.Empty(pending.Value.Pending);
    }

    [Fact]
    public async Task StandingReportOpenedByNeighbor_NobodyVouchesForFamily()
    {
        var world = new World();
        var neighbor = world.Person("Vecino");
        var son = world.Person("José");
        await world.CreateFor(neighbor.Id)
            .HandleAsync(FamilyReport(FamilyLink.Neighbor));

        var report = await world.CreateFor(son.Id).HandleAsync(FamilyReport(
            FamilyLink.HouseholdMember,
            needs: [new NeedInput(NeedType.Blanket, 2)], lat: 39.50283));
        Assert.True(report.IsSuccess);
        Assert.True(report.Value.AddedToFamilyReport);
        Assert.False(report.Value.FamilyVerificationPending);
        Assert.Empty(
            world.Events.Published.OfType<FamilyMemberVerificationRequested>());
    }

    [Fact]
    public async Task OnlyFirstMemberDecides_OthersGetNotFound()
    {
        var (world, mother, son, _, contributionId) = await PendingWorld();
        var stranger = world.Person("Extraño");

        foreach (var actorId in new[] { son.Id, stranger.Id })
        {
            var attempt = await world.DecideFor(actorId).HandleAsync(
                new DecideFamilyMemberVerificationCommand(contributionId, true));
            Assert.True(attempt.IsFailure);
            var list = await world.ListFor(actorId)
                .HandleAsync(new ListPendingFamilyVerificationsQuery());
            Assert.True(list.IsSuccess);
            Assert.Empty(list.Value.Pending);
        }

        // Still pending for the first member afterwards.
        var pending = await world.ListFor(mother.Id)
            .HandleAsync(new ListPendingFamilyVerificationsQuery());
        Assert.Single(pending.Value.Pending);
    }

    [Fact]
    public async Task RepeatReportWhilePending_OneQuestionOnly()
    {
        var (world, mother, son, _, contributionId) = await PendingWorld();

        var again = await world.CreateFor(son.Id).HandleAsync(FamilyReport(
            FamilyLink.HouseholdMember,
            needs: [new NeedInput(NeedType.Transport, 1)], lat: 39.50283));
        Assert.True(again.IsSuccess);
        Assert.True(again.Value.AddedToFamilyReport);
        // Still pending, not reset to not_requested (Copilot PR #80).
        Assert.True(again.Value.FamilyVerificationPending);
        Assert.Equal("pending", again.Value.FamilyVerificationState);
        Assert.Equal(contributionId, again.Value.ContributionId);
        Assert.Single(
            world.Events.Published.OfType<FamilyMemberVerificationRequested>());
        var pending = await world.ListFor(mother.Id)
            .HandleAsync(new ListPendingFamilyVerificationsQuery());
        Assert.Single(pending.Value.Pending);
    }

    [Fact]
    public async Task RepeatReport_KeepsVerificationStateAndResult()
    {
        // Copilot PR #80: reporting again while the question is
        // pending, and again after rejection, must keep the real
        // state and the contribution outcome — never fall back
        // to not_requested.
        var (world, mother, son, caseId, contributionId) =
            await PendingWorld();

        var pendingAgain = await world.CreateFor(son.Id)
            .HandleAsync(FamilyReport(
                FamilyLink.HouseholdMember,
                needs: [new NeedInput(NeedType.Transport, 1)],
                lat: 39.50283));
        Assert.True(pendingAgain.IsSuccess);
        Assert.Equal(contributionId, pendingAgain.Value.ContributionId);
        Assert.True(pendingAgain.Value.FamilyVerificationPending);
        Assert.Equal("pending", pendingAgain.Value.FamilyVerificationState);
        var pendingResult = await world.ResultFor(son.Id).HandleAsync(
            new GetFamilyContributionResultQuery(
                pendingAgain.Value.ContributionId!.Value));
        Assert.Equal("verification_pending", pendingResult.Value.ResultState);
        Assert.Equal("pending", pendingResult.Value.VerificationState);
        Assert.Null(pendingResult.Value.CaseId);
        // One contribution, one question, one audit request.
        Assert.Single(world.Cases.Store[caseId].ExternalContributions);
        Assert.Single(
            world.Events.Published.OfType<FamilyMemberVerificationRequested>());
        Assert.Single(world.Audit.Store, e => e.Decision
            == CaseUnificationDecision.FamilyMemberVerificationRequested);

        var decided = await world.DecideFor(mother.Id).HandleAsync(
            new DecideFamilyMemberVerificationCommand(contributionId, false));
        Assert.True(decided.IsSuccess);

        var rejectedAgain = await world.CreateFor(son.Id)
            .HandleAsync(FamilyReport(
                FamilyLink.HouseholdMember,
                needs: [new NeedInput(NeedType.Water, 3)],
                lat: 39.50283));
        Assert.True(rejectedAgain.IsSuccess);
        Assert.Equal(contributionId, rejectedAgain.Value.ContributionId);
        Assert.False(rejectedAgain.Value.FamilyVerificationPending);
        Assert.Equal("rejected", rejectedAgain.Value.FamilyVerificationState);
        var rejectedResult = await world.ResultFor(son.Id).HandleAsync(
            new GetFamilyContributionResultQuery(
                rejectedAgain.Value.ContributionId!.Value));
        Assert.Equal(
            "added_to_family_report", rejectedResult.Value.ResultState);
        Assert.Equal("rejected", rejectedResult.Value.VerificationState);
        Assert.Null(rejectedResult.Value.CaseId);
        Assert.Single(world.Cases.Store[caseId].ExternalContributions);
        Assert.Single(
            world.Events.Published.OfType<FamilyMemberVerificationRequested>());
        Assert.False(world.Cases.Store[caseId].IsReporter(son.Id));
    }

    [Fact]
    public async Task ReadOnlyScope_CannotDecide_ListingStillReadOwn()
    {
        var (world, mother, son, caseId, contributionId) = await PendingWorld();

        // Listing the question is read-own...
        var pending = await world.ListFor(mother.Id)
            .HandleAsync(new ListPendingFamilyVerificationsQuery());
        Assert.True(pending.IsSuccess);
        Assert.Single(pending.Value.Pending);

        // ...but deciding grants access to private household data,
        // so a read-only mandate is denied either way (Copilot
        // PR #79), and nothing changes.
        foreach (var confirm in new[] { true, false })
        {
            var attempt = await world.DecideReadOnlyFor(mother.Id)
                .HandleAsync(new DecideFamilyMemberVerificationCommand(
                    contributionId, confirm));
            Assert.True(attempt.IsFailure);
        }
        Assert.False(world.Cases.Store[caseId].IsReporter(son.Id));
        Assert.Empty(
            world.Events.Published.OfType<FamilyMemberVerificationDecided>());
        var still = await world.ListFor(mother.Id)
            .HandleAsync(new ListPendingFamilyVerificationsQuery());
        Assert.Single(still.Value.Pending);
    }

    [Fact]
    public async Task NoAnswerWithinHalfHour_ReportAnnulledEntirely()
    {
        // Arlex, 2027-01-01: media hora sin respuesta anula el
        // segundo reporte por completo, requerimientos sumados
        // incluidos.
        var (world, mother, son, caseId, contributionId) =
            await PendingWorld();
        Assert.Contains(world.Cases.Store[caseId].Needs,
            n => n.Type == NeedType.Blanket);

        // Inside the window nothing is annulled yet.
        world.Clock.UtcNow = Now.AddMinutes(29);
        var early = await world.Sweep().HandleAsync(
            new AnnulExpiredFamilyVerificationsCommand());
        Assert.True(early.IsSuccess);
        Assert.Equal(0, early.Value.Annulled);
        Assert.Contains(world.Cases.Store[caseId].Needs,
            n => n.Type == NeedType.Blanket);

        // Half an hour with no answer: annulled entirely.
        world.Clock.UtcNow = Now.AddMinutes(31);
        var swept = await world.Sweep().HandleAsync(
            new AnnulExpiredFamilyVerificationsCommand());
        Assert.True(swept.IsSuccess);
        Assert.Equal(1, swept.Value.Annulled);

        var standing = world.Cases.Store[caseId];
        // The need the son created is gone; the family's own
        // report stands untouched.
        Assert.DoesNotContain(standing.Needs,
            n => n.Type == NeedType.Blanket);
        Assert.Contains(standing.Needs,
            n => n.Type == NeedType.Food && n.Quantity == 4);
        Assert.False(standing.IsReporter(son.Id));
        Assert.Equal(FamilyMemberVerificationStatus.Annulled,
            standing.Contribution(contributionId)!.VerificationStatus);
        Assert.Contains(world.Audit.Store, e => e.Decision
            == CaseUnificationDecision.FamilyMemberVerificationAnnulled);
        var notice = Assert.Single(world.Events.Published
            .OfType<FamilyMemberVerificationAnnulled>());
        Assert.Equal(son.Id, notice.PendingActorId);
        Assert.Equal(contributionId, notice.ContributionId);

        // The son learns his report was annulled, nothing else.
        var result = await world.ResultFor(son.Id)
            .HandleAsync(new GetFamilyContributionResultQuery(contributionId));
        Assert.True(result.IsSuccess);
        Assert.Equal("annulled", result.Value.ResultState);
        Assert.Equal("annulled", result.Value.VerificationState);
        Assert.Null(result.Value.CaseId);
        var status = await world.StatusFor(son.Id)
            .HandleAsync(new GetCaseStatusQuery(caseId));
        Assert.True(status.IsFailure);

        // Nothing pending, a late answer cannot revive it, and
        // the sweep does not annul twice.
        var pending = await world.ListFor(mother.Id)
            .HandleAsync(new ListPendingFamilyVerificationsQuery());
        Assert.Empty(pending.Value.Pending);
        var late = await world.DecideFor(mother.Id).HandleAsync(
            new DecideFamilyMemberVerificationCommand(contributionId, true));
        Assert.True(late.IsFailure);
        Assert.Equal("family_verification.annulled", late.Error.Code);
        var again = await world.Sweep().HandleAsync(
            new AnnulExpiredFamilyVerificationsCommand());
        Assert.Equal(0, again.Value.Annulled);
    }

    [Fact]
    public async Task Annulment_RevertsRaisedNeedNoteUrgencyAndResource()
    {
        var world = new World();
        var mother = world.Person("María");
        var son = world.Person("José");
        var first = await world.CreateFor(mother.Id).HandleAsync(
            FamilyReport(FamilyLink.HouseholdMember,
                needs: [new NeedInput(NeedType.Food, 4, "sin lactosa")]));
        Assert.True(first.IsSuccess);
        var caseId = first.Value.CaseId;

        // The son raises Food 4 -> 6 with his own note, creates
        // Blanket, declares a resource at scene and raises the
        // urgency to Critical.
        var second = await world.CreateFor(son.Id).HandleAsync(
            FamilyReport(FamilyLink.HouseholdMember,
                needs:
                [
                    new NeedInput(NeedType.Food, 6, "sin gluten"),
                    new NeedInput(NeedType.Blanket, 2)
                ],
                lat: 39.50283) with
            {
                Urgency = UrgencyLevel.Critical,
                ResourcesAtScene =
                    [new ResourceAtSceneInput(NeedType.Water, 3)]
            });
        Assert.True(second.IsSuccess);
        var standing = world.Cases.Store[caseId];
        Assert.Equal(6, standing.Needs
            .Single(n => n.Type == NeedType.Food).Quantity);
        Assert.Equal(UrgencyLevel.Critical, standing.Urgency.Level);
        Assert.Single(standing.ResourcesAtScene);

        world.Clock.UtcNow = Now.AddMinutes(31);
        var swept = await world.Sweep().HandleAsync(
            new AnnulExpiredFamilyVerificationsCommand());
        Assert.Equal(1, swept.Value.Annulled);

        // Everything the annulled report summed is reverted:
        // quantity and note back to the family's, created need
        // gone, resource withdrawn, urgency restored.
        var food = standing.Needs.Single(n => n.Type == NeedType.Food);
        Assert.Equal(4, food.Quantity);
        Assert.Equal("sin lactosa", food.Note);
        Assert.DoesNotContain(standing.Needs,
            n => n.Type == NeedType.Blanket);
        Assert.Empty(standing.ResourcesAtScene);
        Assert.Equal(UrgencyLevel.High, standing.Urgency.Level);
    }

    [Fact]
    public async Task AnswerAfterHalfHour_DoesNotReviveReport()
    {
        var (world, mother, son, caseId, contributionId) =
            await PendingWorld();

        // The mother answers, but after the half-hour window:
        // refused, and the sweep still annuls entirely.
        world.Clock.UtcNow = Now.AddMinutes(31);
        var late = await world.DecideFor(mother.Id).HandleAsync(
            new DecideFamilyMemberVerificationCommand(contributionId, true));
        Assert.True(late.IsFailure);
        Assert.Equal("family_verification.annulled", late.Error.Code);
        Assert.False(world.Cases.Store[caseId].IsReporter(son.Id));

        var swept = await world.Sweep().HandleAsync(
            new AnnulExpiredFamilyVerificationsCommand());
        Assert.Equal(1, swept.Value.Annulled);
        Assert.DoesNotContain(world.Cases.Store[caseId].Needs,
            n => n.Type == NeedType.Blanket);
    }

    [Fact]
    public async Task FreshReportAfterAnnulment_AsksAnew()
    {
        var (world, mother, son, caseId, contributionId) =
            await PendingWorld();
        world.Clock.UtcNow = Now.AddMinutes(31);
        await world.Sweep().HandleAsync(
            new AnnulExpiredFamilyVerificationsCommand());

        // A fresh report is a new report: it sums and asks
        // anew, while the annulled one keeps its outcome.
        var fresh = await world.CreateFor(son.Id).HandleAsync(
            FamilyReport(FamilyLink.HouseholdMember,
                needs: [new NeedInput(NeedType.Blanket, 2)],
                lat: 39.50283));
        Assert.True(fresh.IsSuccess);
        Assert.True(fresh.Value.AddedToFamilyReport);
        Assert.True(fresh.Value.FamilyVerificationPending);
        Assert.Equal("pending", fresh.Value.FamilyVerificationState);
        Assert.NotEqual(contributionId, fresh.Value.ContributionId);
        Assert.Contains(world.Cases.Store[caseId].Needs,
            n => n.Type == NeedType.Blanket);
        Assert.Equal(2, world.Events.Published
            .OfType<FamilyMemberVerificationRequested>().Count());

        var annulledResult = await world.ResultFor(son.Id)
            .HandleAsync(new GetFamilyContributionResultQuery(contributionId));
        Assert.Equal("annulled", annulledResult.Value.ResultState);
        var pending = await world.ListFor(mother.Id)
            .HandleAsync(new ListPendingFamilyVerificationsQuery());
        Assert.Single(pending.Value.Pending);
    }

    /// <summary>Simulates losing the atomic claim to a concurrent
    /// decision: the claim never wins and the standing status is
    /// the winner's, read fresh.</summary>
    private sealed class LosingClaimRepository(
        FakeCareCaseRepository inner,
        FamilyMemberVerificationStatus standing) : ICareCaseRepository
    {
        public Task<CareCase?> GetByIdAsync(Guid id,
            CancellationToken cancellationToken = default) =>
            inner.GetByIdAsync(id, cancellationToken);
        public Task<IReadOnlyList<CareCase>> ListActiveAsync(
            CancellationToken cancellationToken = default) =>
            inner.ListActiveAsync(cancellationToken);
        public Task<IReadOnlyList<CareCase>> ListAllAsync(
            CancellationToken cancellationToken = default) =>
            inner.ListAllAsync(cancellationToken);
        public Task AddAsync(CareCase careCase,
            CancellationToken cancellationToken = default) =>
            inner.AddAsync(careCase, cancellationToken);
        public Task<IReadOnlyList<ZonePatternReportRow>>
            ListZonePatternReportsAsync(
                string publicArea, string postalCode,
                DateTimeOffset since,
                CancellationToken cancellationToken = default) =>
            inner.ListZonePatternReportsAsync(
                publicArea, postalCode, since, cancellationToken);
        public Task<CareCase?> GetByExternalContributionIdAsync(
            Guid contributionId,
            CancellationToken cancellationToken = default) =>
            inner.GetByExternalContributionIdAsync(
                contributionId, cancellationToken);
        public Task<IReadOnlyList<CareCase>>
            ListPendingFamilyVerificationsAsync(
                Guid firstReporterActorId,
                CancellationToken cancellationToken = default) =>
            inner.ListPendingFamilyVerificationsAsync(
                firstReporterActorId, cancellationToken);
        public Task<bool> TryClaimFamilyMemberVerificationDecisionAsync(
            Guid contributionId, bool confirmed, Guid decidedByActorId,
            DateTimeOffset now,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
        public Task<FamilyMemberVerificationStatus?>
            GetFamilyMemberVerificationStatusAsync(
                Guid contributionId,
                CancellationToken cancellationToken = default) =>
            Task.FromResult<FamilyMemberVerificationStatus?>(standing);
        public Task<IReadOnlyList<CareCase>>
            ListExpiredPendingFamilyVerificationsAsync(
                DateTimeOffset requestedBefore, int limit,
                CancellationToken cancellationToken = default) =>
            inner.ListExpiredPendingFamilyVerificationsAsync(
                requestedBefore, limit, cancellationToken);
        public Task<bool> TryClaimFamilyMemberVerificationAnnulmentAsync(
            Guid contributionId, DateTimeOffset now,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    private static DecideFamilyMemberVerificationHandler LosingDecideFor(
        World world, Guid actorId,
        FamilyMemberVerificationStatus standing) => new(
        new LosingClaimRepository(world.Cases, standing),
        world.Actors, new FakeUnitOfWork(), world.Events, world.Clock,
        new FakeCurrentActor(actorId, ActorRole.Monitor, Scopes.CasesReport),
        world.Audit);

    [Fact]
    public async Task ConcurrentRejectionWins_LoserConfirmGrantsNoAccess()
    {
        var (world, mother, son, caseId, contributionId) = await PendingWorld();

        // The rejection won the claim elsewhere; this confirmation
        // loses and must grant nothing (Copilot PR #79).
        var loser = await LosingDecideFor(
                world, mother.Id, FamilyMemberVerificationStatus.Rejected)
            .HandleAsync(new DecideFamilyMemberVerificationCommand(
                contributionId, true));

        Assert.True(loser.IsFailure);
        Assert.Equal("family_verification.already_decided", loser.Error.Code);
        Assert.False(world.Cases.Store[caseId].IsReporter(son.Id));
        Assert.DoesNotContain(world.Audit.Store, e => e.Decision
            is CaseUnificationDecision.FamilyMemberVerified
            or CaseUnificationDecision.FamilyMemberVerificationRejected);
        Assert.Empty(
            world.Events.Published.OfType<FamilyMemberVerificationDecided>());
    }

    [Fact]
    public async Task ConcurrentSameDecision_LoserReportsStandingDecision()
    {
        var (world, mother, son, caseId, contributionId) = await PendingWorld();

        // Same answer raced itself: the loser reports the standing
        // confirmation as already decided, without repeating the
        // winner's side effects.
        var loser = await LosingDecideFor(
                world, mother.Id, FamilyMemberVerificationStatus.Confirmed)
            .HandleAsync(new DecideFamilyMemberVerificationCommand(
                contributionId, true));

        Assert.True(loser.IsSuccess);
        Assert.True(loser.Value.AlreadyDecided);
        Assert.Equal("confirmed", loser.Value.Decision);
        Assert.False(world.Cases.Store[caseId].IsReporter(son.Id));
        Assert.Empty(
            world.Events.Published.OfType<FamilyMemberVerificationDecided>());
    }
    [Fact]
    public async Task Annulment_RecalculatesFromBaseline_BothOrders()
    {
        // Copilot PR #83: household Food=4, A raises to 6, B to
        // 8. Annulling in either order leaves the household 4,
        // never a resurrected intermediate quantity.
        foreach (var reverse in new[] { false, true })
        {
            var world = new World();
            var mother = world.Person("María");
            var first = await world.CreateFor(mother.Id).HandleAsync(
                FamilyReport(FamilyLink.HouseholdMember));
            var caseId = first.Value.CaseId;
            var ids = new List<Guid>();
            foreach (var (name, quantity) in new[]
                     { ("José", 6), ("Ana", 8) })
            {
                var member = world.Person(name);
                var report = await world.CreateFor(member.Id)
                    .HandleAsync(FamilyReport(
                        FamilyLink.HouseholdMember,
                        needs: [new NeedInput(
                            NeedType.Food, quantity, "sin gluten")],
                        lat: 39.50283));
                Assert.True(report.IsSuccess);
                ids.Add(report.Value.ContributionId!.Value);
            }
            var standing = world.Cases.Store[caseId];
            Assert.Equal(8, standing.Needs
                .Single(n => n.Type == NeedType.Food).Quantity);
            if (reverse) ids.Reverse();
            foreach (var id in ids)
                Assert.True(standing
                    .AnnulPendingFamilyVerification(
                        id, Now.AddMinutes(31)).IsSuccess);
            var food = standing.Needs
                .Single(n => n.Type == NeedType.Food);
            Assert.Equal(4, food.Quantity);
            // The shared note leaves with the last declaration.
            Assert.Null(food.Note);
        }
    }

    [Fact]
    public async Task Annulment_NeverDeletesHouseholdDeclaredNeed()
    {
        // Pending contributor creates Blanket=2; the household
        // then declares Blanket=3 itself. Annulment recomputes
        // from the household baseline and keeps its need.
        var (world, mother, _, caseId, _) = await PendingWorld();
        var household = await world.CreateFor(mother.Id)
            .HandleAsync(FamilyReport(
                FamilyLink.HouseholdMember,
                needs: [new NeedInput(NeedType.Blanket, 3)],
                lat: 39.50283));
        Assert.True(household.IsSuccess);
        Assert.True(household.Value.Unified);

        world.Clock.UtcNow = Now.AddMinutes(31);
        var swept = await world.Sweep().HandleAsync(
            new AnnulExpiredFamilyVerificationsCommand());
        Assert.Equal(1, swept.Value.Annulled);
        Assert.Equal(3, world.Cases.Store[caseId].Needs
            .Single(n => n.Type == NeedType.Blanket).Quantity);
    }

    [Fact]
    public async Task Annulment_SharedNoteAndUrgencySurvive()
    {
        var world = new World();
        var mother = world.Person("María");
        var first = await world.CreateFor(mother.Id).HandleAsync(
            FamilyReport(FamilyLink.HouseholdMember,
                needs: [new NeedInput(NeedType.Food, 4, "sin lactosa")])
            with { Urgency = UrgencyLevel.Medium });
        var caseId = first.Value.CaseId;
        var ids = new List<Guid>();
        foreach (var (name, urgency) in new[]
                 {
                     ("José", UrgencyLevel.Critical),
                     ("Ana", UrgencyLevel.High)
                 })
        {
            var member = world.Person(name);
            var report = await world.CreateFor(member.Id)
                .HandleAsync(FamilyReport(
                    FamilyLink.HouseholdMember,
                    needs: [new NeedInput(
                        NeedType.Food, 6, "sin gluten")],
                    lat: 39.50283) with { Urgency = urgency });
            ids.Add(report.Value.ContributionId!.Value);
        }
        var standing = world.Cases.Store[caseId];
        Assert.Equal(UrgencyLevel.Critical, standing.Urgency.Level);

        // Annulling the Critical declaration: B's High (declared
        // without raising) and the shared note both survive.
        Assert.True(standing.AnnulPendingFamilyVerification(
            ids[0], Now.AddMinutes(31)).IsSuccess);
        Assert.Equal(UrgencyLevel.High, standing.Urgency.Level);
        Assert.Contains("sin gluten",
            standing.Needs.Single(n => n.Type == NeedType.Food).Note);
        Assert.Contains("sin lactosa",
            standing.Needs.Single(n => n.Type == NeedType.Food).Note);

        Assert.True(standing.AnnulPendingFamilyVerification(
            ids[1], Now.AddMinutes(32)).IsSuccess);
        Assert.Equal(UrgencyLevel.Medium, standing.Urgency.Level);
        Assert.Equal("sin lactosa",
            standing.Needs.Single(n => n.Type == NeedType.Food).Note);
    }

    [Fact]
    public async Task Annulment_WithdrawsProposalsForCancelledNeed()
    {
        var (world, _, son, caseId, _) = await PendingWorld();
        var providerActor = world.Person("Proveedor");
        var provider = Provider.Register(
            providerActor.Id, ProviderKind.Person, "Proveedor").Value;
        var node = provider.AddNode("Benimàmet",
            ServiceArea.Create(
                GeoPoint.Create(39.5028, -0.4186).Value, 10).Value,
            "Calle Ejemplo 1");
        var offer = provider.PublishCapacity(
            node.Id, ResourceType.Blanket, Capacity.Create(5).Value,
            new Schedule(TimeWindow.Create(
                Now.AddHours(-1), Now.AddHours(12)).Value),
            Now, Now.AddHours(12));
        Assert.True(provider.ReserveCapacity(offer.Id, 2).IsSuccess);
        world.Providers.Store[provider.Id] = provider;
        var proposal = Commitment.Propose(
            caseId, provider.Id, offer.Id, 2, Now.AddMinutes(15));
        world.Commitments.Store[proposal.Id] = proposal;

        world.Clock.UtcNow = Now.AddMinutes(31);
        var swept = await world.Sweep().HandleAsync(
            new AnnulExpiredFamilyVerificationsCommand());
        Assert.Equal(1, swept.Value.Annulled);

        // The Blanket requirement was cancelled with the
        // annulled report: the proposal is withdrawn, its
        // capacity released, and accepting it is impossible.
        Assert.Equal(CommitmentStatus.Expired, proposal.Status);
        Assert.Equal(0, provider.CapacityOffers
            .Single(o => o.Id == offer.Id).Capacity.Reserved);
        var accept = new AcceptCommitmentHandler(
            world.Cases, world.Commitments, world.Providers,
            new FakeUnitOfWork(), world.Events, world.Clock,
            new FakeCurrentActor(providerActor.Id, ActorRole.Provider,
                Scopes.CommitmentsRespond));
        var accepted = await accept.HandleAsync(
            new AcceptCommitmentCommand(proposal.Id));
        Assert.True(accepted.IsFailure);
        Assert.False(world.Cases.Store[caseId].IsReporter(son.Id));
    }

    [Fact]
    public async Task FreshReportAfterAnnulment_DoesNotInheritAnnulled()
    {
        var (world, mother, son, caseId, contributionId) =
            await PendingWorld();
        world.Clock.UtcNow = Now.AddMinutes(31);
        await world.Sweep().HandleAsync(
            new AnnulExpiredFamilyVerificationsCommand());

        // Fresh report as neighbour: summed, own state, never
        // the annulled sibling's outcome (Copilot PR #83).
        var fresh = await world.CreateFor(son.Id).HandleAsync(
            FamilyReport(FamilyLink.Neighbor,
                needs: [new NeedInput(NeedType.Transport, 1)],
                lat: 39.50283));
        Assert.True(fresh.IsSuccess);
        var freshResult = await world.ResultFor(son.Id).HandleAsync(
            new GetFamilyContributionResultQuery(
                fresh.Value.ContributionId!.Value));
        Assert.Equal(
            "added_to_family_report", freshResult.Value.ResultState);
        Assert.Equal("not_requested", freshResult.Value.VerificationState);

        // A later confirmed report does not rewrite the old
        // annulled contribution's permanent outcome.
        var again = await world.CreateFor(son.Id).HandleAsync(
            FamilyReport(FamilyLink.HouseholdMember,
                needs: [new NeedInput(NeedType.Blanket, 2)],
                lat: 39.50283));
        var decided = await world.DecideFor(mother.Id).HandleAsync(
            new DecideFamilyMemberVerificationCommand(
                again.Value.ContributionId!.Value, true));
        Assert.True(decided.IsSuccess);
        Assert.True(world.Cases.Store[caseId].IsReporter(son.Id));
        var oldResult = await world.ResultFor(son.Id).HandleAsync(
            new GetFamilyContributionResultQuery(contributionId));
        Assert.Equal("annulled", oldResult.Value.ResultState);
        Assert.Equal("annulled", oldResult.Value.VerificationState);
        Assert.Null(oldResult.Value.CaseId);
    }
}
