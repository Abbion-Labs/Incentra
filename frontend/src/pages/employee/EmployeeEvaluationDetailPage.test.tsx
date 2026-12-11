import type { ReactNode } from 'react';
import { render, screen } from '@testing-library/react';
import { IntlProvider } from 'react-intl';
import { RouterProvider, createMemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { EvaluationDetail } from '../../api/types';
import { ToastProvider } from '../../components/common/Toast';
import { stubMatchMedia } from '../../test/browserStubs';
import { mockApiGetDeferred } from '../../test/deferredApi';
import { EmployeeEvaluationDetailPage } from './EmployeeEvaluationDetailPage';

vi.mock('../../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: ReactNode }) => <div>{children}</div>,
}));

const evaluation = {
  id: 5,
  employeeId: 7,
  employeeFullName: 'Ana Anić',
  evaluatorFullName: 'Marko Marković',
  organizationUnitName: 'Prodaja',
  year: 2026,
  quarter: 3,
  status: 'Approved',
  version: 4,
  conditionsFulfilled: true,
  conditionsNotMetComment: null,
  controllerComment: 'Slažem se sa ocenom.',
  evaluatorComment: 'Odličan kvartal.',
  conversationAt: null,
  goalsAverage: 3,
  measuresAverage: 3,
  overallAverage: 3,
  descriptiveRatingId: null,
  descriptiveRatingName: null,
  goals: [
    {
      id: 1,
      description: 'Cilj',
      ratingLevelId: 2,
      ratingLevelValue: 3,
      ratingLevelLabel: 'Dobro',
      comment: null,
      weight: null,
      sortOrder: 0,
    },
  ],
  conditions: [],
  criteria: [],
  measures: [],
  training: null,
} as unknown as EvaluationDetail;

function renderDetail(detail: EvaluationDetail) {
  mockApiGetDeferred((path) => {
    if (path === '/api/evaluations/5') return detail;
    if (path.startsWith('/api/lookups/')) return [];
    if (path.endsWith('/status-history')) return [];
    return undefined;
  });
  const router = createMemoryRouter(
    [
      {
        path: '/employee/evaluations/:id',
        element: <EmployeeEvaluationDetailPage />,
      },
    ],
    { initialEntries: ['/employee/evaluations/5'] },
  );
  return render(
    <IntlProvider locale="sr" messages={{}} onError={() => undefined}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </IntlProvider>,
  );
}

/** Ocena sa unetim ocenama, kakvu vide ocenjivač i kontrolor. */
const rated = {
  ...evaluation,
  conversationAt: '2026-07-01T09:00:00Z',
  conditionsFulfilled: false,
  conditionsNotMetComment: 'Uslovi nisu ispunjeni.',
  descriptiveRatingId: 3,
  descriptiveRatingName: 'Dobar',
  goals: [
    { ...evaluation.goals[0], comment: 'Cilj je ostvaren.', weight: 100 },
  ],
  conditions: [{ id: 1, description: 'Uslov', sortOrder: 0 }],
  criteria: [{ id: 1, description: 'Kriterijum', sortOrder: 0 }],
  measures: [
    {
      id: 1,
      measureTypeId: 1,
      measureTypeName: 'Inicijativa',
      measureTypeCode: 'INITIATIVE',
      ratingComment: 'Merilo je ispunjeno.',
      ratingLevelId: 2,
      ratingLevelValue: 3,
      ratingLevelLabel: 'Dobro',
      sortOrder: 0,
    },
  ],
  training: {
    id: 1,
    trainingDescription: 'Obuka',
    knowledgeDescription: null,
    developmentDescription: null,
    evaluatorComment: null,
  },
} as EvaluationDetail;

/** Ista ocena kako je server šalje zaposlenom dok je kod ocenjivača. */
const ratedWithoutRatings = {
  ...rated,
  conditionsFulfilled: true,
  conditionsNotMetComment: null,
  hasIncompleteRatings: true,
  goalsAverage: null,
  measuresAverage: null,
  overallAverage: null,
  descriptiveRatingId: null,
  descriptiveRatingName: null,
  goals: rated.goals.map((goal) => ({
    ...goal,
    ratingLevelId: 0,
    ratingLevelValue: 0,
    ratingLevelLabel: '',
    comment: null,
  })),
  measures: [],
  training: null,
} as EvaluationDetail;

/** `useId` daje nov id svakom iscrtavanju. */
function withoutIds(html: string): string {
  return html.replace(/:r[0-9a-z]+:/g, ':id:');
}

describe('EmployeeEvaluationDetailPage', () => {
  beforeEach(() => {
    stubMatchMedia();
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('shows a sent evaluation the way the evaluator sees it', async () => {
    renderDetail(evaluation);

    expect(await screen.findByText('Cilj')).toBeTruthy();
    expect(screen.getByText('evaluation.goalShare')).toBeTruthy();
    expect(screen.getByText('evaluation.measuresTitle')).toBeTruthy();
    expect(screen.getByText('evaluation.trainingAndDevelopment')).toBeTruthy();
    expect(screen.getByText('evaluation.summaryOverall')).toBeTruthy();
    expect(screen.getAllByText('Slažem se sa ocenom.')).toHaveLength(1);
    expect(screen.getAllByText('Odličan kvartal.')).toHaveLength(1);
  });

  it('shows only the plan while the evaluation is a draft', async () => {
    renderDetail({ ...evaluation, status: 'Draft' });

    expect(await screen.findByText('Cilj')).toBeTruthy();
    expect(screen.queryByText('evaluation.goalShare')).toBeNull();
    expect(screen.queryByText('evaluation.measuresTitle')).toBeNull();
    expect(screen.queryByText('evaluation.summaryOverall')).toBeNull();
    expect(screen.getAllByText('Odličan kvartal.')).toHaveLength(1);
  });

  it.each(['Draft', 'Returned'])(
    'looks the same in %s without the ratings the server leaves out',
    async (status) => {
      const withRatings = renderDetail({ ...rated, status });
      expect(await screen.findByText('Cilj')).toBeTruthy();
      const expected = withRatings.container.innerHTML;
      withRatings.unmount();

      const withoutRatings = renderDetail({ ...ratedWithoutRatings, status });
      expect(await screen.findByText('Cilj')).toBeTruthy();

      expect(withoutIds(withoutRatings.container.innerHTML)).toBe(
        withoutIds(expected),
      );
    },
  );
});
