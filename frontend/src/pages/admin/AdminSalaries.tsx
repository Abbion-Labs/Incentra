import {
  Fragment,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';

import { api } from '../../api/client';

import { fetchAllPages } from '../../api/paged';

import type { EmployeeSalary, EmployeeSalaryOption } from '../../api/types';

import { InfiniteScrollSentinel } from '../../components/common/InfiniteScrollSentinel';
import { ToolbarSearch } from '../../components/common/ToolbarSearch';
import { TableIconButton } from '../../components/common/TableIconButton';

import { useDebouncedSearch, usePagedList, useToast } from '../../hooks';

import { useIntl } from '../../i18n';
import { isEditConflict } from '../../utils/editConflict';
import { formatNumber } from '../../utils/formatLocale';

function todayIso(): string {
  return new Date().toISOString().slice(0, 10);
}

/** Pare se pišu samo kada ih zarada ima, i tada uvek sa dve decimale. */
function formatTableAmount(value: number): string {
  return formatNumber(value, 2, Number.isInteger(value) ? 0 : 2);
}

function formatDisplayDate(iso: string): string {
  const [year, month, day] = iso.slice(0, 10).split('-');

  if (!year || !month || !day) return iso;

  return `${day}.${month}.${year}`;
}

function formatPeriod(from: string, to: string | null): string {
  return to
    ? `${formatDisplayDate(from)} – ${formatDisplayDate(to)}`
    : `${formatDisplayDate(from)} – danas`;
}

export function AdminSalaries() {
  const { formatMessage } = useIntl();
  const toast = useToast();

  const {
    input: search,
    debounced: debouncedSearch,
    setInput: setSearch,
  } = useDebouncedSearch();

  const [withoutSalary, setWithoutSalary] = useState<EmployeeSalaryOption[]>(
    [],
  );

  const [loadingWithoutSalary, setLoadingWithoutSalary] = useState(false);

  const [saving, setSaving] = useState(false);

  const [showAdd, setShowAdd] = useState(false);

  const [addEmployeeId, setAddEmployeeId] = useState('');

  const [addSalary, setAddSalary] = useState('');

  const [addEffectiveFrom, setAddEffectiveFrom] = useState(todayIso());

  const [editingId, setEditingId] = useState<number | null>(null);
  // Verzija važeće plate sa kojom je izmena otvorena; šalje se uz izmenu.
  const [editingVersion, setEditingVersion] = useState<number | null>(null);

  const [editSalary, setEditSalary] = useState('');

  const [editEffectiveFrom, setEditEffectiveFrom] = useState('');
  // Datum važeće plate koja se menja: isti datum je ispravka, kasniji nova plata.
  const [editCurrentFrom, setEditCurrentFrom] = useState('');

  const [historyEmployeeId, setHistoryEmployeeId] = useState<number | null>(
    null,
  );

  const [history, setHistory] = useState<EmployeeSalary[]>([]);

  const [historyLoading, setHistoryLoading] = useState(false);

  // Brzi klikovi na „Istorija“ pokreću više zahteva; samo poslednji sme da upiše istoriju.
  const historyRequestRef = useRef(0);

  const listQueryKey = debouncedSearch;

  const {
    items: salaries,

    totalCount,

    loading,

    loadingMore,

    hasMore,

    loadMore,

    reload,

    error: listError,
  } = usePagedList<EmployeeSalary>({
    queryKey: listQueryKey,

    fetchPage: (page, pageSize) => {
      const params = new URLSearchParams({
        page: String(page),

        pageSize: String(pageSize),
      });

      if (debouncedSearch.trim()) {
        params.set('search', debouncedSearch.trim());
      }

      return `/api/employee-salaries?${params}`;
    },
  });

  const displayCurrency = useMemo(
    () => salaries.find((row) => row.currency)?.currency ?? 'RSD',

    [salaries],
  );

  const loadWithoutSalaryOptions = useCallback(async () => {
    setLoadingWithoutSalary(true);

    try {
      const options = await fetchAllPages<EmployeeSalaryOption>(
        (page, pageSize) =>
          `/api/employee-salaries/employees-without-salary?page=${page}&pageSize=${pageSize}`,
      );

      setWithoutSalary(options);
    } catch (e) {
      toast.error(
        e instanceof Error
          ? e.message
          : formatMessage({ id: 'errors.loadEmployeesWithoutSalaryFailed' }),
      );

      setWithoutSalary([]);
    } finally {
      setLoadingWithoutSalary(false);
    }
  }, [formatMessage, toast]);

  useEffect(() => {
    if (showAdd) {
      void loadWithoutSalaryOptions();
    }
  }, [showAdd, loadWithoutSalaryOptions]);

  useEffect(() => {
    if (listError) toast.error(listError);
  }, [listError, toast]);

  function closeHistory() {
    historyRequestRef.current += 1;

    setHistoryEmployeeId(null);

    setHistory([]);

    setHistoryLoading(false);
  }

  async function loadHistory(employeeId: number) {
    if (historyEmployeeId === employeeId) {
      closeHistory();

      return;
    }

    const requestId = ++historyRequestRef.current;

    const isLatest = () => requestId === historyRequestRef.current;

    setHistoryEmployeeId(employeeId);

    setHistoryLoading(true);

    try {
      const rows = await api.get<EmployeeSalary[]>(
        `/api/employee-salaries/${employeeId}/history`,
      );

      if (!isLatest()) return;

      setHistory(rows);
    } catch (e) {
      if (!isLatest()) return;

      toast.error(
        e instanceof Error
          ? e.message
          : formatMessage({ id: 'errors.salaryHistoryLoadFailed' }),
      );

      setHistoryEmployeeId(null);

      setHistory([]);
    } finally {
      if (isLatest()) setHistoryLoading(false);
    }
  }

  async function saveSalary(
    employeeId: number,

    salary: number,

    effectiveFrom: string,

    /** Verzija važeće plate; null kada zaposleni još nema platu. */
    version: number | null,
  ) {
    setSaving(true);

    try {
      const saved = await api.put<EmployeeSalary>(
        `/api/employee-salaries/${employeeId}`,
        {
          salary,

          effectiveFrom,

          currency: 'RSD',

          version,
        },
      );

      const isCorrection =
        version !== null && effectiveFrom === editCurrentFrom;
      toast.success(
        formatMessage({
          id: isCorrection
            ? 'alerts.salaryCorrected'
            : 'alerts.salarySavedWithHistory',
        }),
      );
      warnAboutCompensation(saved);

      setShowAdd(false);

      setEditingId(null);

      setAddEmployeeId('');

      setAddSalary('');

      setAddEffectiveFrom(todayIso());

      closeHistory();

      setWithoutSalary([]);

      reload();
    } catch (e) {
      if (isEditConflict(e)) {
        toast.warning(formatMessage({ id: 'errors.recordChangedMeanwhile' }));
        cancelEdit();
        setShowAdd(false);
        closeHistory();
        setWithoutSalary([]);
        reload();
        return;
      }
      toast.error(
        e instanceof Error
          ? e.message
          : formatMessage({ id: 'errors.saveFailed' }),
      );
    } finally {
      setSaving(false);
    }
  }

  /** Ispravka plate koja je već ušla u obračun varijabile traži ponovni obračun. */
  function warnAboutCompensation(saved: EmployeeSalary) {
    const toRecalculate = saved.compensationYearsToRecalculate ?? [];
    const finalized = saved.finalizedCompensationYears ?? [];
    if (toRecalculate.length > 0) {
      toast.warning(
        formatMessage(
          { id: 'alerts.salaryCorrectionRecalculate' },
          { years: toRecalculate.join(', ') },
        ),
      );
    }
    if (finalized.length > 0) {
      toast.warning(
        formatMessage(
          { id: 'alerts.salaryCorrectionFinalized' },
          { years: finalized.join(', ') },
        ),
      );
    }
  }

  function startEdit(row: EmployeeSalary) {
    setEditingId(row.employeeId);

    setEditingVersion(row.version);

    setEditCurrentFrom(row.effectiveFrom);

    setEditSalary(String(row.salary));

    setEditEffectiveFrom(todayIso());

    setShowAdd(false);
  }

  function cancelEdit() {
    setEditingId(null);

    setEditingVersion(null);

    setEditCurrentFrom('');

    setEditSalary('');

    setEditEffectiveFrom('');
  }

  async function handleAdd(e: React.FormEvent) {
    e.preventDefault();

    const salary = Number(addSalary);

    if (!addEmployeeId || !(salary > 0)) {
      toast.warning(formatMessage({ id: 'errors.invalidSalaryEmployee' }));

      return;
    }

    await saveSalary(
      Number(addEmployeeId),
      salary,
      addEffectiveFrom,
      // Dodaje se prva plata: nema prethodne verzije.
      null,
    );
  }

  async function handleEditSubmit(e: React.FormEvent, employeeId: number) {
    e.preventDefault();

    const salary = Number(editSalary);

    if (!(salary > 0)) {
      toast.warning(formatMessage({ id: 'errors.invalidSalary' }));

      return;
    }

    await saveSalary(employeeId, salary, editEffectiveFrom, editingVersion);
  }

  return (
    <>
      {showAdd && (
        <form className="card admin-form salary-add-form" onSubmit={handleAdd}>
          <h2 className="salary-add-form__title">
            {formatMessage({ id: 'admin.salaries.addSalary' })}
          </h2>
          {loadingWithoutSalary ? (
            <div className="empty">
              {formatMessage({ id: 'admin.salaries.loadingEmployees' })}
            </div>
          ) : withoutSalary.length === 0 ? (
            <div className="empty">
              {formatMessage({ id: 'admin.salaries.allEmployeesHaveSalary' })}
            </div>
          ) : (
            <div className="form-grid">
              <div className="form-row">
                <label htmlFor="salary-employee">
                  {formatMessage({ id: 'admin.employees' })}
                </label>

                <select
                  id="salary-employee"

                  value={addEmployeeId}

                  onChange={(e) => setAddEmployeeId(e.target.value)}

                  required
                >
                  <option value="">
                    {formatMessage({ id: 'common.selectPlaceholder' })}
                  </option>

                  {withoutSalary.map((o) => (
                    <option key={o.employeeId} value={o.employeeId}>
                      {o.fullName} ({o.organizationUnitName})
                    </option>
                  ))}
                </select>
              </div>

              <div className="form-row">
                <label htmlFor="salary-amount">
                  {formatMessage({ id: 'common.salary' })} (RSD)
                </label>

                <input
                  id="salary-amount"

                  type="number"

                  min="1"

                  step="0.01"

                  value={addSalary}

                  onChange={(e) => setAddSalary(e.target.value)}

                  required
                />
              </div>

              <div className="form-row">
                <label htmlFor="salary-effective">
                  {formatMessage({ id: 'common.validFrom' })}
                </label>

                <input
                  id="salary-effective"

                  type="date"

                  value={addEffectiveFrom}

                  onChange={(e) => setAddEffectiveFrom(e.target.value)}

                  required
                />
              </div>
            </div>
          )}

          <div className="form-actions">
            <button
              type="submit"
              className="btn btn-primary"
              disabled={
                saving || loadingWithoutSalary || withoutSalary.length === 0
              }
            >
              {saving
                ? formatMessage({ id: 'buttons.saving' })
                : formatMessage({ id: 'buttons.save' })}
            </button>

            <button
              type="button"
              className="btn btn-secondary"
              onClick={() => setShowAdd(false)}
              disabled={saving}
            >
              {formatMessage({ id: 'buttons.cancel' })}
            </button>
          </div>
        </form>
      )}

      <div className="card card--flush data-panel">
        <div className="data-panel__toolbar">
          {totalCount > 0 ? (
            <ToolbarSearch
              id="salary-search"
              label={formatMessage({ id: 'common.search' })}
              placeholder={formatMessage({
                id: 'admin.salaries.searchPlaceholder',
              })}
              value={search}
              onChange={setSearch}
            />
          ) : (
            <span />
          )}
          {!showAdd && (
            <button
              type="button"
              className="btn btn-primary btn-sm"
              onClick={() => {
                setShowAdd(true);
                cancelEdit();
              }}
            >
              {formatMessage({ id: 'admin.salaries.addSalary' })}
            </button>
          )}
        </div>

        {loading ? (
          <div className="empty">{formatMessage({ id: 'common.loading' })}</div>
        ) : totalCount === 0 ? (
          <div className="empty">
            {formatMessage({ id: 'admin.salaries.noSalaries' })}
          </div>
        ) : (
          <>
            <div className="salaries-table">
              <div className="table-wrap">
                <table className="table table--salaries table--stack">
                  <thead>
                    <tr>
                      <th className="table-col table-col--text">
                        {formatMessage({ id: 'admin.employees' })}
                      </th>

                      <th className="table-col table-col--text">
                        {formatMessage({ id: 'evaluation.orgUnitShort' })}
                      </th>

                      <th className="table-col table-col--amount">
                        {formatMessage({ id: 'common.salary' })} (
                        {displayCurrency})
                      </th>

                      <th className="table-col table-col--period">
                        {formatMessage({ id: 'evaluation.period' })}
                      </th>

                      <th
                        className="table-col col-actions"
                        aria-label={formatMessage({ id: 'admin.actions' })}
                      />
                    </tr>
                  </thead>

                  <tbody>
                    {salaries.map((row) => (
                      <Fragment key={row.employeeId}>
                        <tr>
                          {editingId === row.employeeId ? (
                            <>
                              <td className="table-col table-col--text stack-title">
                                {row.employeeFullName}
                              </td>

                              <td className="table-col table-col--text stack-hide">
                                {row.organizationUnitName}
                              </td>

                              <td
                                className="table-col table-col--edit stack-wide"
                                colSpan={2}
                              >
                                <form
                                  className="inline-form"
                                  onSubmit={(e) =>
                                    handleEditSubmit(e, row.employeeId)
                                  }
                                >
                                  <input
                                    type="number"

                                    min="1"

                                    step="0.01"

                                    value={editSalary}

                                    onChange={(e) =>
                                      setEditSalary(e.target.value)
                                    }

                                    required

                                    style={{ maxWidth: '10rem' }}

                                    title={formatMessage({
                                      id: 'common.salary',
                                    })}
                                  />

                                  <input
                                    type="date"

                                    value={editEffectiveFrom}

                                    onChange={(e) =>
                                      setEditEffectiveFrom(e.target.value)
                                    }

                                    required

                                    title={formatMessage({
                                      id: 'admin.salaries.validFromAfterCurrentPeriod',
                                    })}
                                  />

                                  <button
                                    type="submit"
                                    className="btn btn-primary btn-sm"
                                    disabled={saving}
                                  >
                                    {formatMessage({ id: 'buttons.save' })}
                                  </button>

                                  <button
                                    type="button"
                                    className="btn btn-secondary btn-sm"
                                    onClick={cancelEdit}
                                    disabled={saving}
                                  >
                                    {formatMessage({ id: 'buttons.cancel' })}
                                  </button>
                                </form>
                              </td>

                              <td className="table-col col-actions stack-hide" />
                            </>
                          ) : (
                            <>
                              <td className="table-col table-col--text stack-title">
                                {row.employeeFullName}
                              </td>

                              <td
                                className="table-col table-col--text"
                                data-label={formatMessage({
                                  id: 'evaluation.orgUnitShort',
                                })}
                              >
                                {row.organizationUnitName}
                              </td>

                              <td
                                className="table-col table-col--amount"
                                data-label={`${formatMessage({ id: 'common.salary' })} (${displayCurrency})`}
                              >
                                {formatTableAmount(row.salary)}
                              </td>

                              <td
                                className="table-col table-col--period"
                                data-label={formatMessage({
                                  id: 'evaluation.period',
                                })}
                              >
                                {formatPeriod(
                                  row.effectiveFrom,
                                  row.effectiveTo,
                                )}
                              </td>

                              <td className="table-col col-actions">
                                <div className="col-actions__group">
                                  <TableIconButton
                                    icon="edit"
                                    label={formatMessage({
                                      id: 'admin.salaries.newEntry',
                                    })}
                                    onClick={() => startEdit(row)}
                                  />
                                  <TableIconButton
                                    icon="history"
                                    label={formatMessage({
                                      id:
                                        historyEmployeeId === row.employeeId
                                          ? 'admin.salaries.hideHistory'
                                          : 'admin.salaries.history',
                                    })}
                                    active={
                                      historyEmployeeId === row.employeeId
                                    }
                                    onClick={() => loadHistory(row.employeeId)}
                                  />
                                </div>
                              </td>
                            </>
                          )}
                        </tr>

                        {historyEmployeeId === row.employeeId && (
                          <tr key={`${row.employeeId}-history`}>
                            <td colSpan={5} className="stack-wide">
                              {historyLoading ? (
                                <div className="empty">
                                  {formatMessage({
                                    id: 'admin.salaries.loadingHistory',
                                  })}
                                </div>
                              ) : (
                                <div className="table-wrap">
                                  <table className="table table--nested">
                                    <thead>
                                      <tr>
                                        <th className="table-col table-col--amount">
                                          {formatMessage({
                                            id: 'common.salary',
                                          })}
                                        </th>

                                        <th className="table-col table-col--period">
                                          {formatMessage({
                                            id: 'evaluation.period',
                                          })}
                                        </th>

                                        <th className="table-col table-col--status">
                                          {formatMessage({
                                            id: 'evaluation.status',
                                          })}
                                        </th>
                                      </tr>
                                    </thead>

                                    <tbody>
                                      {history.map((h) => (
                                        <tr key={h.id}>
                                          <td className="table-col table-col--amount">
                                            {formatTableAmount(h.salary)}
                                          </td>

                                          <td className="table-col table-col--period">
                                            {formatPeriod(
                                              h.effectiveFrom,
                                              h.effectiveTo,
                                            )}
                                          </td>

                                          <td className="table-col table-col--status">
                                            {h.isCurrent
                                              ? formatMessage({
                                                  id: 'admin.salaries.historyCurrent',
                                                })
                                              : formatMessage({
                                                  id: 'admin.salaries.historyArchive',
                                                })}
                                          </td>
                                        </tr>
                                      ))}
                                    </tbody>
                                  </table>
                                </div>
                              )}
                            </td>
                          </tr>
                        )}
                      </Fragment>
                    ))}
                  </tbody>
                </table>
              </div>

              <InfiniteScrollSentinel
                hasMore={hasMore}

                isLoading={loadingMore}

                onLoadMore={loadMore}
              />
            </div>
          </>
        )}
      </div>
    </>
  );
}
