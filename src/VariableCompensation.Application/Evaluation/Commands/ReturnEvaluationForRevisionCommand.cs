using CSharpFunctionalExtensions;
using MediatR;
using Microsoft.Extensions.Logging;
using VariableCompensation.Application.Abstractions.Auth;
using VariableCompensation.Application.Abstractions.Notifications;
using VariableCompensation.Application.Abstractions.Persistence;
using VariableCompensation.Application.Evaluation.Models;
using VariableCompensation.Application.Evaluation.Services;
using VariableCompensation.Domain;

namespace VariableCompensation.Application.Evaluation.Commands;

public sealed record ReturnEvaluationForRevisionCommand(long Id, int Version, string RevisionComment)
    : IRequest<Result<EvaluationDetailResponse>>;

public sealed class ReturnEvaluationForRevisionCommandHandler : IRequestHandler<ReturnEvaluationForRevisionCommand, Result<EvaluationDetailResponse>>
{
    private readonly IEvaluationRepository evaluationRepository;
    private readonly IEmployeeRepository employeeRepository;
    private readonly ICurrentUserService currentUserService;
    private readonly EvaluationAccessService evaluationAccessService;
    private readonly IEvaluationNotificationService notificationService;
    private readonly ILogger<ReturnEvaluationForRevisionCommandHandler> logger;

    public ReturnEvaluationForRevisionCommandHandler(
        IEvaluationRepository evaluationRepository,
        IEmployeeRepository employeeRepository,
        ICurrentUserService currentUserService,
        EvaluationAccessService evaluationAccessService,
        IEvaluationNotificationService notificationService,
        ILogger<ReturnEvaluationForRevisionCommandHandler> logger)
    {
        this.evaluationRepository = evaluationRepository;
        this.employeeRepository = employeeRepository;
        this.currentUserService = currentUserService;
        this.evaluationAccessService = evaluationAccessService;
        this.notificationService = notificationService;
        this.logger = logger;
    }

    public async Task<Result<EvaluationDetailResponse>> Handle(ReturnEvaluationForRevisionCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RevisionComment))
        {
            return Result.Failure<EvaluationDetailResponse>(ErrorCodes.RevisionCommentRequired);
        }

        var entity = await this.evaluationRepository.FindByIdForUpdateAsync(request.Id, cancellationToken);
        if (entity is null)
        {
            return Result.Failure<EvaluationDetailResponse>(ErrorCodes.EvaluationNotFound);
        }

        var revisionComment = request.RevisionComment.Trim();
        var returned = await EvaluationRevisionReturn.ApplyAsync(
            entity,
            request.Version,
            revisionComment,
            this.evaluationAccessService,
            this.currentUserService,
            this.employeeRepository,
            this.evaluationRepository,
            cancellationToken);
        if (returned.IsFailure)
        {
            return Result.Failure<EvaluationDetailResponse>(returned.Error);
        }

        await this.evaluationRepository.SaveChangesAsync(cancellationToken);

        try
        {
            await this.notificationService.NotifyReturnedForRevisionAsync(entity.Id, revisionComment, cancellationToken);
        }
        catch (Exception ex)
        {
            this.logger.LogError(ex, "Failed to send return notification for evaluation {EvaluationId}", entity.Id);
        }

        var updated = await this.evaluationRepository.FindByIdAsync(entity.Id, cancellationToken);
        return Result.Success(EvaluationMappings.ToDetail(updated!));
    }
}

public sealed record EvaluationVersionReference(long Id, int Version);

/// <summary>
/// Returns several evaluations for revision at once, all with the same comment: for a controller who finds
/// something wrong in an evaluator's analytics. Either every evaluation goes back or none does.
/// </summary>
public sealed record ReturnEvaluationsForRevisionCommand(
    IReadOnlyList<EvaluationVersionReference> Evaluations,
    string RevisionComment) : IRequest<Result<ReturnEvaluationsForRevisionResponse>>;

public sealed record ReturnEvaluationsForRevisionResponse(int ReturnedCount);

public sealed class ReturnEvaluationsForRevisionCommandHandler
    : IRequestHandler<ReturnEvaluationsForRevisionCommand, Result<ReturnEvaluationsForRevisionResponse>>
{
    private readonly IEvaluationRepository evaluationRepository;
    private readonly IEmployeeRepository employeeRepository;
    private readonly ICurrentUserService currentUserService;
    private readonly EvaluationAccessService evaluationAccessService;
    private readonly IEvaluationNotificationService notificationService;
    private readonly ILogger<ReturnEvaluationsForRevisionCommandHandler> logger;

    public ReturnEvaluationsForRevisionCommandHandler(
        IEvaluationRepository evaluationRepository,
        IEmployeeRepository employeeRepository,
        ICurrentUserService currentUserService,
        EvaluationAccessService evaluationAccessService,
        IEvaluationNotificationService notificationService,
        ILogger<ReturnEvaluationsForRevisionCommandHandler> logger)
    {
        this.evaluationRepository = evaluationRepository;
        this.employeeRepository = employeeRepository;
        this.currentUserService = currentUserService;
        this.evaluationAccessService = evaluationAccessService;
        this.notificationService = notificationService;
        this.logger = logger;
    }

    public async Task<Result<ReturnEvaluationsForRevisionResponse>> Handle(
        ReturnEvaluationsForRevisionCommand request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RevisionComment))
        {
            return Result.Failure<ReturnEvaluationsForRevisionResponse>(ErrorCodes.RevisionCommentRequired);
        }

        var references = (request.Evaluations ?? []).DistinctBy(reference => reference.Id).ToList();
        if (references.Count == 0)
        {
            return Result.Failure<ReturnEvaluationsForRevisionResponse>(ErrorCodes.EvaluationsToReturnRequired);
        }

        var revisionComment = request.RevisionComment.Trim();
        var returnedIds = new List<long>(references.Count);
        foreach (var reference in references)
        {
            var entity = await this.evaluationRepository.FindByIdForUpdateAsync(reference.Id, cancellationToken);
            if (entity is null)
            {
                return Result.Failure<ReturnEvaluationsForRevisionResponse>(ErrorCodes.EvaluationNotFound);
            }

            // Nothing is saved until every evaluation has gone through, so one that changed in the meantime or
            // cannot be returned leaves all of them as they were.
            var returned = await EvaluationRevisionReturn.ApplyAsync(
                entity,
                reference.Version,
                revisionComment,
                this.evaluationAccessService,
                this.currentUserService,
                this.employeeRepository,
                this.evaluationRepository,
                cancellationToken);
            if (returned.IsFailure)
            {
                return Result.Failure<ReturnEvaluationsForRevisionResponse>(returned.Error);
            }

            returnedIds.Add(entity.Id);
        }

        await this.evaluationRepository.SaveChangesAsync(cancellationToken);

        try
        {
            await this.notificationService.NotifyManyReturnedForRevisionAsync(returnedIds, revisionComment, cancellationToken);
        }
        catch (Exception ex)
        {
            this.logger.LogError(ex, "Failed to send return notifications for {Count} evaluations", returnedIds.Count);
        }

        return Result.Success(new ReturnEvaluationsForRevisionResponse(returnedIds.Count));
    }
}

/// <summary>
/// One evaluation, loaded for update, going back to its evaluator with the controller's comment. The caller saves.
/// </summary>
internal static class EvaluationRevisionReturn
{
    public static async Task<Result> ApplyAsync(
        Domain.Entities.Evaluation.Evaluation entity,
        int expectedVersion,
        string revisionComment,
        EvaluationAccessService evaluationAccessService,
        ICurrentUserService currentUserService,
        IEmployeeRepository employeeRepository,
        IEvaluationRepository evaluationRepository,
        CancellationToken cancellationToken)
    {
        if (entity.Version != expectedVersion)
        {
            return Result.Failure(ErrorCodes.EvaluationVersionConflict);
        }

        var reviewAccess = await evaluationAccessService.EnsureCanReviewAsync(entity, cancellationToken);
        if (reviewAccess.IsFailure)
        {
            return reviewAccess;
        }

        var userId = currentUserService.UserId ?? 0;
        EvaluationWorkflow.StartReviewIfSubmitted(entity, userId, currentUserService.ActiveRole);

        if (!EvaluationWorkflow.TryGetNextStatus(entity.Status, EvaluationWorkflowAction.ReturnForRevision, out var next, out var error))
        {
            return Result.Failure(error!);
        }

        var from = entity.Status;
        entity.ControllerComment = revisionComment;
        EvaluationWorkflow.ApplyTransition(entity, from, next, userId, currentUserService.ActiveRole, revisionComment);
        entity.UpdatedByUserId = currentUserService.UserId;

        // Written by an evaluator who has since handed the employee over: the revision is for whoever rates the
        // employee now.
        var employee = await employeeRepository.FindByIdWithEvaluatorAsync(entity.EmployeeId, cancellationToken);
        if (employee?.EvaluatorEmployeeId is { } currentEvaluatorId && currentEvaluatorId != entity.EvaluatorEmployeeId)
        {
            var controllerId = await evaluationRepository.GetControllerEmployeeIdAsync(currentEvaluatorId, cancellationToken);
            EvaluationReassignment.Assign(entity, currentEvaluatorId, controllerId);
        }

        return Result.Success();
    }
}
