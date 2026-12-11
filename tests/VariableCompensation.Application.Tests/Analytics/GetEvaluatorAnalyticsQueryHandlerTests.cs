using FluentAssertions;
using NSubstitute;
using VariableCompensation.Application.Abstractions.Persistence;
using VariableCompensation.Application.Analytics.Models;
using VariableCompensation.Application.Analytics.Queries;
using VariableCompensation.Application.Hr.Services;
using VariableCompensation.Domain;
using VariableCompensation.Domain.Entities.Hr;
using VariableCompensation.Domain.Enums;
using VariableCompensation.Testing.Common.Fakes;

namespace VariableCompensation.Application.Tests.Analytics;

[Trait("Category", "Unit")]
public class GetEvaluatorAnalyticsQueryHandlerTests
{
    private const long CurrentEmployeeId = 3;
    private const long SupervisedEvaluatorId = 2;

    private readonly IAnalyticsRepository analyticsRepository = Substitute.For<IAnalyticsRepository>();
    private readonly IDescriptiveRatingRepository descriptiveRatingRepository = Substitute.For<IDescriptiveRatingRepository>();
    private readonly IEmployeeRepository employeeRepository = Substitute.For<IEmployeeRepository>();
    private readonly IEvaluatorSettingsRepository evaluatorSettingsRepository = Substitute.For<IEvaluatorSettingsRepository>();
    private readonly FakeCurrentUserService userService = new() { Roles = [RoleCodes.Controller] };
    private readonly GetEvaluatorAnalyticsQueryHandler handler;

    public GetEvaluatorAnalyticsQueryHandlerTests()
    {
        this.evaluatorSettingsRepository.FindByEmployeeIdAsync(SupervisedEvaluatorId, Arg.Any<CancellationToken>())
            .Returns(new EvaluatorSettings { EmployeeId = SupervisedEvaluatorId, ControllerEmployeeId = CurrentEmployeeId });

        this.handler = new GetEvaluatorAnalyticsQueryHandler(
            this.analyticsRepository,
            this.employeeRepository,
            this.descriptiveRatingRepository,
            this.userService,
            new FakeCurrentEmployeeContext { EmployeeId = CurrentEmployeeId },
            new ControllerSupervisionService(this.evaluatorSettingsRepository, this.employeeRepository));
    }

    [Fact]
    public async Task Handle_EvaluatorSession_CannotOpenAnotherEvaluator()
    {
        this.userService.Roles = [RoleCodes.Evaluator];

        var result = await this.handler.Handle(
            new GetEvaluatorAnalyticsQuery(2026, SupervisedEvaluatorId),
            CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.EvaluatorOwnAnalyticsOnly);
    }

    [Fact]
    public async Task Handle_ControllerSession_OpensASupervisedEvaluator()
    {
        this.userService.Roles = [RoleCodes.Controller];

        var result = await this.handler.Handle(
            new GetEvaluatorAnalyticsQuery(2026, SupervisedEvaluatorId),
            CancellationToken.None);

        // The access check passed: the handler went on to load the evaluator,
        // whom this test does not set up.
        result.Error.Should().Be(ErrorCodes.EvaluatorNotFound);
        await this.employeeRepository.Received(1).FindByIdAsync(SupervisedEvaluatorId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ControllerSession_CannotOpenAnUnsupervisedEvaluator()
    {
        this.userService.Roles = [RoleCodes.Controller];

        var result = await this.handler.Handle(
            new GetEvaluatorAnalyticsQuery(2026, 99),
            CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.ControllerDoesNotSuperviseEvaluator);
    }

    [Fact]
    public async Task Handle_AdminSession_OpensAnyEvaluator()
    {
        this.userService.Roles = [RoleCodes.Admin];

        var result = await this.handler.Handle(
            new GetEvaluatorAnalyticsQuery(2026, 99),
            CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.EvaluatorNotFound);
    }

    [Fact]
    public async Task Handle_SplitsTheComparisonByStatus()
    {
        this.userService.Roles = [RoleCodes.Admin];
        this.employeeRepository.FindByIdAsync(SupervisedEvaluatorId, Arg.Any<CancellationToken>())
            .Returns(new Employee { Id = SupervisedEvaluatorId, FirstName = "Ana", LastName = "Anić" });
        this.analyticsRepository.GetDescriptiveRatingCountsByEvaluatorAsync(SupervisedEvaluatorId, 2026, Arg.Any<CancellationToken>())
            .Returns(
            [
                Rating(1, "GOOD", (EvaluationStatus.Approved, 10), (EvaluationStatus.Submitted, 5), (EvaluationStatus.Returned, 2)),
                Rating(2, "EXCEEDS", (EvaluationStatus.UnderReview, 5)),
            ]);
        this.analyticsRepository.GetDescriptiveRatingCountsByEvaluatorAsync(SupervisedEvaluatorId, 2025, Arg.Any<CancellationToken>())
            .Returns([Rating(1, "GOOD", (EvaluationStatus.Approved, 30)), Rating(2, "EXCEEDS")]);
        this.descriptiveRatingRepository.GetRecommendedShareByCodeAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, decimal> { ["GOOD"] = 0.70m, ["EXCEEDS"] = 0.30m });

        var result = await this.handler.Handle(
            new GetEvaluatorAnalyticsQuery(2026, SupervisedEvaluatorId),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var good = result.Value.RatingComparison.Single(x => x.Code == "GOOD");
        good.ThisYearCountsByStatus.Should().BeEquivalentTo(
            [
                new EvaluationStatusCountItem { Status = "Submitted", Count = 5 },
                new EvaluationStatusCountItem { Status = "Approved", Count = 10 },
                new EvaluationStatusCountItem { Status = "Returned", Count = 2 },
            ],
            options => options.WithStrictOrdering());
        good.PreviousYearCountsByStatus.Should().BeEquivalentTo(
            [new EvaluationStatusCountItem { Status = "Approved", Count = 30 }]);
        good.RecommendedPercentage.Should().Be(70m);
        result.Value.RatingComparison.Single(x => x.Code == "EXCEEDS").PreviousYearCountsByStatus.Should().BeEmpty();

        // The distribution of the year counts every sent evaluation; returned ones wait for the evaluator again.
        result.Value.RatedEvaluationsThisYear.Should().Be(20);
        var goodThisYear = result.Value.DistributionThisYear.Single(x => x.Code == "GOOD");
        goodThisYear.Count.Should().Be(15);
        goodThisYear.Percentage.Should().Be(75m);
    }

    [Fact]
    public void RecommendedPercentages_ScaleSharesThatDoNotAddUpToAHundredPercent()
    {
        // 60% + 60%: read as half and half.
        var percentages = GetEvaluatorAnalyticsQueryHandler.BuildRecommendedPercentages(
            Ratings("GOOD", "EXCEEDS"),
            new Dictionary<string, decimal> { ["GOOD"] = 0.60m, ["EXCEEDS"] = 0.60m });

        percentages.Should().Equal(new Dictionary<long, decimal> { [1] = 50m, [2] = 50m });
    }

    [Fact]
    public void RecommendedPercentages_DoNotNeedRatedEvaluations()
    {
        // No evaluation rated yet: the recommended line is still drawn.
        var percentages = GetEvaluatorAnalyticsQueryHandler.BuildRecommendedPercentages(
            Ratings("MEETS", "GOOD", "EXCEEDS"),
            new Dictionary<string, decimal> { ["MEETS"] = 0.25m, ["GOOD"] = 0.45m, ["EXCEEDS"] = 0.30m });

        percentages.Should().Equal(new Dictionary<long, decimal> { [1] = 25m, [2] = 45m, [3] = 30m });
    }

    [Fact]
    public void RecommendedPercentages_AreZeroWithoutRecommendedShares()
    {
        var percentages = GetEvaluatorAnalyticsQueryHandler.BuildRecommendedPercentages(
            Ratings("GOOD"),
            new Dictionary<string, decimal>());

        percentages.Should().Equal(new Dictionary<long, decimal> { [1] = 0m });
    }

    private static IReadOnlyList<DescriptiveRatingCountRow> Ratings(params string[] codes) =>
        codes.Select((code, i) => Rating(i + 1, code)).ToList();

    private static DescriptiveRatingCountRow Rating(
        long id,
        string code,
        params (EvaluationStatus Status, int Count)[] counts) =>
        new(id, code, code, (int)id, counts.ToDictionary(x => x.Status, x => x.Count));
}
