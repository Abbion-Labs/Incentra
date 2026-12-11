import type {
  DescriptiveRatingComparisonItem,
  EvaluationStatusCount,
} from '../api/types';

/**
 * Statusi ocena koji mogu da uđu u poređenje raspodele; podrazumevano su
 * izabrani svi. Nacrti ne ulaze. Prošla godina uvek broji sve ove statuse.
 */
export const COMPARISON_STATUSES = [
  'Submitted',
  'UnderReview',
  'Approved',
  'Returned',
] as const;

export type ComparisonStatus = (typeof COMPARISON_STATUSES)[number];

/**
 * Kontrolor podrazumevano gleda ocene koje čekaju njegovu odluku, iste one
 * koje može odjednom da vrati ocenjivaču.
 */
export const CONTROLLER_COMPARISON_STATUSES: readonly ComparisonStatus[] = [
  'Submitted',
  'UnderReview',
];

export interface RatingShareRow {
  descriptiveRatingId: number;
  code: string;
  name: string;
  previousYearCount: number;
  thisYearCount: number;
  /** Udeo među ocenama svih statusa prošle godine, u procentima. */
  previousYearPercentage: number;
  /** Udeo među ocenama izabranih statusa ove godine, u procentima. */
  thisYearPercentage: number;
  recommendedPercentage: number;
}

export interface RatingShares {
  rows: RatingShareRow[];
  previousTotal: number;
  currentTotal: number;
}

function countOf(
  counts: EvaluationStatusCount[],
  statuses: readonly string[],
): number {
  return counts.reduce(
    (sum, entry) => (statuses.includes(entry.status) ? sum + entry.count : sum),
    0,
  );
}

/** Procenat na jednu decimalu, kao i ostali procenti iz analitike. */
function share(count: number, total: number): number {
  return total > 0 ? Math.round((count / total) * 1000) / 10 : 0;
}

/**
 * Udeo svake opisne ocene, posebno za svaku godinu. Filter po statusu važi
 * samo za izabranu godinu; prošla godina uvek broji ocene svih statusa, pa
 * ostaje ista mera kojom se poredi. Procenti, a ne brojevi, jer godine nemaju
 * isti broj ocena (manje kvartala do sada, više ili manje ljudi). Računa se
 * ovde, iz brojeva po statusu, da promena filtera ne traži novi zahtev.
 */
export function buildRatingShares(
  items: DescriptiveRatingComparisonItem[],
  thisYearStatuses: readonly string[],
): RatingShares {
  const counted = items.map((item) => ({
    item,
    previous: countOf(item.previousYearCountsByStatus, COMPARISON_STATUSES),
    current: countOf(item.thisYearCountsByStatus, thisYearStatuses),
  }));
  const previousTotal = counted.reduce((sum, row) => sum + row.previous, 0);
  const currentTotal = counted.reduce((sum, row) => sum + row.current, 0);

  return {
    rows: counted.map(({ item, previous, current }) => ({
      descriptiveRatingId: item.descriptiveRatingId,
      code: item.code,
      name: item.name,
      previousYearCount: previous,
      thisYearCount: current,
      previousYearPercentage: share(previous, previousTotal),
      thisYearPercentage: share(current, currentTotal),
      recommendedPercentage: item.recommendedPercentage,
    })),
    previousTotal,
    currentTotal,
  };
}
