namespace VariableCompensation.Application.Analytics.Models;

public sealed class EvaluatorAnalyticsResponse
{
    public long EvaluatorEmployeeId { get; init; }

    public string EvaluatorFullName { get; init; } = string.Empty;

    public short Year { get; init; }

    public short PreviousYear { get; init; }

    public int SubordinateCount { get; init; }

    public int RatedEvaluationsThisYear { get; init; }

    public IReadOnlyList<DescriptiveRatingDistributionItem> DistributionThisYear { get; init; } = [];

    public IReadOnlyList<DescriptiveRatingComparisonItem> RatingComparison { get; init; } = [];

    public OverallStatsComparison OverallStats { get; init; } = new();
}

public sealed class DescriptiveRatingDistributionItem
{
    public long DescriptiveRatingId { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public int Count { get; init; }

    public decimal Percentage { get; init; }

    public int SortOrder { get; init; }
}

public sealed class DescriptiveRatingComparisonItem
{
    public long DescriptiveRatingId { get; init; }

    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// The previous year's evaluations with this rating, by status. The chart adds up the statuses the user picks
    /// and works out the shares from them, so changing the pick needs no new request.
    /// </summary>
    public IReadOnlyList<EvaluationStatusCountItem> PreviousYearCountsByStatus { get; init; } = [];

    /// <summary>This year's evaluations with this rating, by status.</summary>
    public IReadOnlyList<EvaluationStatusCountItem> ThisYearCountsByStatus { get; init; } = [];

    /// <summary>Recommended share of this rating, in percent; the same for both years.</summary>
    public decimal RecommendedPercentage { get; init; }

    public int SortOrder { get; init; }
}

public sealed class EvaluationStatusCountItem
{
    public string Status { get; init; } = string.Empty;

    public int Count { get; init; }
}

public sealed class OverallStatsComparison
{
    public EvaluatorPeriodStats SelectedYear { get; init; } = new();

    public EvaluatorPeriodStats AllYears { get; init; } = new();
}

public sealed class EvaluatorPeriodStats
{
    public decimal? Average { get; init; }

    public decimal? Median { get; init; }

    public decimal? Variance { get; init; }
}
