using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using VariableCompensation.Application.Evaluation.Commands;
using VariableCompensation.Domain;
using VariableCompensation.Domain.Enums;
using VariableCompensation.Testing.Common.Builders;
using VariableCompensation.Testing.Common.Fakes;
using VariableCompensation.Testing.Common.Fixtures;

namespace VariableCompensation.Application.Tests.Evaluation.Handlers;

[Trait("Category", "Unit")]
public class ReturnEvaluationsForRevisionCommandHandlerTests
{
    [Fact]
    public async Task Handle_SubmittedAndUnderReview_ReturnsBothWithOneNotification()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(new EvaluationBuilder().WithId(1).WithController(3).WithStatus(EvaluationStatus.Submitted).Build());
        repository.Seed(new EvaluationBuilder().WithId(2).WithController(3).WithStatus(EvaluationStatus.UnderReview).Build());
        var notifications = new FakeEvaluationNotificationService();

        var result = await CreateHandler(repository, notifications).Handle(
            new ReturnEvaluationsForRevisionCommand(
                [new EvaluationVersionReference(1, 1), new EvaluationVersionReference(2, 1)],
                " Raspodela ne odgovara "),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.ReturnedCount.Should().Be(2);
        repository.Store[1].Status.Should().Be(EvaluationStatus.Returned);
        repository.Store[2].Status.Should().Be(EvaluationStatus.Returned);
        repository.Store[2].ControllerComment.Should().Be("Raspodela ne odgovara");
        notifications.Calls.Should().Equal("returned-many:1,2:Raspodela ne odgovara");
    }

    [Fact]
    public async Task Handle_SameEvaluationTwice_ReturnsItOnce()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(new EvaluationBuilder().WithId(1).WithController(3).WithStatus(EvaluationStatus.Submitted).Build());

        var result = await CreateHandler(repository).Handle(
            new ReturnEvaluationsForRevisionCommand(
                [new EvaluationVersionReference(1, 1), new EvaluationVersionReference(1, 1)],
                "Raspodela ne odgovara"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.ReturnedCount.Should().Be(1);
    }

    [Fact]
    public async Task Handle_ApprovedAmongThem_FailsWithoutNotifying()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(new EvaluationBuilder().WithId(1).WithController(3).WithStatus(EvaluationStatus.Approved).Build());
        var notifications = new FakeEvaluationNotificationService();

        var result = await CreateHandler(repository, notifications).Handle(
            new ReturnEvaluationsForRevisionCommand([new EvaluationVersionReference(1, 1)], "Raspodela ne odgovara"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        repository.Store[1].Status.Should().Be(EvaluationStatus.Approved);
        notifications.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_StaleVersion_ReturnsConflict()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(new EvaluationBuilder().WithId(1).WithController(3).WithStatus(EvaluationStatus.Submitted).Build());

        var result = await CreateHandler(repository).Handle(
            new ReturnEvaluationsForRevisionCommand([new EvaluationVersionReference(1, 7)], "Raspodela ne odgovara"),
            CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.EvaluationVersionConflict);
        repository.Store[1].Status.Should().Be(EvaluationStatus.Submitted);
    }

    [Fact]
    public async Task Handle_AnotherControllersEvaluation_IsRefused()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(new EvaluationBuilder().WithId(1).WithController(9).WithStatus(EvaluationStatus.Submitted).Build());

        var result = await CreateHandler(repository).Handle(
            new ReturnEvaluationsForRevisionCommand([new EvaluationVersionReference(1, 1)], "Raspodela ne odgovara"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        repository.Store[1].Status.Should().Be(EvaluationStatus.Submitted);
    }

    [Fact]
    public async Task Handle_NoEvaluations_ReturnsError()
    {
        var result = await CreateHandler(new FakeEvaluationRepository()).Handle(
            new ReturnEvaluationsForRevisionCommand([], "Raspodela ne odgovara"),
            CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.EvaluationsToReturnRequired);
    }

    [Fact]
    public async Task Handle_EmptyComment_ReturnsError()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(new EvaluationBuilder().WithId(1).WithController(3).WithStatus(EvaluationStatus.Submitted).Build());

        var result = await CreateHandler(repository).Handle(
            new ReturnEvaluationsForRevisionCommand([new EvaluationVersionReference(1, 1)], "  "),
            CancellationToken.None);

        result.Error.Should().Be(ErrorCodes.RevisionCommentRequired);
        repository.Store[1].Status.Should().Be(EvaluationStatus.Submitted);
    }

    private static ReturnEvaluationsForRevisionCommandHandler CreateHandler(
        FakeEvaluationRepository repository,
        FakeEvaluationNotificationService? notifications = null)
    {
        var userService = FakeCurrentUserService.AsController();
        var employeeContext = new FakeCurrentEmployeeContext { EmployeeId = 3 };
        return new ReturnEvaluationsForRevisionCommandHandler(
            repository,
            new FakeEmployeeRepository(),
            userService,
            TestAccessServices.Evaluation(userService, employeeContext),
            notifications ?? new FakeEvaluationNotificationService(),
            NullLogger<ReturnEvaluationsForRevisionCommandHandler>.Instance);
    }
}
