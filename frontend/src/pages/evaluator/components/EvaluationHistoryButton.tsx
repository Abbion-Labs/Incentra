import { useState } from 'react';
import type { EvaluationDetail } from '../../../api/types';
import { useAuth } from '../../../auth/AuthContext';
import { useIntl } from '../../../i18n';
import { EvaluationHistoryDialog } from './EvaluationHistoryDialog';

interface EvaluationHistoryButtonProps {
  evaluation: Pick<
    EvaluationDetail,
    'id' | 'employeeId' | 'employeeFullName' | 'year' | 'quarter'
  >;
}

/** Polje na kartici zaposlenog koje otvara prethodne verzije ocene. */
export function EvaluationHistoryButton({
  evaluation,
}: EvaluationHistoryButtonProps) {
  const { formatMessage } = useIntl();
  const { user } = useAuth();
  const [open, setOpen] = useState(false);

  // Istoriju svoje ocene niko ne vidi ni u jednoj ulozi; server je tada odbija.
  if (user?.employeeId === evaluation.employeeId) return null;

  return (
    <div className="goals-employee-card__item">
      <dt>{formatMessage({ id: 'evaluation.history.versions' })}</dt>
      <dd>
        <button
          type="button"
          className="evaluation-history-button"
          aria-haspopup="dialog"
          onClick={() => setOpen(true)}
        >
          {formatMessage({ id: 'evaluation.history.title' })}
        </button>
        {open && (
          <EvaluationHistoryDialog
            evaluation={evaluation}
            onClose={() => setOpen(false)}
          />
        )}
      </dd>
    </div>
  );
}
