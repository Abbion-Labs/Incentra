import { describe, expect, it } from 'vitest';
import type { DescriptiveRatingComparisonItem } from '../api/types';
import { COMPARISON_STATUSES, buildRatingShares } from './ratingShares';

function rating(
  id: number,
  code: string,
  previous: Record<string, number>,
  current: Record<string, number>,
  recommendedPercentage = 0,
): DescriptiveRatingComparisonItem {
  const toCounts = (counts: Record<string, number>) =>
    Object.entries(counts).map(([status, count]) => ({ status, count }));
  return {
    descriptiveRatingId: id,
    code,
    name: code,
    previousYearCountsByStatus: toCounts(previous),
    thisYearCountsByStatus: toCounts(current),
    recommendedPercentage,
    sortOrder: id,
  };
}

const items = [
  rating(
    1,
    'GOOD',
    { Approved: 27, Submitted: 1, Returned: 2 },
    { Approved: 6, Submitted: 10, Returned: 4 },
    70,
  ),
  rating(
    2,
    'EXCEEDS',
    { Approved: 9, UnderReview: 1 },
    { Approved: 2, UnderReview: 2 },
    30,
  ),
];

describe('buildRatingShares', () => {
  it('compares every status by default, returned evaluations included', () => {
    const shares = buildRatingShares(items, COMPARISON_STATUSES);

    expect(shares.previousTotal).toBe(40);
    expect(shares.currentTotal).toBe(24);
    expect(shares.rows[0]).toMatchObject({
      previousYearCount: 30,
      thisYearCount: 20,
      previousYearPercentage: 75,
      thisYearPercentage: 83.3,
      recommendedPercentage: 70,
    });
    expect(shares.rows[1].thisYearPercentage).toBe(16.7);
  });

  it('counts only the chosen statuses of this year, in the shares and in the total', () => {
    const shares = buildRatingShares(items, ['Approved']);

    expect(shares.currentTotal).toBe(8);
    expect(shares.rows.map((row) => row.thisYearPercentage)).toEqual([75, 25]);
    expect(shares.rows[1].thisYearCount).toBe(2);
  });

  it('keeps counting every status of the previous year', () => {
    const shares = buildRatingShares(items, ['Approved']);

    expect(shares.previousTotal).toBe(40);
    expect(shares.rows.map((row) => row.previousYearCount)).toEqual([30, 10]);
    expect(shares.rows.map((row) => row.previousYearPercentage)).toEqual([
      75, 25,
    ]);
  });

  it('leaves returned evaluations out once they are switched off', () => {
    const shares = buildRatingShares(items, [
      'Submitted',
      'UnderReview',
      'Approved',
    ]);

    expect(shares.currentTotal).toBe(20);
    expect(shares.rows[0].thisYearCount).toBe(16);
    expect(shares.rows[0].thisYearPercentage).toBe(80);
  });

  it('gives zero shares this year when no evaluation has a chosen status', () => {
    const shares = buildRatingShares(items, ['UnderReview']);

    expect(shares.currentTotal).toBe(2);
    expect(shares.rows[0].thisYearPercentage).toBe(0);
    expect(shares.rows[1].thisYearPercentage).toBe(100);
    expect(shares.previousTotal).toBe(40);
  });
});
