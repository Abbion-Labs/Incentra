import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { IntlProvider } from 'react-intl';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { api } from '../../api/client';
import { ToastProvider } from '../common/Toast';
import { ReturnPendingButton } from './ReturnPendingEvaluations';
import { useReturnPendingEvaluations } from './useReturnPendingEvaluations';

function Harness({
  evaluatorEmployeeId,
  onReturned,
}: {
  evaluatorEmployeeId: string | undefined;
  onReturned: () => void;
}) {
  const { count, open, dialog } = useReturnPendingEvaluations(
    evaluatorEmployeeId,
    2026,
    onReturned,
  );
  if (count === null) return null;
  return (
    <>
      <ReturnPendingButton count={count} onOpen={open} />
      {dialog}
    </>
  );
}

function page(items: { id: number; version: number }[]) {
  return {
    items,
    page: 1,
    pageSize: 100,
    totalCount: items.length,
    totalPages: items.length > 0 ? 1 : 0,
  };
}

function renderBar(
  items: { id: number; version: number }[],
  onReturned = vi.fn(),
  evaluatorEmployeeId: string | null = '904',
) {
  const get = vi.spyOn(api, 'get').mockResolvedValue(page(items) as never);
  render(
    <IntlProvider
      locale="sr"
      messages={{ 'controller.returnPending.button': 'Vrati sve ({count})' }}
      onError={() => undefined}
    >
      <ToastProvider>
        <Harness
          evaluatorEmployeeId={evaluatorEmployeeId ?? undefined}
          onReturned={onReturned}
        />
      </ToastProvider>
    </IntlProvider>,
  );
  return { get, onReturned };
}

describe('useReturnPendingEvaluations', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('asks for the evaluations waiting for the controller in the chosen year', async () => {
    const { get } = renderBar([{ id: 1, version: 3 }]);

    await screen.findByRole('button', { name: 'Vrati sve (1)' });
    expect(get).toHaveBeenCalledWith(
      '/api/controller/evaluations?evaluatorEmployeeId=904&year=2026&bucket=submitted&page=1&pageSize=100',
    );
  });

  it('cannot return anything when no evaluation is waiting', async () => {
    renderBar([]);

    const button = await screen.findByRole('button', {
      name: 'Vrati sve (0)',
    });
    expect((button as HTMLButtonElement).disabled).toBe(true);
  });

  it('loads nothing without an evaluator, as for an admin', async () => {
    const { get } = renderBar([{ id: 1, version: 3 }], vi.fn(), null);

    await Promise.resolve();
    expect(get).not.toHaveBeenCalled();
    expect(screen.queryByRole('button')).toBeNull();
  });

  it('returns exactly the evaluations it showed, only with a comment', async () => {
    const { onReturned } = renderBar([
      { id: 1, version: 3 },
      { id: 2, version: 5 },
    ]);
    const post = vi
      .spyOn(api, 'post')
      .mockResolvedValue({ returnedCount: 2 } as never);

    fireEvent.click(
      await screen.findByRole('button', { name: 'Vrati sve (2)' }),
    );
    const confirm = screen.getByRole('button', {
      name: 'controller.returnForRevision',
    });
    fireEvent.click(confirm);
    expect(
      await screen.findByText('errors.revisionCommentRequired'),
    ).toBeTruthy();
    expect(post).not.toHaveBeenCalled();

    fireEvent.change(screen.getByLabelText('controller.decisionComment'), {
      target: { value: '  Raspodela ne odgovara.  ' },
    });
    fireEvent.click(confirm);

    await waitFor(() =>
      expect(post).toHaveBeenCalledWith(
        '/api/evaluations/return-for-revision',
        {
          evaluations: [
            { id: 1, version: 3 },
            { id: 2, version: 5 },
          ],
          revisionComment: 'Raspodela ne odgovara.',
        },
      ),
    );
    await waitFor(() => expect(onReturned).toHaveBeenCalled());
    expect(screen.queryByRole('dialog')).toBeNull();
  });
});
