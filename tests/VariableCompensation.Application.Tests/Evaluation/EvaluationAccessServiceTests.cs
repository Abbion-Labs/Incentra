using FluentAssertions;
using VariableCompensation.Application.Evaluation.Services;
using VariableCompensation.Domain;
using VariableCompensation.Domain.Entities.Hr;
using VariableCompensation.Domain.Enums;
using VariableCompensation.Testing.Common.Builders;
using VariableCompensation.Testing.Common.Fakes;
using EvaluationEntity = VariableCompensation.Domain.Entities.Evaluation.Evaluation;

namespace VariableCompensation.Application.Tests.Evaluation;

[Trait("Category", "Unit")]
public class EvaluationAccessServiceTests
{
    private const long EmployeeId = 10;
    private const long PreviousEvaluatorId = 4;
    private const long PreviousControllerId = 5;
    private const long CurrentEvaluatorId = 6;
    private const long CurrentControllerId = 7;

    private readonly FakeCurrentUserService userService = new();
    private readonly FakeCurrentEmployeeContext employeeContext = new();
    private readonly FakeEmployeeRepository employeeRepository = new();
    private readonly FakeEvaluatorSettingsRepository evaluatorSettingsRepository = new();
    private readonly EvaluationAccessService service;

    public EvaluationAccessServiceTests()
    {
        this.service = TestAccessServices.Evaluation(
            this.userService,
            this.employeeContext,
            this.employeeRepository,
            this.evaluatorSettingsRepository);
    }

    [Fact]
    public async Task EnsureCanViewAsync_EmployeesCurrentEvaluator_ReadsButCannotEditTheirPredecessorsEvaluation()
    {
        this.userService.Roles = [RoleCodes.Evaluator];
        this.employeeContext.EmployeeId = CurrentEvaluatorId;
        var evaluation = this.EvaluationLeftWithPreviousAssignees(EvaluationStatus.Approved);

        var view = await this.service.EnsureCanViewAsync(evaluation, CancellationToken.None);
        var edit = await this.service.EnsureCanEditDraftAsync(evaluation, CancellationToken.None);

        view.IsSuccess.Should().BeTrue();
        edit.Error.Should().Be(ErrorCodes.EvaluatorOnlyOwnAssigned);
    }

    [Fact]
    public async Task EnsureCanViewAsync_ControllerOfTheCurrentEvaluator_ReadsButCannotReviewTheirPredecessorsEvaluation()
    {
        this.userService.Roles = [RoleCodes.Controller];
        this.employeeContext.EmployeeId = CurrentControllerId;
        var evaluation = this.EvaluationLeftWithPreviousAssignees(EvaluationStatus.Submitted);

        var view = await this.service.EnsureCanViewAsync(evaluation, CancellationToken.None);
        var review = await this.service.EnsureCanReviewAsync(evaluation, CancellationToken.None);

        view.IsSuccess.Should().BeTrue();
        review.Error.Should().Be(ErrorCodes.ControllerOnlyOwnAssigned);
    }

    [Fact]
    public async Task EnsureCanViewAsync_EvaluatorOfSomeoneElse_Fails()
    {
        this.userService.Roles = [RoleCodes.Evaluator];
        this.employeeContext.EmployeeId = 99;
        var evaluation = this.EvaluationLeftWithPreviousAssignees(EvaluationStatus.Approved);

        var result = await this.service.EnsureCanViewAsync(evaluation, CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.EvaluationAccessDenied);
    }

    [Fact]
    public async Task EnsureCanViewAsync_CurrentEvaluatorInEmployeeSession_Fails()
    {
        // The session works in one role only: as an employee they read nobody else's evaluations.
        this.userService.Roles = [RoleCodes.Employee];
        this.employeeContext.EmployeeId = CurrentEvaluatorId;
        var evaluation = this.EvaluationLeftWithPreviousAssignees(EvaluationStatus.Approved);

        var result = await this.service.EnsureCanViewAsync(evaluation, CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.EvaluationAccessDenied);
    }

    [Fact]
    public async Task EnsureCanViewAsync_Admin_AlwaysSucceeds()
    {
        this.userService.Roles = [RoleCodes.Admin];
        var evaluation = new EvaluationBuilder().Build();

        var result = await this.service.EnsureCanViewAsync(evaluation, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task EnsureCanEditDraftAsync_Admin_Fails()
    {
        this.userService.Roles = [RoleCodes.Admin];
        this.employeeContext.EmployeeId = 2;

        var result = await this.service.EnsureCanEditDraftAsync(new EvaluationBuilder().WithEvaluator(2).Build(), CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.EvaluatorOnlyEditDraft);
    }

    [Fact]
    public async Task EnsureCanReviewAsync_Admin_Fails()
    {
        this.userService.Roles = [RoleCodes.Admin];
        this.employeeContext.EmployeeId = 3;

        var result = await this.service.EnsureCanReviewAsync(new EvaluationBuilder().WithController(3).Build(), CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.ControllerOnlyReview);
    }

    [Fact]
    public async Task EnsureCanReviewAsync_ControllerOwnEvaluation_Fails()
    {
        this.userService.Roles = [RoleCodes.Controller];
        this.employeeContext.EmployeeId = 3;
        var evaluation = new EvaluationBuilder().WithEmployee(3).WithController(3).Build();

        var result = await this.service.EnsureCanReviewAsync(evaluation, CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.ControllerOwnEvaluation);
    }

    [Fact]
    public async Task EnsureCanViewAsync_EmployeeOwnEvaluation_Succeeds()
    {
        this.userService.Roles = [RoleCodes.Employee];
        this.employeeContext.EmployeeId = 10;
        var evaluation = new EvaluationBuilder().WithEmployee(10).Build();

        var result = await this.service.EnsureCanViewAsync(evaluation, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task EnsureCanViewAsync_EmployeeOtherEvaluation_Fails()
    {
        this.userService.Roles = [RoleCodes.Employee];
        this.employeeContext.EmployeeId = 10;
        var evaluation = new EvaluationBuilder().WithEmployee(99).Build();

        var result = await this.service.EnsureCanViewAsync(evaluation, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ErrorCodes.EvaluationAccessDenied);
    }

    [Fact]
    public async Task EnsureCanEditDraftAsync_EvaluatorNotAssigned_Fails()
    {
        this.userService.Roles = [RoleCodes.Evaluator];
        this.employeeContext.EmployeeId = 2;
        var evaluation = new EvaluationBuilder().WithEvaluator(99).Build();

        var result = await this.service.EnsureCanEditDraftAsync(evaluation, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ErrorCodes.EvaluatorOnlyOwnAssigned);
    }

    [Fact]
    public async Task EnsureCanReviewAsync_ControllerNotAssigned_Fails()
    {
        this.userService.Roles = [RoleCodes.Controller];
        this.employeeContext.EmployeeId = 3;
        var evaluation = new EvaluationBuilder().WithController(99).Build();

        var result = await this.service.EnsureCanReviewAsync(evaluation, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ErrorCodes.ControllerOnlyOwnAssigned);
    }

    [Theory]
    [InlineData(RoleCodes.Evaluator, 2)]
    [InlineData(RoleCodes.Controller, 3)]
    [InlineData(RoleCodes.Admin, null)]
    public async Task EnsureCanViewHistoryAsync_ThoseWhoRateReviewOrAdminister_Succeeds(string role, int? employeeId)
    {
        this.userService.Roles = [role];
        this.employeeContext.EmployeeId = employeeId;
        var evaluation = new EvaluationBuilder().WithEmployee(10).WithEvaluator(2).WithController(3).Build();

        var result = await this.service.EnsureCanViewHistoryAsync(evaluation, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(RoleCodes.Employee)]
    [InlineData(RoleCodes.Evaluator)]
    [InlineData(RoleCodes.Controller)]
    [InlineData(RoleCodes.Admin)]
    public async Task EnsureCanViewHistoryAsync_RatedEmployee_FailsInEveryRole(string role)
    {
        this.userService.Roles = [role];
        this.employeeContext.EmployeeId = 10;
        var evaluation = new EvaluationBuilder().WithEmployee(10).Build();

        var result = await this.service.EnsureCanViewHistoryAsync(evaluation, CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.EvaluationAccessDenied);
    }

    [Theory]
    [InlineData(RoleCodes.Payroll, 2)]
    [InlineData(RoleCodes.Employee, 2)]
    [InlineData(RoleCodes.Evaluator, 99)]
    public async Task EnsureCanViewHistoryAsync_EveryoneElse_Fails(string role, int employeeId)
    {
        this.userService.Roles = [role];
        this.employeeContext.EmployeeId = employeeId;
        var evaluation = new EvaluationBuilder().WithEmployee(10).WithEvaluator(2).WithController(3).Build();

        var result = await this.service.EnsureCanViewHistoryAsync(evaluation, CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.EvaluationAccessDenied);
    }

    [Fact]
    public async Task EnsureCanViewAsync_UserWithoutEmployee_Fails()
    {
        this.userService.Roles = [RoleCodes.Employee];
        this.employeeContext.EmployeeId = null;
        var evaluation = new EvaluationBuilder().Build();

        var result = await this.service.EnsureCanViewAsync(evaluation, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ErrorCodes.UserNotLinkedToEmployee);
    }

    [Fact]
    public async Task ResolveListFiltersAsync_Evaluator_ScopesToSelf()
    {
        this.userService.Roles = [RoleCodes.Evaluator];
        this.employeeContext.EmployeeId = 2;

        var (employeeId, evaluatorEmployeeId, controllerEmployeeId) =
            await this.service.ResolveListFiltersAsync(10, null, null, CancellationToken.None);

        employeeId.Should().Be(10);
        evaluatorEmployeeId.Should().Be(2);
        controllerEmployeeId.Should().BeNull();
    }

    [Fact]
    public async Task ResolveListFiltersAsync_Controller_ScopesToSelf()
    {
        this.userService.Roles = [RoleCodes.Controller];
        this.employeeContext.EmployeeId = 3;

        var (_, evaluatorEmployeeId, controllerEmployeeId) =
            await this.service.ResolveListFiltersAsync(null, 2, null, CancellationToken.None);

        evaluatorEmployeeId.Should().Be(2);
        controllerEmployeeId.Should().Be(3);
    }

    [Fact]
    public async Task ResolveListFiltersAsync_PayrollOnly_SeesNoEvaluations()
    {
        this.userService.Roles = [RoleCodes.Payroll];
        this.employeeContext.EmployeeId = 5;

        var (employeeId, _, _) =
            await this.service.ResolveListFiltersAsync(null, null, null, CancellationToken.None);

        employeeId.Should().Be(-1);
    }

    [Theory]
    [InlineData(RoleCodes.Employee, 7L, null, null)]
    [InlineData(RoleCodes.Evaluator, 10L, 7L, null)]
    [InlineData(RoleCodes.Controller, 10L, 2L, 7L)]
    public async Task ResolveListFiltersAsync_ScopesToTheRoleOfTheSession(
        string sessionRole,
        long? expectedEmployeeId,
        long? expectedEvaluatorEmployeeId,
        long? expectedControllerEmployeeId)
    {
        this.userService.Roles = [sessionRole];
        this.employeeContext.EmployeeId = 7;

        var filters = await this.service.ResolveListFiltersAsync(10, 2, null, CancellationToken.None);

        filters.Should().Be((expectedEmployeeId, expectedEvaluatorEmployeeId, expectedControllerEmployeeId));
    }

    [Fact]
    public async Task ResolveListFiltersAsync_AdminSession_SeesEverything()
    {
        this.userService.Roles = [RoleCodes.Admin];
        this.employeeContext.EmployeeId = 7;

        var filters = await this.service.ResolveListFiltersAsync(10, 2, 3, CancellationToken.None);

        filters.Should().Be(((long?)10, (long?)2, (long?)3));
    }

    /// <summary>
    /// The employee has a new evaluator, who reports to a new controller; the evaluation stayed with the
    /// previous pair.
    /// </summary>
    private EvaluationEntity EvaluationLeftWithPreviousAssignees(EvaluationStatus status)
    {
        var employee = new Employee { Id = EmployeeId, EvaluatorEmployeeId = CurrentEvaluatorId, IsActive = true };
        this.employeeRepository.EmployeesById[EmployeeId] = employee;
        this.evaluatorSettingsRepository.Store[CurrentEvaluatorId] = new EvaluatorSettings
        {
            EmployeeId = CurrentEvaluatorId,
            ControllerEmployeeId = CurrentControllerId,
        };

        var evaluation = new EvaluationBuilder()
            .WithEmployee(EmployeeId)
            .WithEvaluator(PreviousEvaluatorId)
            .WithController(PreviousControllerId)
            .WithStatus(status)
            .Build();
        evaluation.Employee = employee;
        return evaluation;
    }
}
