export interface CompensationPreviewParams {
  acceptablePerformanceRating: number;
  dependencyWeight: number;
  exponent: number;
  allowNegativeVariable: boolean;
  referenceSalary: number;
}

export interface CompensationPreviewPoint {
  rating: number;
  annualVariable: number;
  monthlyVariable: number;
}

function calculatePonder(
  overallAverage: number,
  acceptablePerformanceRating: number,
  exponent: number,
  allowNegativeVariable: boolean,
): number {
  const difference = overallAverage - acceptablePerformanceRating;

  if (overallAverage > acceptablePerformanceRating) {
    return difference ** exponent;
  }

  if (!allowNegativeVariable) {
    return 0;
  }

  if (difference < 0) {
    return -(Math.abs(difference) ** exponent);
  }

  return difference === 0 ? 0 : difference ** exponent;
}

function distributePool(
  inputs: Array<{ rating: number; salary: number; ponder: number }>,
  monetaryPool: number,
  dependencyWeight: number,
): Array<{ rating: number; annualVariable: number; monthlyVariable: number }> {
  if (inputs.length === 0) return [];

  const salaries = inputs.map((input) => input.salary);
  const meanSalary =
    salaries.reduce((sum, value) => sum + value, 0) / salaries.length;
  const maxDeviation = Math.max(...salaries) - meanSalary;

  const withAq = inputs.map((input) => {
    const normalizedZ =
      maxDeviation > 0 ? (input.salary - meanSalary) / maxDeviation : 0;
    return { input, aq: input.ponder * (1 + normalizedZ * dependencyWeight) };
  });

  const aqSum = withAq.reduce((sum, item) => sum + item.aq, 0);

  return withAq.map((item) => {
    const annualVariable = aqSum !== 0 ? (item.aq / aqSum) * monetaryPool : 0;
    return {
      rating: item.input.rating,
      annualVariable,
      monthlyVariable: annualVariable / 12,
    };
  });
}

export function previewCompensationByRating(
  params: CompensationPreviewParams,
): CompensationPreviewPoint[] {
  const ratings = [1, 2, 3, 4, 5] as const;
  /** Skala grafikona: godišnja referentna zarada (mesečna zarada × 12) */
  const previewPool = params.referenceSalary * 12;

  const peerInputs = ratings
    .map((rating) => ({
      rating,
      salary: params.referenceSalary,
      ponder: calculatePonder(
        rating,
        params.acceptablePerformanceRating,
        params.exponent,
        params.allowNegativeVariable,
      ),
    }))
    .filter(
      (input) =>
        input.ponder !== 0 ||
        input.rating >= params.acceptablePerformanceRating,
    );

  const distributed = distributePool(
    peerInputs,
    previewPool,
    params.dependencyWeight,
  );

  return ratings.map((targetRating) => {
    if (
      !params.allowNegativeVariable &&
      targetRating < params.acceptablePerformanceRating
    ) {
      return { rating: targetRating, annualVariable: 0, monthlyVariable: 0 };
    }

    const ponder = calculatePonder(
      targetRating,
      params.acceptablePerformanceRating,
      params.exponent,
      params.allowNegativeVariable,
    );

    if (ponder === 0 && targetRating < params.acceptablePerformanceRating) {
      return { rating: targetRating, annualVariable: 0, monthlyVariable: 0 };
    }

    const match = distributed.find((item) => item.rating === targetRating);
    return (
      match ?? { rating: targetRating, annualVariable: 0, monthlyVariable: 0 }
    );
  });
}
