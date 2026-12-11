import { useCallback, useEffect, useState, type ReactNode } from 'react';
import { api } from '../../api/client';
import type { EvaluationSummary, PagedResult } from '../../api/types';
import { useToast } from '../../hooks';
import { useIntl } from '../../i18n';

interface PendingEvaluation {
  id: number;
  version: number;
}

const PAGE_SIZE = 100;

/** Poslate i ocene u pregledu ovog ocenjivača iz izabrane godine. */
async function loadPending(
  evaluatorEmployeeId: string,
  year: number,
): Promise<PendingEvaluation[]> {
  const pending: PendingEvaluation[] = [];
  for (let page = 1; ; page += 1) {
    const result = await api.get<PagedResult<EvaluationSummary>>(
      `/api/controller/evaluations?evaluatorEmployeeId=${evaluatorEmployeeId}&year=${year}&bucket=submitted&page=${page}&pageSize=${PAGE_SIZE}`,
    );
    pending.push(...result.items.map(({ id, version }) => ({ id, version })));
    if (page >= result.totalPages || result.items.length === 0) return pending;
  }
}

export interface ReturnPendingState {
  /** Koliko ocena čeka odluku kontrolora; `null` dok se ne učita. */
  count: number | null;
  open: () => void;
  /** Prozor za komentar; stranica ga prikazuje van elemenata koji se kriju. */
  dialog: ReactNode;
}

/**
 * Kontroloru na analitici ocenjivača: ako mu nešto u raspodeli ne izgleda
 * dobro, sve ocene tog ocenjivača iz izabrane godine koje čekaju njegovu
 * odluku vraća odjednom na doradu, sa jednim komentarom. Vraća tačno one
 * ocene koje je video; ako se neka u međuvremenu promeni, ne vraća se nijedna.
 * Bez ocenjivača (npr. admin) ništa ne učitava.
 */
export function useReturnPendingEvaluations(
  evaluatorEmployeeId: string | undefined,
  year: number,
  onReturned: () => void,
): ReturnPendingState {
  const { formatMessage } = useIntl();
  const toast = useToast();
  const [pending, setPending] = useState<PendingEvaluation[] | null>(null);
  const [dialogOpen, setDialogOpen] = useState(false);
  const [comment, setComment] = useState('');
  const [saving, setSaving] = useState(false);

  const refresh = useCallback(async () => {
    if (!evaluatorEmployeeId) return;
    try {
      setPending(await loadPending(evaluatorEmployeeId, year));
    } catch {
      setPending(null);
    }
  }, [evaluatorEmployeeId, year]);

  useEffect(() => {
    setPending(null);
    refresh();
  }, [refresh]);

  const closeDialog = () => {
    if (saving) return;
    setDialogOpen(false);
    setComment('');
  };

  const returnAll = async () => {
    if (!pending || pending.length === 0) return;
    if (!comment.trim()) {
      toast.warning(formatMessage({ id: 'errors.revisionCommentRequired' }));
      return;
    }
    setSaving(true);
    try {
      const result = await api.post<{ returnedCount: number }>(
        '/api/evaluations/return-for-revision',
        { evaluations: pending, revisionComment: comment.trim() },
      );
      toast.success(
        formatMessage(
          { id: 'controller.returnPending.success' },
          { count: result.returnedCount },
        ),
      );
      setDialogOpen(false);
      setComment('');
      onReturned();
    } catch (e) {
      toast.error(
        e instanceof Error
          ? e.message
          : formatMessage({ id: 'errors.generic' }),
      );
    } finally {
      setSaving(false);
      refresh();
    }
  };

  const count = pending?.length ?? null;

  const dialog = dialogOpen ? (
    <div className="dialog-backdrop" role="presentation" onClick={closeDialog}>
      <div
        className="dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby="return-pending-title"
        onClick={(e) => e.stopPropagation()}
      >
        <h3 id="return-pending-title" className="dialog__title">
          {formatMessage({ id: 'controller.returnPending.dialogTitle' })}
        </h3>
        <p className="dialog__message">
          {formatMessage(
            { id: 'controller.returnPending.dialogMessage' },
            { year, count },
          )}
        </p>
        <div className="form-row analytics-return-dialog__comment">
          <label htmlFor="return-pending-comment">
            {formatMessage({ id: 'controller.decisionComment' })}
          </label>
          <textarea
            id="return-pending-comment"
            rows={4}
            value={comment}
            onChange={(e) => setComment(e.target.value)}
            placeholder={formatMessage({
              id: 'controller.returnPending.commentPlaceholder',
            })}
            disabled={saving}
            autoFocus
          />
        </div>
        <div className="dialog__actions">
          <button
            type="button"
            className="btn btn-secondary"
            onClick={closeDialog}
            disabled={saving}
          >
            {formatMessage({ id: 'buttons.cancel' })}
          </button>
          <button
            type="button"
            className="btn btn-danger"
            onClick={returnAll}
            disabled={saving}
          >
            {saving
              ? formatMessage({ id: 'buttons.processing' })
              : formatMessage({ id: 'controller.returnForRevision' })}
          </button>
        </div>
      </div>
    </div>
  ) : null;

  return {
    count,
    open: () => setDialogOpen(true),
    dialog,
  };
}
