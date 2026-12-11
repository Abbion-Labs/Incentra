import { useIntl } from '../../i18n';
import {
  COMPARISON_STATUSES,
  type ComparisonStatus,
} from '../../utils/ratingShares';
import { statusLabel } from '../../utils/status';

interface StatusFilterProps {
  selected: ComparisonStatus[];
  onChange: (statuses: ComparisonStatus[]) => void;
}

/**
 * Izbor statusa ocena izabrane godine koje ulaze u poređenje: može ih biti
 * više, a bar jedan ostaje izabran, pa poslednji izabrani ne može da se
 * isključi. Prošla godina uvek broji sve statuse.
 */
export function StatusFilter({ selected, onChange }: StatusFilterProps) {
  const { formatMessage } = useIntl();

  const toggle = (status: ComparisonStatus) => {
    const next = selected.includes(status)
      ? selected.filter((value) => value !== status)
      : COMPARISON_STATUSES.filter(
          (value) => value === status || selected.includes(value),
        );
    if (next.length > 0) onChange(next);
  };

  return (
    <div
      className="status-filter"
      role="group"
      aria-label={formatMessage({ id: 'analytics.statusFilterLabel' })}
    >
      {COMPARISON_STATUSES.map((status) => {
        const active = selected.includes(status);
        const onlyOne = active && selected.length === 1;
        return (
          <button
            key={status}
            type="button"
            className={`status-filter__btn${active ? ' is-active' : ''}`}
            aria-pressed={active}
            disabled={onlyOne}
            title={
              onlyOne
                ? formatMessage({ id: 'analytics.statusFilterKeepOne' })
                : undefined
            }
            onClick={() => toggle(status)}
          >
            <span className="status-filter__check" aria-hidden>
              {active && (
                <svg
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth="3"
                  strokeLinecap="round"
                  strokeLinejoin="round"
                >
                  <path d="M5 12.5l4.5 4.5L19 7.5" />
                </svg>
              )}
            </span>
            {statusLabel(status, formatMessage)}
          </button>
        );
      })}
    </div>
  );
}
