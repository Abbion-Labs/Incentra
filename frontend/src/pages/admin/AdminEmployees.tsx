import { useCallback, useEffect, useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api } from '../../api/client';
import { fetchAllPages } from '../../api/paged';
import type {
  AdminUser,
  EducationLevel,
  Employee,
  EvaluationSummary,
  EvaluatorSettings,
  JobPosition,
  OrganizationUnit,
  PagedResult,
} from '../../api/types';
import { InfiniteScrollSentinel } from '../../components/common/InfiniteScrollSentinel';
import { useDebouncedSearch, usePagedList, useToast } from '../../hooks';
import {
  AdminEmployeeForm,
  emptyEmployeeForm,
  employeeToForm,
  type EmployeeFormValues,
} from './components/AdminEmployeeForm';
import {
  adminEmployeeProfileState,
  adminEvaluatorAnalyticsState,
} from './adminNavigation';
import { useIntl } from '../../i18n';
import {
  FilterChip,
  ToolbarSearch,
} from '../../components/common/ToolbarSearch';
import { ActiveBadge } from '../../components/common/ActiveBadge';
import { TableIconButton } from '../../components/common/TableIconButton';
import { isEditConflict } from '../../utils/editConflict';

function buildEmployeePayload(
  values: EmployeeFormValues,
  includeActive: boolean,
) {
  return {
    firstName: values.firstName.trim(),
    lastName: values.lastName.trim(),
    organizationUnitId: Number(values.organizationUnitId),
    jobPositionId: Number(values.jobPositionId),
    educationLevelId: Number(values.educationLevelId),
    evaluatorEmployeeId: values.evaluatorEmployeeId
      ? Number(values.evaluatorEmployeeId)
      : null,
    hiredAt: values.hiredAt || null,
    ...(includeActive ? { isActive: values.isActive } : {}),
  };
}

export function AdminEmployees() {
  const { formatMessage } = useIntl();
  const toast = useToast();
  const navigate = useNavigate();
  const [orgUnits, setOrgUnits] = useState<OrganizationUnit[]>([]);
  const [positions, setPositions] = useState<JobPosition[]>([]);
  const [educationLevels, setEducationLevels] = useState<EducationLevel[]>([]);
  const [users, setUsers] = useState<AdminUser[]>([]);
  const [evaluatorOptions, setEvaluatorOptions] = useState<Employee[]>([]);
  const [saving, setSaving] = useState(false);

  const {
    input: search,
    debounced: debouncedSearch,
    setInput: setSearchInput,
  } = useDebouncedSearch();
  const [filterOrgId, setFilterOrgId] = useState('');
  const [filterActive, setFilterActive] = useState('');

  const [formValues, setFormValues] =
    useState<EmployeeFormValues>(emptyEmployeeForm());
  const [editingId, setEditingId] = useState<number | null>(null);
  // Forma za unos je skrivena dok se ne izabere dodavanje ili izmena.
  const [formOpen, setFormOpen] = useState(false);
  // Verzija zapisa sa kojom je forma otvorena; šalje se uz izmenu.
  const [editingVersion, setEditingVersion] = useState<number | null>(null);
  const [linkedUserId, setLinkedUserId] = useState('');

  const listQueryKey = `${debouncedSearch}|${filterOrgId}|${filterActive}`;

  const {
    items: employees,
    loading,
    loadingMore,
    hasMore,
    loadMore,
    reload,
    error: listError,
  } = usePagedList<Employee>({
    queryKey: listQueryKey,
    fetchPage: (page, pageSize) => {
      const params = new URLSearchParams({
        page: String(page),
        pageSize: String(pageSize),
      });
      if (debouncedSearch.trim()) params.set('search', debouncedSearch.trim());
      if (filterOrgId) params.set('organizationUnitId', filterOrgId);
      if (filterActive !== '') params.set('isActive', filterActive);
      return `/api/employees?${params}`;
    },
  });

  const loadLookups = useCallback(async () => {
    const [ou, jp, ed, userList, evaluatorResult, evaluatorSettings] =
      await Promise.all([
        api.get<OrganizationUnit[]>('/api/organization-units'),
        api.get<JobPosition[]>('/api/job-positions'),
        api.get<EducationLevel[]>('/api/education-levels'),
        api.get<AdminUser[]>('/api/users'),
        fetchAllPages<Employee>(
          (page, pageSize) =>
            `/api/employees?page=${page}&pageSize=${pageSize}&isActive=true`,
        ),
        api.get<EvaluatorSettings[]>('/api/evaluator-settings'),
      ]);
    setOrgUnits(ou);
    setPositions(jp);
    setEducationLevels(ed);
    setUsers(userList);
    // Only people who are set up as evaluators; the backend rejects anyone else.
    const evaluatorIds = new Set(
      evaluatorSettings.map((setting) => setting.employeeId),
    );
    setEvaluatorOptions(
      evaluatorResult.filter((employee) => evaluatorIds.has(employee.id)),
    );
  }, []);

  useEffect(() => {
    loadLookups().catch((e) => {
      toast.error(
        e instanceof Error
          ? e.message
          : formatMessage({ id: 'errors.loadFailed' }),
      );
    });
  }, [loadLookups, formatMessage, toast]);

  useEffect(() => {
    if (listError) toast.error(listError);
  }, [listError, toast]);

  function openProfile(employeeId: number) {
    navigate(`/evaluator/employees/${employeeId}`, {
      state: adminEmployeeProfileState(),
    });
  }

  function openEvaluatorAnalytics(
    evaluatorEmployeeId: number,
    e: React.MouseEvent,
  ) {
    e.stopPropagation();
    navigate(`/controller/evaluators/${evaluatorEmployeeId}/analytics`, {
      state: adminEvaluatorAnalyticsState(),
    });
  }

  function startCreate() {
    setEditingId(null);
    setEditingVersion(null);
    setFormValues(emptyEmployeeForm());
    setLinkedUserId('');
  }

  function openCreate() {
    startCreate();
    setFormOpen(true);
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  function closeForm() {
    startCreate();
    setFormOpen(false);
  }

  function startEdit(employee: Employee, e?: React.MouseEvent) {
    e?.stopPropagation();
    setEditingId(employee.id);
    setEditingVersion(employee.version);
    setFormValues(employeeToForm(employee));
    setLinkedUserId(employee.userId ? String(employee.userId) : '');
    setFormOpen(true);
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  /**
   * Nacrti i vraćene ocene prelaze na novog ocenjivača čim se sačuva, a poslate
   * ocene tek kada ih kontrolor vrati na doradu. Admin to vidi pre čuvanja.
   */
  async function confirmEvaluatorChange(employeeId: number): Promise<boolean> {
    const current = employees.find((e) => e.id === employeeId);
    const nextEvaluatorId = formValues.evaluatorEmployeeId
      ? Number(formValues.evaluatorEmployeeId)
      : null;
    if (
      !current ||
      nextEvaluatorId === null ||
      nextEvaluatorId === (current.evaluatorEmployeeId ?? null)
    ) {
      return true;
    }

    const countEvaluations = async (filter: string) =>
      (
        await api.get<PagedResult<EvaluationSummary>>(
          `/api/evaluations?employeeId=${employeeId}&pageSize=1&${filter}`,
        )
      ).totalCount;
    const [draftCount, returnedCount, submitted] = await Promise.all([
      countEvaluations('status=Draft'),
      countEvaluations('status=Returned'),
      countEvaluations('bucket=submitted'),
    ]);
    const drafts = draftCount + returnedCount;
    if (drafts === 0 && submitted === 0) {
      return true;
    }

    return window.confirm(
      formatMessage(
        { id: 'admin.employeeForm.reassignConfirm' },
        { drafts, submitted },
      ),
    );
  }

  /** Zapis je izmenjen posle otvaranja forme: forma se puni njegovim novim stanjem. */
  async function reopenAfterConflict(employeeId: number) {
    toast.warning(formatMessage({ id: 'errors.recordChangedMeanwhile' }));
    try {
      startEdit(await api.get<Employee>(`/api/employees/${employeeId}`));
    } catch {
      closeForm();
    }
    await reload();
  }

  async function handleSubmit() {
    if (!formValues.educationLevelId) {
      toast.warning(formatMessage({ id: 'errors.educationRequired' }));
      return;
    }

    setSaving(true);
    try {
      if (editingId) {
        if (!(await confirmEvaluatorChange(editingId))) {
          return;
        }
        const payload = buildEmployeePayload(formValues, true);
        const updated = await api.put<Employee>(`/api/employees/${editingId}`, {
          ...payload,
          version: editingVersion,
        });
        const nextUserId = linkedUserId ? Number(linkedUserId) : null;
        if (nextUserId !== updated.userId) {
          await api.put(`/api/employees/${editingId}/user`, {
            userId: nextUserId,
            version: updated.version,
          });
        }
        toast.success(formatMessage({ id: 'alerts.employeeUpdated' }));
        closeForm();
      } else {
        const payload = buildEmployeePayload(formValues, false);
        await api.post('/api/employees', payload);
        toast.success(formatMessage({ id: 'alerts.employeeAdded' }));
        closeForm();
      }
      await Promise.all([reload(), loadLookups()]);
    } catch (e) {
      if (editingId && isEditConflict(e)) {
        await reopenAfterConflict(editingId);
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

  const formEvaluators = useMemo(
    () => evaluatorOptions.filter((e) => e.id !== editingId),
    [evaluatorOptions, editingId],
  );

  return (
    <div className="admin-page">
      {formOpen && (
        <AdminEmployeeForm
          values={formValues}
          orgUnits={orgUnits}
          positions={positions}
          educationLevels={educationLevels}
          evaluators={formEvaluators}
          users={users}
          linkedUserId={linkedUserId}
          savedUserId={
            employees.find((employee) => employee.id === editingId)?.userId ??
            null
          }
          editingId={editingId}
          saving={saving}
          onChange={setFormValues}
          onLinkedUserChange={setLinkedUserId}
          onSubmit={handleSubmit}
          onCancel={closeForm}
        />
      )}

      <div className="card card--flush data-panel">
        <div className="data-panel__toolbar">
          <ToolbarSearch
            id="emp-search"
            label={formatMessage({ id: 'evaluation.search' })}
            placeholder={formatMessage({ id: 'admin.searchNamePlaceholder' })}
            value={search}
            onChange={setSearchInput}
          >
            <FilterChip
              id="emp-filter-org"
              label={formatMessage({ id: 'evaluation.orgUnitShort' })}
              value={filterOrgId}
              onChange={setFilterOrgId}
            >
              <option value="">{formatMessage({ id: 'common.all' })}</option>
              {orgUnits.map((o) => (
                <option key={o.id} value={o.id}>
                  {o.name}
                </option>
              ))}
            </FilterChip>
            <FilterChip
              id="emp-filter-active"
              label={formatMessage({ id: 'evaluation.status' })}
              value={filterActive}
              onChange={setFilterActive}
            >
              <option value="">
                {formatMessage({ id: 'evaluation.all' })}
              </option>
              <option value="true">
                {formatMessage({ id: 'admin.activePlural' })}
              </option>
              <option value="false">
                {formatMessage({ id: 'admin.inactivePlural' })}
              </option>
            </FilterChip>
          </ToolbarSearch>
          {!formOpen && (
            <button
              type="button"
              className="btn btn-primary btn-sm"
              onClick={openCreate}
            >
              {formatMessage({ id: 'admin.employeeForm.addEmployee' })}
            </button>
          )}
        </div>

        {loading ? (
          <div className="empty">{formatMessage({ id: 'common.loading' })}</div>
        ) : (
          <>
            <div className="table-wrap">
              <table className="table table--hover table--clickable table--stack">
                <thead>
                  <tr>
                    <th className="col-text">
                      {formatMessage({ id: 'admin.employees' })}
                    </th>
                    <th className="col-text">
                      {formatMessage({ id: 'evaluation.orgUnitShort' })}
                    </th>
                    <th className="col-text">
                      {formatMessage({ id: 'evaluation.jobPosition' })}
                    </th>
                    <th className="col-text">
                      {formatMessage({ id: 'evaluation.evaluator' })}
                    </th>
                    <th className="col-text">
                      {formatMessage({ id: 'common.account' })}
                    </th>
                    <th className="col-meta table-col--compact">
                      {formatMessage({ id: 'evaluation.status' })}
                    </th>
                    <th
                      className="col-actions"
                      aria-label={formatMessage({ id: 'admin.actions' })}
                    />
                  </tr>
                </thead>
                <tbody>
                  {employees.length === 0 ? (
                    <tr>
                      <td colSpan={7} className="empty">
                        {formatMessage({ id: 'evaluation.noSearchResults' })}
                      </td>
                    </tr>
                  ) : (
                    employees.map((employee) => (
                      <tr
                        key={employee.id}
                        onClick={() => openProfile(employee.id)}
                        tabIndex={0}
                        onKeyDown={(e) => {
                          if (e.key === 'Enter' || e.key === ' ') {
                            e.preventDefault();
                            openProfile(employee.id);
                          }
                        }}
                      >
                        {/* Ime i radno mesto se ne lome; prostor daje org. jedinica. */}
                        <td className="cell-primary col-text cell-nowrap stack-title">
                          {employee.fullName}
                        </td>
                        <td
                          className="col-text"
                          data-label={formatMessage({
                            id: 'evaluation.orgUnitShort',
                          })}
                        >
                          {employee.organizationUnitName}
                        </td>
                        <td
                          className="col-text cell-nowrap"
                          data-label={formatMessage({
                            id: 'evaluation.jobPosition',
                          })}
                        >
                          {employee.jobPositionName}
                        </td>
                        <td
                          className="col-text"
                          data-label={formatMessage({
                            id: 'evaluation.evaluator',
                          })}
                        >
                          {employee.evaluatorEmployeeId &&
                          employee.evaluatorFullName ? (
                            <button
                              type="button"
                              className="table-link"
                              onClick={(e) =>
                                openEvaluatorAnalytics(
                                  employee.evaluatorEmployeeId!,
                                  e,
                                )
                              }
                            >
                              {employee.evaluatorFullName}
                            </button>
                          ) : (
                            '—'
                          )}
                        </td>
                        <td
                          className="col-text"
                          data-label={formatMessage({ id: 'common.account' })}
                        >
                          {employee.userId
                            ? (users.find((u) => u.id === employee.userId)
                                ?.email ?? `#${employee.userId}`)
                            : '—'}
                        </td>
                        <td
                          className="col-meta table-col--compact"
                          data-label={formatMessage({
                            id: 'evaluation.status',
                          })}
                        >
                          <ActiveBadge active={employee.isActive} />
                        </td>
                        <td className="col-actions">
                          <TableIconButton
                            icon="edit"
                            label={formatMessage({ id: 'buttons.edit' })}
                            onClick={() => startEdit(employee)}
                          />
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
            <InfiniteScrollSentinel
              hasMore={hasMore}
              isLoading={loadingMore}
              onLoadMore={loadMore}
            />
          </>
        )}
      </div>
    </div>
  );
}
