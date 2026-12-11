using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VariableCompensation.Application.Notifications;
using VariableCompensation.Domain.Entities.Hr;
using VariableCompensation.Domain.Entities.Identity;
using VariableCompensation.Domain.Enums;
using VariableCompensation.Testing.Common.Builders;
using VariableCompensation.Testing.Common.Fakes;

namespace VariableCompensation.Application.Tests.Notifications;

[Trait("Category", "Unit")]
public class EvaluationNotificationServiceTests
{
    [Fact]
    public async Task NotifySubmittedForReview_WhenNotificationsDisabled_DoesNotSendEmail()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(new EvaluationBuilder()
            .WithId(1)
            .WithEvaluator(2)
            .WithController(3)
            .Build());

        var userRepository = new FakeUserRepository();
        userRepository.Users[10] = new User
        {
            Id = 10,
            Email = "controller@local.dev",
            Employee = new Employee { Id = 3, UserId = 10 },
        };

        var emailSender = new FakeEmailSender();
        var service = CreateService(repository, userRepository, emailSender);

        await service.NotifySubmittedForReviewAsync(1, CancellationToken.None);

        emailSender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task NotifySubmittedForReview_WhenNotificationsEnabled_SendsEmailToController()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(new EvaluationBuilder()
            .WithId(1)
            .WithEvaluator(2)
            .WithController(3)
            .Build());

        var userRepository = new FakeUserRepository();
        var controllerUser = new User
        {
            Id = 10,
            Email = "controller@local.dev",
            Employee = new Employee { Id = 3, UserId = 10 },
        };
        controllerUser.SetEmailNotificationsEnabled(true);
        userRepository.Users[10] = controllerUser;

        var emailSender = new FakeEmailSender();
        var service = CreateService(repository, userRepository, emailSender);

        await service.NotifySubmittedForReviewAsync(1, CancellationToken.None);

        emailSender.Sent.Should().ContainSingle();
        emailSender.Sent[0].To.Should().Be("controller@local.dev");
        emailSender.Sent[0].Subject.Should().Be("Nova ocena na pregled");
    }

    [Fact]
    public async Task NotifyApproved_WhenNoLinkedUser_DoesNotSendEmail()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(new EvaluationBuilder()
            .WithId(1)
            .WithEvaluator(2)
            .WithController(3)
            .Build());

        var emailSender = new FakeEmailSender();
        var service = CreateService(repository, new FakeUserRepository(), emailSender);

        await service.NotifyApprovedAsync(1, CancellationToken.None);

        emailSender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task NotifyManyReturned_OneEvaluator_SendsOneEmailListingEveryEvaluation()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(Returned(1, evaluatorId: 2, quarter: 1));
        repository.Seed(Returned(2, evaluatorId: 2, quarter: 2));
        var emailSender = new FakeEmailSender();
        var service = CreateService(repository, UsersWithEvaluator(notificationsEnabled: true), emailSender);

        await service.NotifyManyReturnedForRevisionAsync([1, 2], "Proverite <ocene>", CancellationToken.None);

        emailSender.Sent.Should().ContainSingle();
        var (to, subject, body) = emailSender.Sent[0];
        to.Should().Be("evaluator@local.dev");
        subject.Should().Be("Ocene vraćene na doradu");
        body.Should().Contain("/evaluator/evaluations/1\"").And.Contain("/evaluator/evaluations/2\"");
        body.Should().Contain("Q1/2026").And.Contain("Q2/2026");
        body.Should().Contain("Proverite &lt;ocene&gt;");
    }

    [Fact]
    public async Task NotifyManyReturned_OneEvaluationForAnEvaluator_SendsTheUsualEmail()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(Returned(1, evaluatorId: 2, quarter: 1));
        repository.Seed(Returned(2, evaluatorId: 4, quarter: 1));
        var emailSender = new FakeEmailSender();
        var service = CreateService(repository, UsersWithEvaluator(notificationsEnabled: true), emailSender);

        await service.NotifyManyReturnedForRevisionAsync([1, 2], "Proverite ocene", CancellationToken.None);

        // The other evaluator has no account, so only one email goes out, the one for a single evaluation.
        emailSender.Sent.Should().ContainSingle()
            .Which.Subject.Should().Be("Ocena vraćena na doradu");
    }

    [Fact]
    public async Task NotifyManyReturned_WhenNotificationsDisabled_DoesNotSendEmail()
    {
        var repository = new FakeEvaluationRepository();
        repository.Seed(Returned(1, evaluatorId: 2, quarter: 1));
        repository.Seed(Returned(2, evaluatorId: 2, quarter: 2));
        var emailSender = new FakeEmailSender();
        var service = CreateService(repository, UsersWithEvaluator(notificationsEnabled: false), emailSender);

        await service.NotifyManyReturnedForRevisionAsync([1, 2], "Proverite ocene", CancellationToken.None);

        emailSender.Sent.Should().BeEmpty();
    }

    private static Domain.Entities.Evaluation.Evaluation Returned(long id, long evaluatorId, byte quarter) =>
        new EvaluationBuilder()
            .WithId(id)
            .WithEvaluator(evaluatorId)
            .WithController(3)
            .WithYearQuarter(2026, quarter)
            .WithStatus(EvaluationStatus.Returned)
            .Build();

    private static FakeUserRepository UsersWithEvaluator(bool notificationsEnabled)
    {
        var userRepository = new FakeUserRepository();
        var evaluatorUser = new User
        {
            Id = 11,
            Email = "evaluator@local.dev",
            Employee = new Employee { Id = 2, UserId = 11 },
        };
        evaluatorUser.SetEmailNotificationsEnabled(notificationsEnabled);
        userRepository.Users[11] = evaluatorUser;
        return userRepository;
    }

    private static EvaluationNotificationService CreateService(
        FakeEvaluationRepository evaluationRepository,
        FakeUserRepository userRepository,
        FakeEmailSender emailSender) =>
        new(
            evaluationRepository,
            userRepository,
            emailSender,
            Options.Create(new EmailNotificationSettings { FrontendBaseUrl = "http://localhost:5173" }),
            NullLogger<EvaluationNotificationService>.Instance);
}
