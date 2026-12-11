import { describe, expect, it } from 'vitest';
import {
  PREVIEW_EQUAL_SHARE,
  previewCompensationByRating,
  previewCompensationBySalary,
} from './compensationPreview';

const params = {
  acceptablePerformanceRating: 2.5,
  dependencyWeight: 1,
  exponent: 1.5,
  allowNegativeVariable: false,
  referenceSalary: 100000,
};

describe('previewCompensationByRating', () => {
  it('shares out a yearly reference salary among the ratings above the threshold', () => {
    const preview = previewCompensationByRating(params);

    expect(preview.map((point) => point.rating)).toEqual([1, 2, 3, 4, 5]);
    expect(preview[0].annualVariable).toBe(0);
    expect(preview[1].annualVariable).toBe(0);
    // Ponderi 0,5^1,5, 1,5^1,5 i 2,5^1,5 od ukupno 6,1435; fond je 100.000 × 12.
    expect(preview[2].annualVariable).toBeCloseTo(69058.82, 1);
    expect(preview[3].annualVariable).toBeCloseTo(358840.14, 1);
    expect(preview[4].annualVariable).toBeCloseTo(772101.04, 1);
    expect(
      preview.reduce((sum, point) => sum + point.annualVariable, 0),
    ).toBeCloseTo(1200000, 6);
    expect(preview[4].monthlyVariable).toBeCloseTo(
      preview[4].annualVariable / 12,
      6,
    );
  });

  it('scales with the reference salary', () => {
    const base = previewCompensationByRating(params);
    const doubled = previewCompensationByRating({
      ...params,
      referenceSalary: 200000,
    });

    doubled.forEach((point, index) =>
      expect(point.annualVariable).toBeCloseTo(
        base[index].annualVariable * 2,
        6,
      ),
    );
  });
});

describe('previewCompensationBySalary', () => {
  it.each([
    [0, [30000, 30000, 30000, 30000, 30000]],
    [0.5, [22500, 28125, 33750, 39375, 45000]],
    [1, [15000, 26250, 37500, 48750, 60000]],
    [2, [0, 22500, 45000, 67500, 90000]],
    // Obračun bi najnižoj zaradi dao -30.000; grafikon se zaustavlja na nuli.
    [4, [0, 15000, 60000, 105000, 150000]],
  ])(
    'spreads the same rating by salary with dependency weight %s',
    (dependencyWeight, monthly) => {
      const preview = previewCompensationBySalary(dependencyWeight);

      expect(preview.map((point) => point.salary)).toEqual([
        50000, 100000, 150000, 200000, 250000,
      ]);
      preview.forEach((point, index) => {
        expect(point.monthlyVariable).toBeCloseTo(monthly[index], 6);
        expect(point.annualVariable).toBeCloseTo(monthly[index] * 12, 6);
      });
    },
  );

  it('keeps the average at the share everybody gets when the salary has no effect', () => {
    const employees = [5, 4, 3, 2, 1];
    const average =
      previewCompensationBySalary(0.37).reduce(
        (sum, point, index) => sum + point.monthlyVariable * employees[index],
        0,
      ) / 15;

    expect(PREVIEW_EQUAL_SHARE).toBe(30000);
    expect(average).toBeCloseTo(PREVIEW_EQUAL_SHARE, 6);
  });
});
