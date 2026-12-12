using CSharpFunctionalExtensions;
using EvaluationEntity = VariableCompensation.Domain.Entities.Evaluation.Evaluation;
using VariableCompensation.Application.Abstractions.Auth;
using VariableCompensation.Application.Hr.Services;
using VariableCompensation.Domain;
using VariableCompensation.Domain.Enums;

namespace VariableCompensation.Application.Evaluation.Services;

public sealed class EvaluationAccessService
{
    private readonly ICurrentUserService currentUserService;
    private readonly ICurrentEmployeeContext currentEmployeeContext;
    private readonly EmployeeAccessService employeeAccessService;

    public EvaluationAccessService(
        ICurrentUserService currentUserService,
        ICurrentEmployeeContext currentEmployeeContext,
        EmployeeAccessService employeeAccessService)
    {
        this.currentUserService = currentUserService;
        this.currentEmployeeContext = currentEmployeeContext;
        this.employeeAccessService = employeeAccessService;
    }

    /// <summary>
    /// Narrows an evaluation list to what the user may see in the role their
    /// session works in. The token carries only that role.
    /// </summary>
    public async Task<(long? EmployeeId, long? EvaluatorEmployeeId, long? ControllerEmployeeId)> ResolveListFiltersAsync(
        long? employeeId,
        long? evaluatorEmployeeId,
        long? controllerEmployeeId,
        CancellationToken cancellationToken)
    {
        if (this.currentUserService.IsAdmin)
        {
            return (employeeId, evaluatorEmployeeId, controllerEmployeeId);
        }

        var currentEmployeeId = await this.currentEmployeeContext.GetEmployeeIdAsync(cancellationToken);
        if (currentEmployeeId is null)
        {
            return (-1, -1, -1);
        }

        return this.currentUserService.ActiveRole switch
        {
            RoleCodes.Employee => (currentEmployeeId, null, null),
            RoleCodes.Evaluator => (employeeId, currentEmployeeId, null),
            RoleCodes.Controller => (employeeId, evaluatorEmployeeId, currentEmployeeId),
            _ => (-1, -1, -1),
        };
    }

    public async Task<Result> EnsureCanViewAsync(EvaluationEntity evaluation, CancellationToken cancellationToken)
    {
        if (this.currentUserService.IsAdmin)
        {
            return Result.Success();
        }

        var currentEmployeeId = await this.currentEmployeeContext.GetEmployeeIdAsync(cancellationToken);
        if (currentEmployeeId is null)
        {
            return Result.Failure(ErrorCodes.UserNotLinkedToEmployee);
        }

        if (evaluation.EmployeeId == currentEmployeeId ||
            evaluation.EvaluatorEmployeeId == currentEmployeeId ||
            evaluation.ControllerEmployeeId == currentEmployeeId)
        {
            return Result.Success();
        }

        // Approved and submitted evaluations stay with the evaluator and controller who had them (see
        // EvaluationReassignment). Whoever took the employee over sees all of them on the employee's page and
        // may read them; working on them stays with the ones assigned.
        if (evaluation.Employee is not null &&
            (await this.employeeAccessService.EnsureCanViewAsync(evaluation.Employee, cancellationToken)).IsSuccess)
        {
            return Result.Success();
        }

        return Result.Failure(ErrorCodes.EvaluationAccessDenied);
    }

    /// <summary>
    /// Whether the user may read the evaluation, but not its ratings yet: it is their own and still with the
    /// evaluator. Nobody rates or reviews themselves, so the role of the session does not matter, except for an
    /// administrator, who sees everything.
    /// </summary>
    public async Task<bool> AreRatingsHiddenAsync(EvaluationEntity evaluation, CancellationToken cancellationToken) =>
        !this.currentUserService.IsAdmin &&
        EvaluationWorkflow.CanEdit(evaluation.Status) &&
        evaluation.EmployeeId == await this.currentEmployeeContext.GetEmployeeIdAsync(cancellationToken);

    /// <summary>
    /// Earlier versions are for those who rate, review or administer. They hold ratings the evaluator was still
    /// working on, so the rated employee does not read them in any role.
    /// </summary>
    public async Task<Result> EnsureCanViewHistoryAsync(EvaluationEntity evaluation, CancellationToken cancellationToken)
    {
        if (!this.currentUserService.IsAdmin &&
            !this.currentUserService.IsInRole(RoleCodes.Evaluator) &&
            !this.currentUserService.IsInRole(RoleCodes.Controller))
        {
            return Result.Failure(ErrorCodes.EvaluationAccessDenied);
        }

        if (evaluation.EmployeeId == await this.currentEmployeeContext.GetEmployeeIdAsync(cancellationToken))
        {
            return Result.Failure(ErrorCodes.EvaluationAccessDenied);
        }

        return await this.EnsureCanViewAsync(evaluation, cancellationToken);
    }

    /// <summary>
    /// Only the assigned evaluator works on a draft. An administrator can look at evaluations but takes no part
    /// in rating or reviewing them.
    /// </summary>
    public async Task<Result> EnsureCanEditDraftAsync(EvaluationEntity evaluation, CancellationToken cancellationToken)
    {
        if (!this.currentUserService.IsInRole(RoleCodes.Evaluator))
        {
            return Result.Failure(ErrorCodes.EvaluatorOnlyEditDraft);
        }

        var currentEmployeeId = await this.currentEmployeeContext.GetEmployeeIdAsync(cancellationToken);
        if (currentEmployeeId is null)
        {
            return Result.Failure(ErrorCodes.UserNotLinkedToEmployee);
        }

        if (evaluation.EvaluatorEmployeeId != currentEmployeeId)
        {
            return Result.Failure(ErrorCodes.EvaluatorOnlyOwnAssigned);
        }

        return Result.Success();
    }

    public Task<Result> EnsureCanSubmitAsync(EvaluationEntity evaluation, CancellationToken cancellationToken) =>
        this.EnsureCanEditDraftAsync(evaluation, cancellationToken);

    /// <summary>Only the assigned controller reviews, and never an evaluation of their own.</summary>
    public async Task<Result> EnsureCanReviewAsync(EvaluationEntity evaluation, CancellationToken cancellationToken)
    {
        if (!this.currentUserService.IsInRole(RoleCodes.Controller))
        {
            return Result.Failure(ErrorCodes.ControllerOnlyReview);
        }

        var currentEmployeeId = await this.currentEmployeeContext.GetEmployeeIdAsync(cancellationToken);
        if (currentEmployeeId is null)
        {
            return Result.Failure(ErrorCodes.UserNotLinkedToEmployee);
        }

        if (evaluation.ControllerEmployeeId != currentEmployeeId)
        {
            return Result.Failure(ErrorCodes.ControllerOnlyOwnAssigned);
        }

        if (evaluation.EmployeeId == currentEmployeeId)
        {
            return Result.Failure(ErrorCodes.ControllerOwnEvaluation);
        }

        return Result.Success();
    }

    public async Task<Result> EnsureCanCreateForEmployeeAsync(long employeeEvaluatorId, CancellationToken cancellationToken)
    {
        if (!this.currentUserService.IsInRole(RoleCodes.Evaluator))
        {
            return Result.Failure(ErrorCodes.EvaluatorOnlyCreate);
        }

        var currentEmployeeId = await this.currentEmployeeContext.GetEmployeeIdAsync(cancellationToken);
        if (currentEmployeeId is null)
        {
            return Result.Failure(ErrorCodes.UserNotLinkedToEmployee);
        }

        if (employeeEvaluatorId != currentEmployeeId)
        {
            return Result.Failure(ErrorCodes.EvaluatorOnlyCreateAssigned);
        }

        return Result.Success();
    }
}
