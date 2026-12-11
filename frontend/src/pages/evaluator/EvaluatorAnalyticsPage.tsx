import { useCallback, useEffect, useState } from 'react';
import { api } from '../../api/client';
import type { EvaluatorAnalytics } from '../../api/types';
import { AppLayout } from '../../components/AppLayout';
import { LoadingEmpty } from '../../components/common/LoadingEmpty';
import { EvaluatorAnalyticsView } from '../../components/analytics/EvaluatorAnalyticsView';
import { useToast } from '../../hooks';
import {
  DEFAULT_COMPARISON_STATUSES,
  type ComparisonStatus,
} from '../../utils/ratingShares';
import { currentYear } from '../../utils/status';
import { useIntl } from '../../i18n';

export function EvaluatorAnalyticsPage() {
  const { formatMessage } = useIntl();
  const toast = useToast();
  const [year, setYear] = useState(currentYear);
  const [comparisonStatuses, setComparisonStatuses] = useState<
    ComparisonStatus[]
  >([...DEFAULT_COMPARISON_STATUSES]);
  const [analytics, setAnalytics] = useState<EvaluatorAnalytics | null>(null);
  const [loading, setLoading] = useState(true);

  const load = useCallback(async () => {
    setLoading(true);
    try {
      const data = await api.get<EvaluatorAnalytics>(
        `/api/evaluator/analytics?year=${year}`,
      );
      setAnalytics(data);
    } catch (e) {
      toast.error(
        e instanceof Error
          ? e.message
          : formatMessage({ id: 'errors.analyticsLoadFailed' }),
      );
      setAnalytics(null);
    } finally {
      setLoading(false);
    }
  }, [year, formatMessage, toast]);

  useEffect(() => {
    load();
  }, [load]);

  return (
    <AppLayout title={formatMessage({ id: 'admin.analytics' })}>
      {loading || !analytics ? (
        <LoadingEmpty
          loading={loading}
          emptyMessage={formatMessage({
            id: 'controller.analyticsUnavailable',
          })}
        />
      ) : (
        <EvaluatorAnalyticsView
          analytics={analytics}
          year={year}
          onYearChange={setYear}
          comparisonStatuses={comparisonStatuses}
          onComparisonStatusesChange={setComparisonStatuses}
        />
      )}
    </AppLayout>
  );
}
