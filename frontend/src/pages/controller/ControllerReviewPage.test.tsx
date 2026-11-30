import type { ReactNode } from 'react';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { IntlProvider } from 'react-intl';
import { RouterProvider, createMemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { api } from '../../api/client';
import type { EvaluationDetail } from '../../api/types';
import { ToastProvider } from '../../components/common/Toast';
import { invalidateLookups } from '../../hooks';
import { stubMatchMedia } from '../../test/browserStubs';
import { mockApiGetDeferred } from '../../test/deferredApi';
import { ControllerReviewPage } from './ControllerReviewPage';

vi.mock('../../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: ReactNode }) => <div>{children}</div>,
}));

vi.mock('../../auth/AuthContext', () => ({
  useAuth: () => ({ activeRole: 'CONTROLLER', user: { employeeId: 3 } }),
}));

// Ocena ponovo poslata posle vraćanja na doradu.
const evaluation = {
  id: 5,
  employeeId: 7,
  employeeFullName: 'Ana Anić',
  year: 2026,
  quarter: 3,
  status: 'Submitted',
  version: 4,
  controllerEmployeeId: 3,
  goalsPlanningComplete: true,
  goalCount: 1,
  conditionsFulfilled: true,
  conditionsNotMetComment: null,
  controllerComment: null,
  rejectionReason: 'Dopuniti ciljeve.',
  conversationAt: null,
  evaluatorComment: null,
  goalsAverage: null,
  measuresAverage: null,
  descriptiveRatingId: null,
  reviewedAt: null,
  goals: [],
  conditions: [],
  criteria: [],
  measures: [],
  training: null,
} as unknown as EvaluationDetail;

function renderReview(detail: EvaluationDetail = evaluation) {
  mockApiGetDeferred((path) => {
    if (path === '/api/evaluations/5') return detail;
    if (path.startsWith('/api/lookups/')) return [];
    if (path.endsWith('/status-history')) return [];
    return undefined;
  });
  const router = createMemoryRouter(
    [
      {
        path: '/controller/evaluations/:id',
        element: <ControllerReviewPage />,
      },
    ],
    { initialEntries: ['/controller/evaluations/5'] },
  );
  render(
    <IntlProvider locale="sr" messages={{}} onError={() => undefined}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </IntlProvider>,
  );
}

describe('ControllerReviewPage', () => {
  beforeEach(() => {
    stubMatchMedia();
    invalidateLookups();
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('shows the earlier return reason apart and approves without it', async () => {
    // Stariji podaci još nose komentar vraćanja kao komentar kontrolora.
    renderReview({ ...evaluation, controllerComment: 'Dopuniti ciljeve.' });
    const post = vi
      .spyOn(api, 'post')
      .mockResolvedValue({ ...evaluation, status: 'Approved', version: 6 });

    const comment = await screen.findByLabelText('controller.decisionComment');
    expect((comment as HTMLTextAreaElement).value).toBe('');
    expect(
      screen.getByText('evaluation.previousRevisionReasonLabel'),
    ).toBeTruthy();
    expect(screen.getByText('Dopuniti ciljeve.')).toBeTruthy();

    fireEvent.click(
      screen.getByRole('button', { name: 'controller.approveEvaluation' }),
    );

    // Jedan zahtev: server sam stavlja ocenu na pregled pre odobravanja.
    await waitFor(() =>
      expect(post).toHaveBeenCalledWith('/api/evaluations/5/approve', {
        version: 4,
        controllerComment: null,
      }),
    );
    expect(post).toHaveBeenCalledTimes(1);
  });

  it('returns for revision only with a comment, from the same field', async () => {
    renderReview();
    const post = vi
      .spyOn(api, 'post')
      .mockResolvedValue({ ...evaluation, status: 'Draft', version: 5 });

    const returnButton = await screen.findByRole('button', {
      name: 'controller.returnForRevision',
    });
    fireEvent.click(returnButton);
    expect(
      await screen.findByText('errors.revisionCommentRequired'),
    ).toBeTruthy();
    expect(post).not.toHaveBeenCalled();

    fireEvent.change(screen.getByLabelText('controller.decisionComment'), {
      target: { value: '  Dopuniti merila.  ' },
    });
    fireEvent.click(returnButton);

    await waitFor(() =>
      expect(post).toHaveBeenCalledWith(
        '/api/evaluations/5/return-for-revision',
        { version: 4, revisionComment: 'Dopuniti merila.' },
      ),
    );
  });

  it('only shows the evaluation to a controller it is not assigned to', async () => {
    // Zaposleni je posle slanja dobio ocenjivača sa drugim kontrolorom.
    renderReview({ ...evaluation, controllerEmployeeId: 9 });

    expect(await screen.findByText('Ana Anić')).toBeTruthy();
    expect(screen.queryByLabelText('controller.decisionComment')).toBeNull();
    expect(
      screen.queryByRole('button', { name: 'controller.approveEvaluation' }),
    ).toBeNull();
  });

  it('shows whether the conditions were met, like the evaluator does', async () => {
    renderReview({
      ...evaluation,
      conditionsFulfilled: false,
      conditionsNotMetComment: 'Nije bilo resursa.',
    });

    const no = await screen.findByRole('radio', { name: 'common.no' });
    expect(no.getAttribute('aria-checked')).toBe('true');
    expect(no).toHaveProperty('disabled', true);
    // Samo za čitanje: obrazloženje je tekst, ne polje za unos.
    const comment = screen.getByLabelText(
      'evaluation.conditionsNotMetCommentLabel',
    );
    expect(comment.tagName).toBe('P');
    expect(comment.textContent).toBe('Nije bilo resursa.');
  });
});
