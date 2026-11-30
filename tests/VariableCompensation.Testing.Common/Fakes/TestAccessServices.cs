using VariableCompensation.Application.Abstractions.Auth;
using VariableCompensation.Application.Abstractions.Persistence;
using VariableCompensation.Application.Evaluation.Services;
using VariableCompensation.Application.Hr.Services;

namespace VariableCompensation.Testing.Common.Fakes;

/// <summary>
/// Access services for handler tests. Without repositories nobody supervises anyone, so only the people assigned
/// to an evaluation, the employee and admins get through.
/// </summary>
public static class TestAccessServices
{
    public static EvaluationAccessService Evaluation(
        ICurrentUserService currentUserService,
        ICurrentEmployeeContext currentEmployeeContext,
        IEmployeeRepository? employeeRepository = null,
        IEvaluatorSettingsRepository? evaluatorSettingsRepository = null) =>
        new(
            currentUserService,
            currentEmployeeContext,
            Employee(currentUserService, currentEmployeeContext, employeeRepository, evaluatorSettingsRepository));

    public static EmployeeAccessService Employee(
        ICurrentUserService currentUserService,
        ICurrentEmployeeContext currentEmployeeContext,
        IEmployeeRepository? employeeRepository = null,
        IEvaluatorSettingsRepository? evaluatorSettingsRepository = null) =>
        new(
            currentUserService,
            currentEmployeeContext,
            new ControllerSupervisionService(
                evaluatorSettingsRepository ?? new FakeEvaluatorSettingsRepository(),
                employeeRepository ?? new FakeEmployeeRepository()));
}
