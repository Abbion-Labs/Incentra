export interface CompensationPreviewParams {
  acceptablePerformanceRating: number;
  dependencyWeight: number;
  exponent: number;
  allowNegativeVariable: boolean;
  referenceSalary: number;
}

interface VariableAmounts {
  annualVariable: number;
  monthlyVariable: number;
}

export interface CompensationPreviewPoint extends VariableAmounts {
  rating: number;
}

export interface CompensationSalaryPreviewPoint extends VariableAmounts {
  salary: number;
}

/**
 * Jedinica u prikazu „Po zaradi“: stalan primer, isti za svaku jedinicu. Manjih
 * zarada ima više, pa je prosek bliži najmanjoj nego najvećoj. Kada bi svaka
 * zarada bila po jedna, najmanja bi već sa ponderom 1 ostala bez varijabile.
 */
const PREVIEW_UNIT = [
  { salary: 50000, employees: 5 },
  { salary: 100000, employees: 4 },
  { salary: 150000, employees: 3 },
  { salary: 200000, employees: 2 },
  { salary: 250000, employees: 1 },
];

/** Mesečna varijabila svakog zaposlenog iz primera kada zarada ne bi uticala. */
export const PREVIEW_EQUAL_SHARE = 30000;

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

function distributePool<T extends { salary: number; ponder: number }>(
  inputs: T[],
  monetaryPool: number,
  dependencyWeight: number,
): Array<T & VariableAmounts> {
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
      ...item.input,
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

/**
 * Ista ocena, različite zarade: pokazuje samo uticaj pondera zavisnosti, i to
 * iznos jednog zaposlenog za svaku zaradu. Ocena se skraćuje u raspodeli, pa
 * svi dobijaju ponder 1.
 *
 * Uz veliki ponder zavisnosti obračun maloj zaradi daje negativan iznos. Ovde
 * se on prikazuje kao 0, a ostali iznosi ostaju kao u obračunu.
 */
export function previewCompensationBySalary(
  dependencyWeight: number,
): CompensationSalaryPreviewPoint[] {
  const employees = PREVIEW_UNIT.flatMap(({ salary, employees: count }) =>
    Array.from({ length: count }, () => ({ salary, ponder: 1 })),
  );
  const distributed = distributePool(
    employees,
    PREVIEW_EQUAL_SHARE * 12 * employees.length,
    dependencyWeight,
  );

  return PREVIEW_UNIT.map(({ salary }) => {
    const match = distributed.find((item) => item.salary === salary);
    return {
      salary,
      annualVariable: Math.max(0, match?.annualVariable ?? 0),
      monthlyVariable: Math.max(0, match?.monthlyVariable ?? 0),
    };
  });
}
