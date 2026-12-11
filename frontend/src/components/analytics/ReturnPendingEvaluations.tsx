import { useIntl } from '../../i18n';

function ReturnIcon() {
  return (
    <svg
      width="15"
      height="15"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden
    >
      <path d="M3 7v6h6" />
      <path d="M3.5 13a9 9 0 1 0 2.1-8.4L3 7" />
    </svg>
  );
}

interface ReturnPendingProps {
  count: number;
  onOpen: () => void;
}

/** U donjem desnom uglu poređenja, pored legende. */
export function ReturnPendingButton({ count, onOpen }: ReturnPendingProps) {
  const { formatMessage } = useIntl();
  return (
    <button
      type="button"
      className="btn btn-sm btn-danger-soft analytics-return-button"
      onClick={onOpen}
      disabled={count === 0}
    >
      <ReturnIcon />
      {formatMessage({ id: 'controller.returnPending.button' }, { count })}
    </button>
  );
}
