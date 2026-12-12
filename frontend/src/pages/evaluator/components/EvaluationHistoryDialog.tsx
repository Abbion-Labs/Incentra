import { useEffect, useId, useRef, useState, type CSSProperties } from 'react';
import { createPortal } from 'react-dom';
import { api } from '../../../api/client';
import type { EvaluationDetail, EvaluationHistory } from '../../../api/types';
import { EvaluationStatusHistoryPanel } from '../../../components/evaluation/EvaluationStatusHistoryPanel';
import { FormSection } from '../../../components/forms/FormSection';
import { useIntl } from '../../../i18n';
import { describeChanges } from '../../../utils/evaluationHistory';
import { formatDateTime } from '../../../utils/formatLocale';
import { isHoverCapable } from '../../../utils/hoverCapable';
import { statusLabel } from '../../../utils/status';
import { EvaluationChangeList } from './EvaluationChangeList';
import { EvaluationContentView } from './EvaluationContentView';

const POPOVER_WIDTH = 440;
const VIEWPORT_PADDING = 8;

/**
 * Desno od verzije, a ispod ili iznad nje kad desno nema mesta. Naslanja se na
 * nju, da miš može da pređe u oblačić i skroluje ga kad su izmene duge.
 */
function popoverPosition(element: HTMLElement): CSSProperties {
  const rect = element.getBoundingClientRect();
  const width = Math.min(
    POPOVER_WIDTH,
    window.innerWidth - 2 * VIEWPORT_PADDING,
  );
  const beside = rect.right + width + VIEWPORT_PADDING <= window.innerWidth;
  const left = beside
    ? rect.right
    : Math.min(rect.left, window.innerWidth - width - VIEWPORT_PADDING);
  if (rect.top < window.innerHeight / 2) {
    const top = beside ? rect.top : rect.bottom;
    const maxHeight = window.innerHeight - top - VIEWPORT_PADDING;
    return { left, top, width, maxHeight };
  }
  const bottom = window.innerHeight - (beside ? rect.bottom : rect.top);
  const maxHeight = window.innerHeight - bottom - VIEWPORT_PADDING;
  return { left, bottom, width, maxHeight };
}

interface EvaluationHistoryDialogProps {
  evaluation: Pick<
    EvaluationDetail,
    'id' | 'employeeFullName' | 'year' | 'quarter'
  >;
  onClose: () => void;
}

/**
 * Prethodne verzije ocene, samo za uvid: odavde se ništa ne menja, ne vraća i
 * ne preuzima u ocenu. Otvara se preko stranice, pa nesačuvane izmene ostaju.
 */
export function EvaluationHistoryDialog({
  evaluation,
  onClose,
}: EvaluationHistoryDialogProps) {
  const { formatMessage } = useIntl();
  const dialogRef = useRef<HTMLDivElement>(null);
  const [history, setHistory] = useState<EvaluationHistory | null>(null);
  const [error, setError] = useState('');
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [canHover] = useState(isHoverCapable);
  const popoverId = useId();
  const popoverRef = useRef<HTMLDivElement>(null);
  const [popover, setPopover] = useState<{
    versionId: number;
    style: CSSProperties;
  } | null>(null);

  useEffect(() => {
    let cancelled = false;
    api
      .get<EvaluationHistory>(`/api/evaluations/${evaluation.id}/snapshots`)
      .then((data) => {
        if (cancelled) return;
        setHistory(data);
        setSelectedId(data.versions[0]?.id ?? null);
      })
      .catch((e) => {
        if (cancelled) return;
        setError(
          e instanceof Error
            ? e.message
            : formatMessage({ id: 'errors.loadFailed' }),
        );
      });
    return () => {
      cancelled = true;
    };
  }, [evaluation.id, formatMessage]);

  // Fokus ide u prozor i pri zatvaranju se vraća na dugme koje ga je otvorilo.
  useEffect(() => {
    const opener = document.activeElement as HTMLElement | null;
    dialogRef.current?.focus();
    return () => opener?.focus();
  }, []);

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
    };
    document.addEventListener('keydown', onKeyDown);
    return () => document.removeEventListener('keydown', onKeyDown);
  }, [onClose]);

  const createdAt = history && formatDateTime(history.createdAt);
  // Server vraća najnoviju verziju prvu, pa je prethodna sledeća u nizu.
  // Prva se prikazuje kao kreiranje ocene, sa datumom kreiranja.
  const items = (history?.versions ?? []).map((version, index, all) => {
    const previous = all[index + 1]?.content;
    return {
      version,
      previous,
      isLatest: index === 0,
      meta: previous
        ? [formatDateTime(version.savedAt), version.savedByName]
            .filter(Boolean)
            .join(' · ')
        : createdAt,
      changes: previous
        ? describeChanges(previous, version.content, formatMessage as never)
        : [],
    };
  });
  const selected = items.find((item) => item.version.id === selectedId);
  const described = items.find(
    (item) => item.version.id === popover?.versionId && item.changes.length > 0,
  );
  const showChanges = (versionId: number, element: HTMLElement) => {
    if (canHover) setPopover({ versionId, style: popoverPosition(element) });
  };
  const hideChanges = () => setPopover(null);
  const isInPopover = (target: EventTarget | null) =>
    target instanceof Node && popoverRef.current?.contains(target);

  return createPortal(
    <div className="dialog-backdrop" role="presentation" onClick={onClose}>
      <div
        ref={dialogRef}
        className="dialog evaluation-history"
        role="dialog"
        aria-modal="true"
        aria-labelledby="evaluation-history-title"
        tabIndex={-1}
        onClick={(e) => e.stopPropagation()}
      >
        <header className="evaluation-history__header">
          <h2 id="evaluation-history-title" className="dialog__title">
            {`${formatMessage({ id: 'evaluation.history.title' })} — ${evaluation.employeeFullName}, Q${evaluation.quarter}/${evaluation.year}`}
          </h2>
          <button
            type="button"
            className="btn btn-primary btn-sm"
            onClick={onClose}
          >
            {formatMessage({ id: 'buttons.close' })}
          </button>
        </header>

        {!selected ? (
          <div className="evaluation-history__empty">
            {error ||
              (createdAt
                ? `${formatMessage({ id: 'evaluation.history.created' })}: ${createdAt}`
                : formatMessage({ id: 'common.loading' }))}
          </div>
        ) : (
          <div className="evaluation-history__body">
            <ol className="evaluation-history__list">
              {items.map(({ version, previous, isLatest, meta, changes }) => (
                <li key={version.id}>
                  <button
                    type="button"
                    className="evaluation-history__version"
                    aria-current={version.id === selectedId}
                    aria-describedby={
                      described?.version.id === version.id
                        ? popoverId
                        : undefined
                    }
                    onClick={() => setSelectedId(version.id)}
                    onMouseEnter={(e) =>
                      showChanges(version.id, e.currentTarget)
                    }
                    onMouseLeave={(e) => {
                      if (!isInPopover(e.relatedTarget)) hideChanges();
                    }}
                    onFocus={(e) => showChanges(version.id, e.currentTarget)}
                    onBlur={() => {
                      if (!popoverRef.current?.matches(':hover')) hideChanges();
                    }}
                  >
                    <span className="evaluation-history__version-title">
                      {formatMessage(
                        { id: 'evaluation.history.version' },
                        { number: version.number },
                      )}
                      {isLatest && (
                        <span className="evaluation-history__tag">
                          {formatMessage({
                            id: 'evaluation.history.latestTag',
                          })}
                        </span>
                      )}
                    </span>
                    <span className="evaluation-history__meta">{meta}</span>
                    {!previous && (
                      <span>
                        {formatMessage({ id: 'evaluation.history.created' })}
                      </span>
                    )}
                    {version.statusChanges.length > 0 && (
                      <span className="evaluation-history__meta">
                        {version.statusChanges
                          .map((change) =>
                            statusLabel(
                              change.toStatus,
                              formatMessage as never,
                            ),
                          )
                          .join(' → ')}
                      </span>
                    )}
                  </button>
                  {!canHover &&
                    version.id === selectedId &&
                    changes.length > 0 && (
                      <EvaluationChangeList changes={changes} />
                    )}
                </li>
              ))}
            </ol>

            {/* Novi ključ vraća prikaz na vrh kad se izabere druga verzija. */}
            <div key={selectedId} className="evaluation-history__content">
              <EvaluationContentView
                content={selected.version.content}
                previous={selected.previous}
              />
              {selected.version.statusChanges.length > 0 && (
                <FormSection
                  title={formatMessage({ id: 'evaluation.statusHistoryTitle' })}
                  hint={formatMessage({ id: 'evaluation.history.statusHint' })}
                >
                  <EvaluationStatusHistoryPanel
                    items={selected.version.statusChanges}
                    loading={false}
                    error=""
                  />
                </FormSection>
              )}
            </div>
          </div>
        )}
      </div>
      {popover && described && (
        <div
          key={described.version.id}
          ref={popoverRef}
          id={popoverId}
          className="evaluation-history__popover"
          style={popover.style}
          role="tooltip"
          onMouseLeave={hideChanges}
          onClick={(e) => e.stopPropagation()}
        >
          <EvaluationChangeList changes={described.changes} />
        </div>
      )}
    </div>,
    document.body,
  );
}
