using System.Text.Json;
using FluentAssertions;
using NSubstitute;
using VariableCompensation.Application.Abstractions.Persistence;
using VariableCompensation.Application.Evaluation.Models;
using VariableCompensation.Application.Evaluation.Queries;
using VariableCompensation.Application.Hr.Employees.Queries;
using VariableCompensation.Application.Hr.Models;
using VariableCompensation.Domain.Entities.Evaluation;
using VariableCompensation.Domain.Entities.Hr;
using VariableCompensation.Domain.Entities.Lookup;
using VariableCompensation.Domain.Enums;
using VariableCompensation.Testing.Common.Fakes;
using VariableCompensation.Testing.Common.Fixtures;
using EvaluationEntity = VariableCompensation.Domain.Entities.Evaluation.Evaluation;

namespace VariableCompensation.Application.Tests.Evaluation;

/// <summary>
/// While an evaluation is with its evaluator, the employee gets the plan but none of the ratings, on every
/// endpoint that returns them. Everyone else gets them in every status.
/// </summary>
[Trait("Category", "Unit")]
public class RatingVisibilityTests
{
    private const long EvaluationId = 1;
    private const long EmployeeId = 10;
    private const long EvaluatorId = 2;
    private const long ControllerId = 3;

    /// <summary>Every text that belongs to the ratings starts with this, so a response can be searched for it.</summary>
    private const string RatingText = "OCENA";

    private readonly FakeCurrentUserService userService = new();
    private readonly FakeCurrentEmployeeContext employeeContext = new();
    private readonly IEvaluationRepository evaluationRepository = Substitute.For<IEvaluationRepository>();
    private readonly FakeEmployeeRepository employeeRepository = new();

    public static TheoryData<EvaluationStatus> StatusesWithTheEvaluator => [EvaluationStatus.Draft, EvaluationStatus.Returned];

    public static TheoryData<EvaluationStatus> SentStatuses =>
        [EvaluationStatus.Submitted, EvaluationStatus.UnderReview, EvaluationStatus.Approved];

    public static TheoryData<string, long, EvaluationStatus> OtherViewersInEveryStatus
    {
        get
        {
            var data = new TheoryData<string, long, EvaluationStatus>();
            foreach (var status in Enum.GetValues<EvaluationStatus>())
            {
                data.Add(RoleCodes.Evaluator, EvaluatorId, status);
                data.Add(RoleCodes.Controller, ControllerId, status);
                data.Add(RoleCodes.Admin, 99, status);

                // An administrator who is also the employee still works as the administrator.
                data.Add(RoleCodes.Admin, EmployeeId, status);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(StatusesWithTheEvaluator))]
    public async Task Detail_EmployeeBeforeItIsSent_GetsThePlanWithoutTheRatings(EvaluationStatus status)
    {
        this.SignInAs(RoleCodes.Employee, EmployeeId);

        var detail = await this.GetDetailAsync(status);

        ShouldHoldNoRatings(detail);

        // What the employee page shows in this state.
        detail.Status.Should().Be(status.ToString());
        detail.Goals.Select(goal => (goal.Description, goal.Weight)).Should().Equal(("Prvi cilj", 60m), ("Drugi cilj", 40m));
        detail.Conditions.Should().ContainSingle().Which.Description.Should().Be("Uslov");
        detail.Criteria.Should().ContainSingle().Which.Description.Should().Be("Kriterijum");
        detail.ConversationAt.Should().Be(new DateTime(2026, 7, 1, 9, 0, 0, DateTimeKind.Utc));
        detail.EvaluatorComment.Should().Be("Napomena sa razgovora");
        detail.ControllerComment.Should().Be("Dopuniti merila");
        detail.EvaluatorFullName.Should().Be("Jovan Ocenjivač");
        detail.GoalsPlanningComplete.Should().BeTrue();
    }

    [Fact]
    public async Task Detail_EmployeeOfADraftWithUnfulfilledConditions_IsNotToldSo()
    {
        this.SignInAs(RoleCodes.Employee, EmployeeId);

        var detail = await this.GetDetailAsync(EvaluationStatus.Draft, conditionsFulfilled: false);

        ShouldHoldNoRatings(detail);
    }

    [Theory]
    [MemberData(nameof(SentStatuses))]
    public async Task Detail_EmployeeOnceItIsSent_GetsTheRatings(EvaluationStatus status)
    {
        this.SignInAs(RoleCodes.Employee, EmployeeId);

        ShouldHoldTheRatings(await this.GetDetailAsync(status));
    }

    [Theory]
    [MemberData(nameof(OtherViewersInEveryStatus))]
    public async Task Detail_EveryoneElse_GetsTheRatingsInEveryStatus(string role, long employeeId, EvaluationStatus status)
    {
        this.SignInAs(role, employeeId);

        ShouldHoldTheRatings(await this.GetDetailAsync(status));
    }

    [Theory]
    [InlineData(RoleCodes.Evaluator)]
    [InlineData(RoleCodes.Controller)]
    [InlineData(RoleCodes.Payroll)]
    public async Task Detail_OwnEvaluationOpenedInAnotherRole_HoldsNoRatingsEither(string role)
    {
        // Nobody rates or reviews themselves: in any role this is still only the employee's view.
        this.SignInAs(role, EmployeeId);

        ShouldHoldNoRatings(await this.GetDetailAsync(EvaluationStatus.Draft));
    }

    [Theory]
    [MemberData(nameof(StatusesWithTheEvaluator))]
    public async Task List_EmployeeBeforeItIsSent_GetsNoRatings(EvaluationStatus status)
    {
        this.SignInAs(RoleCodes.Employee, EmployeeId);

        var item = await this.GetListItemAsync(status);

        item.OverallAverage.Should().BeNull();
        item.DescriptiveRatingName.Should().BeNull();
        item.HasIncompleteRatings.Should().BeTrue("the list then shows it as not rated yet");
        item.GoalCount.Should().Be(2);
        item.ControllerComment.Should().Be("Dopuniti merila");
    }

    [Theory]
    [MemberData(nameof(SentStatuses))]
    public async Task List_EmployeeOnceItIsSent_GetsTheRatings(EvaluationStatus status)
    {
        this.SignInAs(RoleCodes.Employee, EmployeeId);

        ShouldHoldTheRatings(await this.GetListItemAsync(status));
    }

    [Theory]
    [MemberData(nameof(OtherViewersInEveryStatus))]
    public async Task List_EveryoneElse_GetsTheRatingsInEveryStatus(string role, long employeeId, EvaluationStatus status)
    {
        this.SignInAs(role, employeeId);

        ShouldHoldTheRatings(await this.GetListItemAsync(status));
    }

    [Theory]
    [MemberData(nameof(StatusesWithTheEvaluator))]
    public async Task Benchmarks_EmployeeBeforeItIsSent_HoldNoRatings(EvaluationStatus status)
    {
        this.SignInAs(RoleCodes.Employee, EmployeeId);

        var quarter = await this.GetBenchmarkQuarterAsync(status);

        quarter.Status.Should().Be(status.ToString());
        quarter.EmployeeAverage.Should().BeNull();
        quarter.EmployeeGoalsAverage.Should().BeNull();
        quarter.EmployeeMeasuresAverage.Should().BeNull();
        quarter.DescriptiveRatingName.Should().BeNull();
        quarter.HasIncompleteRatings.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(SentStatuses))]
    public async Task Benchmarks_EmployeeOnceItIsSent_HoldTheRatings(EvaluationStatus status)
    {
        this.SignInAs(RoleCodes.Employee, EmployeeId);

        ShouldHoldTheRatings(await this.GetBenchmarkQuarterAsync(status));
    }

    [Theory]
    [MemberData(nameof(OtherViewersInEveryStatus))]
    public async Task Benchmarks_EveryoneElse_GetsTheRatingsInEveryStatus(string role, long employeeId, EvaluationStatus status)
    {
        this.SignInAs(role, employeeId);

        ShouldHoldTheRatings(await this.GetBenchmarkQuarterAsync(status));
    }

    private static void ShouldHoldNoRatings(EvaluationDetailResponse detail)
    {
        detail.OverallAverage.Should().BeNull();
        detail.GoalsAverage.Should().BeNull();
        detail.MeasuresAverage.Should().BeNull();
        detail.DescriptiveRatingId.Should().BeNull();
        detail.DescriptiveRatingName.Should().BeNull();
        detail.HasIncompleteRatings.Should().BeTrue();
        detail.ConditionsFulfilled.Should().BeTrue();
        detail.ConditionsNotMetComment.Should().BeNull();
        detail.ExcludedFromCompensation.Should().BeFalse();
        detail.Measures.Should().BeEmpty();
        detail.Training.Should().BeNull();
        detail.Goals.Should().HaveCount(2).And.OnlyContain(goal =>
            goal.RatingLevelId == 0 && goal.RatingLevelValue == 0 && goal.RatingLevelLabel == string.Empty && goal.Comment == null);

        // Also catches a rating text in a field added later.
        JsonSerializer.Serialize(detail).Should().NotContain(RatingText);
    }

    private static void ShouldHoldTheRatings(EvaluationDetailResponse detail)
    {
        ShouldHoldTheRatings((EvaluationSummaryResponse)detail);
        detail.GoalsAverage.Should().Be(4m);
        detail.MeasuresAverage.Should().Be(5m);
        detail.DescriptiveRatingId.Should().Be(5);
        detail.ConditionsNotMetComment.Should().Be($"{RatingText} uslovi");
        detail.Goals.Should().HaveCount(2).And.OnlyContain(goal =>
            goal.RatingLevelId == 5 && goal.RatingLevelValue == 4 && goal.Comment == $"{RatingText} cilj");
        detail.Measures.Should().ContainSingle().Which.RatingComment.Should().Be($"{RatingText} merilo");
        detail.Training!.TrainingDescription.Should().Be($"{RatingText} obuka");
        detail.Training.EvaluatorComment.Should().Be($"{RatingText} obuka komentar");
    }

    private static void ShouldHoldTheRatings(EvaluationSummaryResponse item)
    {
        item.OverallAverage.Should().Be(4.5m);
        item.DescriptiveRatingName.Should().Be($"{RatingText} opisna");
        item.HasIncompleteRatings.Should().BeFalse();
    }

    private static void ShouldHoldTheRatings(EmployeeQuarterBenchmarkResponse quarter)
    {
        quarter.EmployeeAverage.Should().Be(4.5m);
        quarter.EmployeeGoalsAverage.Should().Be(4m);
        quarter.EmployeeMeasuresAverage.Should().Be(5m);
        quarter.DescriptiveRatingName.Should().Be($"{RatingText} opisna");
        quarter.HasIncompleteRatings.Should().BeFalse();
    }

    /// <summary>An evaluation with the whole plan and every rating filled in.</summary>
    private static EvaluationEntity RatedEvaluation(EvaluationStatus status, bool conditionsFulfilled)
    {
        var levels = RatingLevelsFixture.Create();
        var evaluation = new EvaluationEntity
        {
            Id = EvaluationId,
            EmployeeId = EmployeeId,
            Employee = RatedEmployee(),
            EvaluatorEmployeeId = EvaluatorId,
            Evaluator = new Employee { Id = EvaluatorId, FirstName = "Jovan", LastName = "Ocenjivač" },
            ControllerEmployeeId = ControllerId,
            Controller = new Employee { Id = ControllerId, FirstName = "Milan", LastName = "Kontroler" },
            Year = 2026,
            Quarter = 3,
            Status = status,
            GoalsAverage = 4m,
            MeasuresAverage = 5m,
            OverallAverage = 4.5m,
            DescriptiveRatingId = 5,
            DescriptiveRating = new DescriptiveRating { Id = 5, Name = $"{RatingText} opisna" },
            ConversationAt = new DateTime(2026, 7, 1, 9, 0, 0, DateTimeKind.Utc),
            EvaluatorComment = "Napomena sa razgovora",
            ControllerComment = "Dopuniti merila",
            ConditionsFulfilled = conditionsFulfilled,
            ConditionsNotMetComment = $"{RatingText} uslovi",
            Conditions = [new EvaluationCondition { Id = 1, Description = "Uslov", SortOrder = 1 }],
            Criteria = [new EvaluationCriterion { Id = 1, Description = "Kriterijum", SortOrder = 1 }],
            Training = new EvaluationTraining
            {
                Id = 1,
                TrainingDescription = $"{RatingText} obuka",
                KnowledgeDescription = $"{RatingText} znanja",
                DevelopmentDescription = $"{RatingText} razvoj",
                EvaluatorComment = $"{RatingText} obuka komentar",
            },
        };
        evaluation.Goals.Add(RatedGoal(1, "Prvi cilj", 60m, levels[4]));
        evaluation.Goals.Add(RatedGoal(2, "Drugi cilj", 40m, levels[4]));
        evaluation.Measures.Add(new EvaluationMeasure
        {
            Id = 1,
            MeasureTypeId = 1,
            MeasureType = new MeasureType { Id = 1, Code = "INITIATIVE", Name = "Inicijativa" },
            RatingLevelId = levels[5].Id,
            RatingLevel = levels[5],
            RatingComment = $"{RatingText} merilo",
            SortOrder = 1,
        });
        return evaluation;
    }

    private static EvaluationGoal RatedGoal(long id, string description, decimal weight, RatingLevel level) => new()
    {
        Id = id,
        Description = description,
        Weight = weight,
        RatingLevelId = level.Id,
        RatingLevel = level,
        Comment = $"{RatingText} cilj",
        SortOrder = (int)id,
    };

    private static Employee RatedEmployee() => new()
    {
        Id = EmployeeId,
        FirstName = "Marko",
        LastName = "Marković",
        EvaluatorEmployeeId = EvaluatorId,
        OrganizationUnit = new OrganizationUnit { Id = 1, Name = "IT" },
        JobPosition = new JobPosition { Id = 1, Name = "Saradnik" },
        IsActive = true,
    };

    private void SignInAs(string role, long employeeId)
    {
        this.userService.Roles = [role];
        this.employeeContext.EmployeeId = employeeId;
    }

    private async Task<EvaluationDetailResponse> GetDetailAsync(EvaluationStatus status, bool conditionsFulfilled = true)
    {
        this.evaluationRepository.FindByIdAsync(EvaluationId, Arg.Any<CancellationToken>())
            .Returns(RatedEvaluation(status, conditionsFulfilled));
        var handler = new GetEvaluationByIdQueryHandler(
            this.evaluationRepository,
            TestAccessServices.Evaluation(this.userService, this.employeeContext));

        var detail = await handler.Handle(new GetEvaluationByIdQuery(EvaluationId), CancellationToken.None);

        return detail!;
    }

    private async Task<EvaluationSummaryResponse> GetListItemAsync(EvaluationStatus status)
    {
        this.evaluationRepository.GetPagedAsync(default, default, default, default, default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs((new[] { RatedEvaluation(status, conditionsFulfilled: true) }, 1));
        var handler = new GetEvaluationsQueryHandler(
            this.evaluationRepository,
            TestAccessServices.Evaluation(this.userService, this.employeeContext));

        var page = await handler.Handle(
            new GetEvaluationsQuery(1, 20, null, null, null, null, null, null, null, null, null),
            CancellationToken.None);

        return page.Items.Should().ContainSingle().Subject;
    }

    private async Task<EmployeeQuarterBenchmarkResponse> GetBenchmarkQuarterAsync(EvaluationStatus status)
    {
        this.employeeRepository.EmployeesById[EmployeeId] = RatedEmployee();
        this.evaluationRepository.GetListByEmployeeIdAsync(EmployeeId, Arg.Any<CancellationToken>())
            .Returns([RatedEvaluation(status, conditionsFulfilled: true)]);
        this.evaluationRepository.GetApprovedBenchmarkAveragesByOrganizationUnitAsync(default, default).ReturnsForAnyArgs([]);
        this.evaluationRepository.GetApprovedBenchmarkAveragesByJobPositionAsync(default, default).ReturnsForAnyArgs([]);
        var settings = new FakeEvaluatorSettingsRepository();
        settings.Store[EvaluatorId] = new EvaluatorSettings { EmployeeId = EvaluatorId, ControllerEmployeeId = ControllerId };
        var handler = new GetEmployeeEvaluationBenchmarksQueryHandler(
            this.employeeRepository,
            this.evaluationRepository,
            TestAccessServices.Employee(this.userService, this.employeeContext, this.employeeRepository, settings),
            TestAccessServices.Evaluation(this.userService, this.employeeContext, this.employeeRepository, settings));

        var result = await handler.Handle(new GetEmployeeEvaluationBenchmarksQuery(EmployeeId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        return result.Value.Quarters.Should().ContainSingle().Subject;
    }
}
