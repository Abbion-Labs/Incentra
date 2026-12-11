using EvaluationEntity = VariableCompensation.Domain.Entities.Evaluation.Evaluation;
using VariableCompensation.Domain.Entities.Compensation;
using VariableCompensation.Domain.Entities.Hr;

namespace VariableCompensation.Application.Compensation.Services;

public sealed class CompensationCalculationService
{
    public const string FormulaVersion = "v3-salary";

    public sealed class EmployeeCalculationInput
    {
        public required Employee Employee { get; init; }

        public required IReadOnlyList<EvaluationEntity> Evaluations { get; init; }

        public decimal GoalsAverage { get; init; }

        public decimal MeasuresAverage { get; init; }

        public decimal OverallAverage { get; init; }

        public decimal FixedSalary { get; init; }

        public decimal Ponder { get; init; }
    }

    public sealed class EmployeeCalculationOutput
    {
        public required EmployeeCalculationInput Input { get; init; }

        public decimal ZScore { get; init; }

        public decimal NormalizedZScore { get; init; }

        public decimal NormalizedSalary { get; init; }

        public decimal CompensationWithoutSalary { get; init; }

        public decimal Aq { get; init; }

        public decimal NetCompensation { get; init; }

        public decimal QuarterlyCompensation { get; init; }

        public decimal MonthlyCompensation { get; init; }

        public decimal CompensationPercent { get; init; }
    }

    public (EmployeeCalculationInput? Input, string? SkipReason) BuildEmployeeInput(
        Employee employee,
        IReadOnlyList<EvaluationEntity> evaluations,
        VariableCompensationParameters parameters,
        bool requireAllQuarters,
        decimal fixedSalary)
    {
        if (evaluations.Count == 0)
        {
            return (null, $"Employee {employee.FullName} has no approved evaluations.");
        }

        var eligible = evaluations.Where(e => !e.ExcludedFromCompensation).ToList();
        if (eligible.Count == 0)
        {
            return (null, $"Employee {employee.FullName} has no evaluations that count toward variable compensation.");
        }

        if (requireAllQuarters && eligible.Count < 4)
        {
            return (null, $"Employee {employee.FullName} is missing valid quarterly evaluations for compensation ({eligible.Count}/4).");
        }

        if (fixedSalary <= 0)
        {
            return (null, $"Employee {employee.FullName} has no configured salary.");
        }

        var goalsAverage = eligible.Average(e => e.GoalsAverage!.Value);
        var measuresAverage = eligible.Average(e => e.MeasuresAverage!.Value);
        var overallAverage = eligible.Average(e => e.OverallAverage!.Value);
        var ponder = CalculatePonder(overallAverage, parameters);

        return (new EmployeeCalculationInput
        {
            Employee = employee,
            Evaluations = eligible,
            GoalsAverage = Math.Round(goalsAverage, 4),
            MeasuresAverage = Math.Round(measuresAverage, 4),
            OverallAverage = Math.Round(overallAverage, 4),
            FixedSalary = fixedSalary,
            Ponder = Math.Round(ponder, 6)
        }, null);
    }

    public static decimal CalculatePonder(
        decimal overallAverage,
        VariableCompensationParameters parameters)
    {
        var difference = overallAverage - parameters.AcceptablePerformanceRating;

        if (overallAverage > parameters.AcceptablePerformanceRating)
        {
            return (decimal)Math.Pow((double)difference, (double)parameters.Exponent);
        }

        if (!parameters.AllowNegativeVariable)
        {
            return 0m;
        }

        if (difference < 0)
        {
            return -(decimal)Math.Pow((double)Math.Abs(difference), (double)parameters.Exponent);
        }

        return difference == 0
            ? 0m
            : (decimal)Math.Pow((double)difference, (double)parameters.Exponent);
    }

    public IReadOnlyList<EmployeeCalculationOutput> DistributePool(
        IReadOnlyList<EmployeeCalculationInput> inputs,
        VariableCompensationParameters parameters)
    {
        if (inputs.Count == 0)
        {
            return Array.Empty<EmployeeCalculationOutput>();
        }

        var salaries = inputs.Select(i => i.FixedSalary).ToList();
        var meanSalary = salaries.Average();
        var standardDeviation = CalculateStandardDeviation(salaries, meanSalary);
        var maxSalary = salaries.Max();
        var maxDeviation = maxSalary - meanSalary;

        var ponders = inputs.Select(i => i.Ponder).ToList();
        var ponderSum = ponders.Sum();

        var intermediate = inputs.Select((input, index) =>
        {
            var deviation = input.FixedSalary - meanSalary;
            return new
            {
                Input = input,
                ZScore = standardDeviation > 0 ? Math.Round(deviation / standardDeviation, 6) : 0m,

                // The z-score over the highest one. The standard deviation cancels out, so the share of the pool
                // does not pick up the rounding of the stored z-scores.
                NormalizedZScore = maxDeviation > 0 ? deviation / maxDeviation : 0m,
                NormalizedSalary = maxSalary > 0 ? Math.Round(input.FixedSalary / maxSalary, 6) : 0m,
                CompensationWithoutSalary = ponderSum != 0
                    ? Math.Round(parameters.MonetaryPool * input.Ponder / ponderSum, 2)
                    : 0m
            };
        }).ToList();

        var withAq = intermediate.Select(item =>
        {
            var aq = item.Input.Ponder * (1m + item.NormalizedZScore * parameters.DependencyWeight);
            return new
            {
                item.Input,
                item.ZScore,
                NormalizedZScore = Math.Round(item.NormalizedZScore, 6),
                item.NormalizedSalary,
                item.CompensationWithoutSalary,
                Aq = Math.Round(aq, 6)
            };
        }).ToList();

        var aqSum = withAq.Sum(x => x.Aq);

        return withAq.Select(item =>
        {
            var net = aqSum != 0
                ? Math.Round(item.Aq / aqSum * parameters.MonetaryPool, 2)
                : 0m;
            var monthly = Math.Round(net / 12m, 2);
            var compensationPercent = item.Input.FixedSalary > 0
                ? Math.Round(monthly / item.Input.FixedSalary, 6)
                : 0m;

            return new EmployeeCalculationOutput
            {
                Input = item.Input,
                ZScore = item.ZScore,
                NormalizedZScore = item.NormalizedZScore,
                NormalizedSalary = item.NormalizedSalary,
                CompensationWithoutSalary = item.CompensationWithoutSalary,
                Aq = item.Aq,
                NetCompensation = net,
                QuarterlyCompensation = Math.Round(net / 4m, 2),
                MonthlyCompensation = monthly,
                CompensationPercent = compensationPercent
            };
        }).ToList();
    }

    private static decimal CalculateStandardDeviation(IReadOnlyList<decimal> values, decimal mean)
    {
        if (values.Count == 0)
        {
            return 0m;
        }

        var variance = values.Sum(v => (v - mean) * (v - mean)) / values.Count;
        return (decimal)Math.Sqrt((double)variance);
    }
}
