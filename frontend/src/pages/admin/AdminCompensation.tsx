import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { api } from '../../api/client';
import type {
  CompensationCalculationStatus,
  CompensationParameters,
  OrganizationUnit,
} from '../../api/types';
import { currentYear } from '../../utils/status';
import {
  COMPENSATION_FIELD_HINT_KEYS,
  DEFAULT_COMPENSATION_PARAMS,
  DEFAULT_PREVIEW_PROFILE,
} from './compensationFormDefaults';
import {
  PREVIEW_EQUAL_SHARE,
  previewCompensationByRating,
  previewCompensationBySalary,
} from './compensationPreview';
import {
  CompensationPreviewChart,
  type CompensationPreviewBar,
} from './components/CompensationPreviewChart';
import { useToast } from '../../hooks';
import { useIntl } from '../../i18n';
import { formatNumber } from '../../utils/formatLocale';
import { isEditConflict } from '../../utils/editConflict';
import { FormLabelWithHint } from './components/FormLabelWithHint';
import { FilterChip } from '../../components/common/ToolbarSearch';
import { FormSection } from '../../components/forms/FormSection';

interface CompensationParamsForm {
  monetaryPool: string;
  currency: string;
  acceptablePerformanceRating: string;
  dependencyWeight: string;
  exponent: string;
  allowNegativeVariable: boolean;
}

interface PreviewProfileForm {
  referenceSalary: string;
}

/** Ocena menja iznos pri istoj zaradi, a ponder zavisnosti pri istoj oceni. */
type PreviewView = 'rating' | 'salary';

function paramsToForm(params: CompensationParameters): CompensationParamsForm {
  return {
    monetaryPool: String(params.monetaryPool),
    currency: params.currency,
    acceptablePerformanceRating: String(params.acceptablePerformanceRating),
    dependencyWeight: String(params.dependencyWeight),
    exponent: String(params.exponent),
    allowNegativeVariable: params.allowNegativeVariable,
  };
}

export function AdminCompensation() {
  const { formatMessage } = useIntl();
  const toast = useToast();
  const [orgUnits, setOrgUnits] = useState<OrganizationUnit[]>([]);
  const [organizationUnitId, setOrganizationUnitId] = useState('');
  const [year, setYear] = useState(String(currentYear));
  const [form, setForm] = useState<CompensationParamsForm>({
    ...DEFAULT_COMPENSATION_PARAMS,
  });
  const [previewProfile, setPreviewProfile] = useState<PreviewProfileForm>({
    ...DEFAULT_PREVIEW_PROFILE,
  });
  const [previewView, setPreviewView] = useState<PreviewView>('rating');
  const [existingId, setExistingId] = useState<number | null>(null);
  // Verzija parametara sa kojom je forma učitana; šalje se uz izmenu.
  const [existingVersion, setExistingVersion] = useState<number | null>(null);
  const [calculationStatus, setCalculationStatus] =
    useState<CompensationCalculationStatus | null>(null);

  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [calculating, setCalculating] = useState(false);
  // Brza promena jedinice/godine pokreće više zahteva; samo poslednji sme da upiše parametre.
  const parametersRequestRef = useRef(0);

  const loadOrgUnits = useCallback(async () => {
    const units = await api.get<OrganizationUnit[]>('/api/organization-units');
    setOrgUnits(units);
    if (units.length > 0) {
      setOrganizationUnitId((current) => current || String(units[0].id));
    }
  }, []);

  const fetchCalculationStatus = useCallback(async (parametersId: number) => {
    try {
      return await api.get<CompensationCalculationStatus>(
        `/api/compensation-parameters/${parametersId}/calculation-status`,
      );
    } catch {
      return null;
    }
  }, []);

  const loadParameters = useCallback(
    async (orgId: string, selectedYear: string) => {
      if (!orgId || !selectedYear) return;

      const requestId = ++parametersRequestRef.current;
      const isLatest = () => requestId === parametersRequestRef.current;

      setLoading(true);
      try {
        const params = new URLSearchParams({
          organizationUnitId: orgId,
          year: selectedYear,
        });
        const data = await api.get<CompensationParameters[]>(
          `/api/compensation-parameters?${params}`,
        );
        if (!isLatest()) return;
        if (data.length > 0) {
          setExistingId(data[0].id);
          setExistingVersion(data[0].version);
          setForm(paramsToForm(data[0]));
          const status = await fetchCalculationStatus(data[0].id);
          if (!isLatest()) return;
          setCalculationStatus(status);
        } else {
          setExistingId(null);
          setExistingVersion(null);
          setCalculationStatus(null);
          setForm({ ...DEFAULT_COMPENSATION_PARAMS });
        }
      } catch (e) {
        if (!isLatest()) return;
        toast.error(
          e instanceof Error
            ? e.message
            : formatMessage({ id: 'errors.compensationParamsLoadFailed' }),
        );
      } finally {
        if (isLatest()) setLoading(false);
      }
    },
    [fetchCalculationStatus, formatMessage, toast],
  );

  useEffect(() => {
    loadOrgUnits().catch((e) => {
      toast.error(
        e instanceof Error
          ? e.message
          : formatMessage({ id: 'errors.generic' }),
      );
      setLoading(false);
    });
  }, [loadOrgUnits, formatMessage, toast]);

  useEffect(() => {
    if (organizationUnitId) {
      loadParameters(organizationUnitId, year);
    }
  }, [organizationUnitId, year, loadParameters]);

  const previewCurrency = form.currency || 'RSD';
  const previewsSalary = previewView === 'salary';

  const previewBars = useMemo((): CompensationPreviewBar[] => {
    const dependencyWeight = Number(form.dependencyWeight);
    if (!Number.isFinite(dependencyWeight) || dependencyWeight <= 0) return [];

    if (previewsSalary) {
      return previewCompensationBySalary(dependencyWeight).map((point) => ({
        label: formatNumber(point.salary),
        tooltipTitle: formatMessage(
          { id: 'charts.salaryTooltip' },
          { salary: `${formatNumber(point.salary)} ${previewCurrency}` },
        ),
        monthlyVariable: point.monthlyVariable,
        annualVariable: point.annualVariable,
      }));
    }

    const acceptablePerformanceRating = Number(
      form.acceptablePerformanceRating,
    );
    const exponent = Number(form.exponent);
    const referenceSalary = Number(previewProfile.referenceSalary);

    if (
      !Number.isFinite(acceptablePerformanceRating) ||
      !Number.isFinite(exponent) ||
      exponent <= 0 ||
      !Number.isFinite(referenceSalary) ||
      referenceSalary <= 0
    ) {
      return [];
    }

    return previewCompensationByRating({
      acceptablePerformanceRating,
      dependencyWeight,
      exponent,
      allowNegativeVariable: form.allowNegativeVariable,
      referenceSalary,
    }).map((point) => ({
      label: String(point.rating),
      tooltipTitle: formatMessage(
        { id: 'charts.ratingTooltip' },
        { rating: point.rating },
      ),
      monthlyVariable: point.monthlyVariable,
      annualVariable: point.annualVariable,
      muted: point.rating < acceptablePerformanceRating,
    }));
  }, [form, previewProfile, previewsSalary, previewCurrency, formatMessage]);

  function updateField<K extends keyof CompensationParamsForm>(
    key: K,
    value: CompensationParamsForm[K],
  ) {
    setForm((current) => ({ ...current, [key]: value }));
  }

  function updatePreviewField<K extends keyof PreviewProfileForm>(
    key: K,
    value: PreviewProfileForm[K],
  ) {
    setPreviewProfile((current) => ({ ...current, [key]: value }));
  }

  async function handleSave(e: React.FormEvent) {
    e.preventDefault();
    if (!organizationUnitId) {
      toast.warning(formatMessage({ id: 'errors.selectOrganizationUnit' }));
      return;
    }

    setSaving(true);
    try {
      const payload = {
        monetaryPool: Number(form.monetaryPool),
        currency: form.currency.trim().toUpperCase(),
        acceptablePerformanceRating: Number(form.acceptablePerformanceRating),
        dependencyWeight: Number(form.dependencyWeight),
        exponent: Number(form.exponent),
        allowNegativeVariable: form.allowNegativeVariable,
      };

      if (existingId) {
        await api.put(`/api/compensation-parameters/${existingId}`, {
          ...payload,
          isActive: true,
          version: existingVersion,
        });
        toast.success(formatMessage({ id: 'alerts.parametersSaved' }));
      } else {
        const created = await api.post<CompensationParameters>(
          '/api/compensation-parameters',
          {
            organizationUnitId: Number(organizationUnitId),
            year: Number(year),
            ...payload,
          },
        );
        setExistingId(created.id);
        toast.success(formatMessage({ id: 'alerts.parametersCreated' }));
      }

      await loadParameters(organizationUnitId, year);
    } catch (err) {
      if (isEditConflict(err)) {
        toast.warning(formatMessage({ id: 'errors.recordChangedMeanwhile' }));
        await loadParameters(organizationUnitId, year);
        return;
      }
      toast.error(
        err instanceof Error
          ? err.message
          : formatMessage({ id: 'errors.saveFailed' }),
      );
    } finally {
      setSaving(false);
    }
  }

  async function handleCalculate() {
    if (!existingId) {
      toast.warning(
        formatMessage({ id: 'errors.saveParametersBeforeCalculation' }),
      );
      return;
    }

    setCalculating(true);
    try {
      const response = await api.post<{
        employeesCalculated: number;
        employeesSkipped: number;
        warnings: string[];
      }>(`/api/compensation-parameters/${existingId}/calculate`, {
        isFinal: false,
        requireAllQuarters: false,
      });
      const count = response.employeesCalculated;
      toast.success(
        formatMessage(
          {
            id:
              count > 0
                ? 'alerts.calculationCompletedWithResults'
                : 'alerts.calculationCompleted',
          },
          { count },
        ),
      );
      if (existingId) {
        setCalculationStatus(await fetchCalculationStatus(existingId));
      }
    } catch (err) {
      toast.error(
        err instanceof Error
          ? err.message
          : formatMessage({ id: 'errors.calculationFailed' }),
      );
    } finally {
      setCalculating(false);
    }
  }

  const isFinalized = calculationStatus?.isFinalized ?? false;
  // Snimanje i obračun posle završetka ponovo učitavaju parametre za jedinicu/godinu
  // iz trenutka klika, pa se izbor zaključava dok traju.
  const selectionLocked = saving || calculating;
  const actionsDisabled = saving || calculating || loading || isFinalized;

  const yearOptions = useMemo(() => {
    const base = currentYear;
    return [base - 1, base, base + 1];
  }, []);

  // Za koju jedinicu i godinu se parametri uređuju: filteri u zaglavlju kartice.
  const selector = (
    <div className="filter-bar filter-bar--compact">
      <FilterChip
        id="comp-org"
        label={formatMessage({ id: 'evaluation.orgUnitShort' })}
        value={organizationUnitId}
        onChange={setOrganizationUnitId}
        disabled={selectionLocked}
      >
        {orgUnits.map((unit) => (
          <option key={unit.id} value={unit.id}>
            {unit.name}
          </option>
        ))}
      </FilterChip>
      <FilterChip
        id="comp-year"
        label={formatMessage({ id: 'common.year' })}
        value={year}
        onChange={setYear}
        disabled={selectionLocked}
      >
        {yearOptions.map((y) => (
          <option key={y} value={y}>
            {y}
          </option>
        ))}
      </FilterChip>
    </div>
  );

  const previewSwitch = (
    <div
      className="view-switch"
      role="group"
      aria-label={formatMessage({ id: 'admin.compensation.previewView' })}
    >
      {(['rating', 'salary'] as const).map((view) => (
        <button
          key={view}
          type="button"
          className={`view-switch__btn${previewView === view ? ' is-active' : ''}`}
          aria-pressed={previewView === view}
          onClick={() => setPreviewView(view)}
        >
          {formatMessage({
            id:
              view === 'rating'
                ? 'admin.compensation.previewByRating'
                : 'admin.compensation.previewBySalary',
          })}
        </button>
      ))}
    </div>
  );

  return (
    <div className="compensation-params">
      <div className="compensation-params__layout">
        <FormSection
          title={formatMessage({ id: 'admin.parameters' })}
          actions={selector}
          className="compensation-params__form"
        >
          <form className="admin-form" onSubmit={handleSave}>
            <div className="form-grid admin-form__grid compensation-params__grid">
              <div className="form-row">
                <FormLabelWithHint
                  htmlFor="comp-pool"
                  hint={formatMessage({
                    id: COMPENSATION_FIELD_HINT_KEYS.monetaryPool as never,
                  })}
                >
                  {formatMessage({ id: 'admin.compensation.monetaryPool' })}
                </FormLabelWithHint>
                <input
                  id="comp-pool"
                  type="number"
                  min="1"
                  step="1"
                  value={form.monetaryPool}
                  onChange={(e) => updateField('monetaryPool', e.target.value)}
                  required
                />
              </div>

              <div className="form-row">
                <label htmlFor="comp-currency">
                  {formatMessage({ id: 'common.currency' })}
                </label>
                <input
                  id="comp-currency"
                  type="text"
                  maxLength={3}
                  value={form.currency}
                  onChange={(e) =>
                    updateField('currency', e.target.value.toUpperCase())
                  }
                  required
                />
              </div>

              <div className="form-row">
                <FormLabelWithHint
                  htmlFor="comp-threshold"
                  hint={formatMessage({
                    id: COMPENSATION_FIELD_HINT_KEYS.acceptablePerformanceRating as never,
                  })}
                >
                  {formatMessage({
                    id: 'admin.compensation.acceptablePerformanceThreshold',
                  })}
                </FormLabelWithHint>
                <input
                  id="comp-threshold"
                  type="number"
                  min="1"
                  max="5"
                  step="0.1"
                  value={form.acceptablePerformanceRating}
                  onChange={(e) =>
                    updateField('acceptablePerformanceRating', e.target.value)
                  }
                  required
                />
              </div>

              <div className="form-row">
                <FormLabelWithHint
                  htmlFor="comp-exponent"
                  hint={formatMessage({
                    id: COMPENSATION_FIELD_HINT_KEYS.exponent as never,
                  })}
                >
                  {formatMessage({ id: 'admin.compensation.exponent' })}
                </FormLabelWithHint>
                <input
                  id="comp-exponent"
                  type="number"
                  min="0.1"
                  step="0.1"
                  value={form.exponent}
                  onChange={(e) => updateField('exponent', e.target.value)}
                  required
                />
              </div>

              <div className="form-row">
                <FormLabelWithHint
                  htmlFor="comp-dependency"
                  hint={formatMessage({
                    id: COMPENSATION_FIELD_HINT_KEYS.dependencyWeight as never,
                  })}
                >
                  {formatMessage({ id: 'admin.compensation.dependencyWeight' })}
                </FormLabelWithHint>
                <input
                  id="comp-dependency"
                  type="number"
                  min="0.01"
                  step="0.01"
                  value={form.dependencyWeight}
                  onChange={(e) =>
                    updateField('dependencyWeight', e.target.value)
                  }
                  required
                />
              </div>

              <div className="form-row">
                <FormLabelWithHint
                  htmlFor="comp-negative"
                  hint={formatMessage({
                    id: COMPENSATION_FIELD_HINT_KEYS.allowNegativeVariable as never,
                  })}
                >
                  {formatMessage({
                    id: 'admin.compensation.allowNegativeVariable',
                  })}
                </FormLabelWithHint>
                <select
                  id="comp-negative"
                  value={form.allowNegativeVariable ? '1' : '0'}
                  onChange={(e) =>
                    updateField('allowNegativeVariable', e.target.value === '1')
                  }
                >
                  <option value="0">
                    {formatMessage({ id: 'common.no' })}
                  </option>
                  <option value="1">
                    {formatMessage({ id: 'common.yes' })}
                  </option>
                </select>
              </div>
            </div>

            <div className="form-section__footer compensation-params__actions">
              <button
                type="submit"
                className="btn btn-primary"
                disabled={actionsDisabled}
              >
                {saving
                  ? formatMessage({ id: 'buttons.saving' })
                  : existingId
                    ? formatMessage({ id: 'buttons.saveChanges' })
                    : formatMessage({
                        id: 'admin.compensation.createParameters',
                      })}
              </button>
              {existingId ? (
                <div className="compensation-params__actions-calc">
                  <button
                    type="button"
                    className="btn btn-accent"
                    disabled={actionsDisabled}
                    onClick={handleCalculate}
                  >
                    {calculating
                      ? formatMessage({ id: 'buttons.calculating' })
                      : formatMessage({
                          id: 'admin.compensation.calculateCompensation',
                        })}
                  </button>
                </div>
              ) : null}
            </div>
          </form>
        </FormSection>

        <FormSection
          title={formatMessage({ id: 'admin.compensation.previewTitle' })}
          titleHint={formatMessage({
            id: previewsSalary
              ? 'admin.compensation.previewBySalaryHint'
              : 'admin.compensation.previewHint',
          })}
          actions={previewSwitch}
          className="compensation-params__chart"
        >
          <div className="compensation-preview-settings">
            {previewsSalary ? (
              <ul className="chart-legend">
                <li>
                  <span
                    className="chart-legend__line chart-legend__line--dashed"
                    aria-hidden
                  />
                  {formatMessage(
                    { id: 'admin.compensation.previewEqualShare' },
                    {
                      amount: `${formatNumber(PREVIEW_EQUAL_SHARE)} ${previewCurrency}`,
                    },
                  )}
                </li>
              </ul>
            ) : (
              <div className="compensation-preview-settings__grid">
                <div className="form-row">
                  <FormLabelWithHint
                    htmlFor="comp-reference-salary"
                    hint={formatMessage({
                      id: COMPENSATION_FIELD_HINT_KEYS.referenceSalary as never,
                    })}
                  >
                    {formatMessage({
                      id: 'admin.compensation.referenceSalary',
                    })}
                  </FormLabelWithHint>
                  <input
                    id="comp-reference-salary"
                    type="number"
                    min="1"
                    step="1"
                    value={previewProfile.referenceSalary}
                    onChange={(e) =>
                      updatePreviewField('referenceSalary', e.target.value)
                    }
                  />
                </div>
              </div>
            )}
          </div>

          {loading ? (
            <div className="empty">
              {formatMessage({ id: 'common.loading' })}
            </div>
          ) : previewBars.length === 0 ? (
            <div className="analytics-chart analytics-chart--empty">
              <p>
                {formatMessage({
                  id: 'admin.compensation.enterValidParamsForChart',
                })}
              </p>
            </div>
          ) : (
            <CompensationPreviewChart
              bars={previewBars}
              currency={previewCurrency}
              ariaLabel={formatMessage({
                id: previewsSalary
                  ? 'charts.compensationPreviewBySalaryAria'
                  : 'charts.compensationPreviewAria',
              })}
              axisTitle={
                previewsSalary
                  ? formatMessage({ id: 'charts.monthlySalary' })
                  : undefined
              }
              reference={previewsSalary ? PREVIEW_EQUAL_SHARE : undefined}
            />
          )}
        </FormSection>
      </div>
    </div>
  );
}
