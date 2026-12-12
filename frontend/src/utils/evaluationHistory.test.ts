import { createIntl } from 'react-intl';
import { describe, expect, it } from 'vitest';
import type { EvaluationContent } from '../api/types';
import { flattenMessages, translationsLocale } from '../i18n';
import { describeChanges } from './evaluationHistory';

const base: EvaluationContent = {
  conversationAt: null,
  evaluatorComment: null,
  conditionsFulfilled: true,
  conditionsNotMetComment: null,
  goals: [
    {
      description: 'Cilj',
      weight: 100,
      rating: { value: 3, label: 'Zadovoljava' },
      comment: null,
    },
  ],
  conditions: ['Uslov'],
  criteria: ['Kriterijum'],
  measures: [],
  training: {
    trainingDescription: null,
    knowledgeDescription: null,
    developmentDescription: null,
    evaluatorComment: null,
  },
  goalsAverage: 3,
  measuresAverage: 3,
  overallAverage: 3,
  descriptiveRatingName: null,
};

const goal = base.goals[0];

function changes(
  after: Partial<EvaluationContent>,
  before: Partial<EvaluationContent> = {},
): string[][] {
  const { formatMessage } = createIntl({
    locale: 'sr-Latn-RS',
    messages: flattenMessages(translationsLocale('sr')),
  });
  return describeChanges(
    { ...base, ...before },
    { ...base, ...after },
    formatMessage,
  ).map(({ item, values }) => [
    item,
    ...values.map((v) => `${v.label ?? ''}: ${v.before} → ${v.after}`),
  ]);
}

describe('describeChanges', () => {
  it('finds nothing between equal versions', () => {
    expect(changes({})).toEqual([]);
  });

  it('puts everything that changed on a goal together, with exact values', () => {
    expect(
      changes({
        goals: [
          {
            description: 'Drugi cilj',
            weight: 40,
            rating: { value: 5, label: 'Naročito se ističe' },
            comment: 'Odlično',
          },
          { ...goal, weight: 60 },
        ],
      }),
    ).toEqual([
      [
        'Cilj 1',
        'Opis: Cilj → Drugi cilj',
        'Ponder: 100% → 40%',
        'Ocena: 3 → 5',
        'Komentar: null → Odlično',
      ],
      ['Cilj 2', 'Opis: null → Cilj', 'Ponder: / → 60%', 'Ocena: / → 3'],
    ]);
    expect(changes({ goals: [] })).toEqual([
      ['Cilj 1', 'Opis: Cilj → null', 'Ponder: 100% → /', 'Ocena: 3 → /'],
    ]);
  });

  it('does not report a rating renamed in the meantime', () => {
    expect(
      changes({
        goals: [{ ...goal, rating: { value: 3, label: 'Dobar' } }],
      }),
    ).toEqual([]);
  });

  it('describes the conditions, the plan, the training, the note and the averages', () => {
    expect(
      changes(
        {
          evaluatorComment: 'Nova napomena',
          conditionsFulfilled: false,
          conditionsNotMetComment: 'Nije bilo opreme',
          conditions: ['Drugi uslov'],
          criteria: ['Kriterijum', 'Još jedan'],
          training: { ...base.training, knowledgeDescription: 'Engleski' },
          overallAverage: 3.5,
          descriptiveRatingName: 'Vrlo dobar',
        },
        { evaluatorComment: 'Napomena', descriptiveRatingName: 'Dobar' },
      ),
    ).toEqual([
      ['Uslovi ispunjeni', ': Da → Ne', 'Komentar: null → Nije bilo opreme'],
      ['Uslovi', '1: Uslov → Drugi uslov'],
      ['Kriterijumi', '2: null → Još jedan'],
      [
        'Obuka i razvoj',
        'Koja znanja i veštine mu nedostaju da bi bolje obavljao posao?: null → Engleski',
      ],
      ['Razgovor', 'Napomena: Napomena → Nova napomena'],
      ['Prosek', 'Ukupno: 3.00 → 3.50', 'Opisna ocena: Dobar → Vrlo dobar'],
    ]);
  });
});
