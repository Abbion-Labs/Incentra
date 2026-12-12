import { useEffect, useState } from 'react';
import { useParams } from 'react-router-dom';
import { api } from '../../api/client';
import type { EvaluationDetail } from '../../api/types';
import { CardSkeleton } from '../../components/common/LoadingSkeleton';
import { ControllerDecisionPanel } from '../../components/evaluation/ControllerDecisionPanel';
import { EvaluationPlanningOverview } from '../../components/evaluation/EvaluationPlanningOverview';
import {
  MeasuresEditorSection,
  type MeasureDraft,
} from '../../components/evaluation/MeasuresEditorSection';
import { TrainingSection } from '../../components/evaluation/TrainingSection';
import { AppLayout } from '../../components/AppLayout';
import { useAuth } from '../../auth/AuthContext';
import { useEmployee, useEvaluation, useLookups, useToast } from '../../hooks';
import { useIntl } from '../../i18n';
import { EvaluationHistoryButton } from '../evaluator/components/EvaluationHistoryButton';
import { GoalsPlanningEmployeeCard } from '../evaluator/components/GoalsPlanningEmployeeCard';
import {
  EvaluationScoresSummary,
  EvaluationStatusSummary,
} from '../evaluator/components/EvaluationRatingMeta';
import { detailHasIncompleteRatings } from '../../utils/scoring';
import { measuresWithRatingComments } from '../../utils/measureRatingDefaults';

export function ControllerReviewPage() {
  const { formatMessage } = useIntl();
  const { id } = useParams<{ id: string }>();
  const toast = useToast();
  const { ratingLevels, measureTypes } = useLookups();
  const { evaluation, setEvaluation, loading, error } = useEvaluation(id);
  const employee = useEmployee(evaluation?.employeeId);
  const [saving, setSaving] = useState(false);
  const [decisionComment, setDecisionComment] = useState('');
  const [measures, setMeasures] = useState<MeasureDraft[]>([]);
  const [trainingsAttended, setTrainingsAttended] = useState('');
  const [missingKnowledgeSkills, setMissingKnowledgeSkills] = useState('');
  const [selfDevelopmentSuggestions, setSelfDevelopmentSuggestions] =
    useState('');
  const [trainingEvaluatorComment, setTrainingEvaluatorComment] = useState('');

  const { activeRole, user } = useAuth();
  // Odlučuje samo kontrolor upisan na oceni. Admin i kontrolor koji je
  // zaposlenog preuzeo posle slanja ocenu samo gledaju.
  const isAwaitingReview =
    evaluation?.status === 'Submitted' || evaluation?.status === 'UnderReview';
  const isAssignedController =
    user?.employeeId != null &&
    evaluation?.controllerEmployeeId === user.employeeId;
  const canReview =
    activeRole === 'CONTROLLER' && isAssignedController && isAwaitingReview;
  const incompleteRatings = evaluation
    ? detailHasIncompleteRatings(evaluation)
    : false;

  useEffect(() => {
    if (error) toast.error(error);
  }, [error, toast]);

  useEffect(() => {
    if (!evaluation) return;
    setMeasures(
      measuresWithRatingComments(
        evaluation.measures,
        measureTypes,
        ratingLevels,
        formatMessage,
      ),
    );
    setTrainingsAttended(evaluation.training?.trainingDescription ?? '');
    setMissingKnowledgeSkills(evaluation.training?.knowledgeDescription ?? '');
    setSelfDevelopmentSuggestions(
      evaluation.training?.developmentDescription ?? '',
    );
    setTrainingEvaluatorComment(evaluation.training?.evaluatorComment ?? '');
  }, [
    evaluation?.id,
    evaluation?.version,
    measureTypes,
    ratingLevels,
    formatMessage,
  ]);

  // Komentar odluke uvek počinje prazan: raniji komentar vraćanja na doradu se prikazuje posebno
  // i ne sme da se greškom sačuva kao komentar odobrenja.
  useEffect(() => {
    setDecisionComment('');
  }, [evaluation?.id]);

  // Odluka je jedan zahtev: server ocenu koja još čeka sam prvo stavlja na pregled.
  async function approve() {
    if (!evaluation) return;
    setSaving(true);
    try {
      const updated = await api.post<EvaluationDetail>(
        `/api/evaluations/${evaluation.id}/approve`,
        {
          version: evaluation.version,
          controllerComment: decisionComment.trim() || null,
        },
      );
      setEvaluation(updated);
      toast.success(formatMessage({ id: 'alerts.evaluationApproved' }));
    } catch (e) {
      toast.error(
        e instanceof Error
          ? e.message
          : formatMessage({ id: 'errors.approveFailed' }),
      );
    } finally {
      setSaving(false);
    }
  }

  async function returnForRevision() {
    if (!evaluation) return;
    if (!decisionComment.trim()) {
      toast.warning(formatMessage({ id: 'errors.revisionCommentRequired' }));
      return;
    }
    setSaving(true);
    try {
      const updated = await api.post<EvaluationDetail>(
        `/api/evaluations/${evaluation.id}/return-for-revision`,
        {
          version: evaluation.version,
          revisionComment: decisionComment.trim(),
        },
      );
      setEvaluation(updated);
      toast.success(formatMessage({ id: 'alerts.evaluationReturned' }));
      setDecisionComment('');
    } catch (e) {
      toast.error(
        e instanceof Error
          ? e.message
          : formatMessage({ id: 'errors.returnFailed' }),
      );
    } finally {
      setSaving(false);
    }
  }

  if (loading || !evaluation) {
    return (
      <AppLayout title={formatMessage({ id: 'controller.reviewTitle' })}>
        {loading ? (
          <>
            <CardSkeleton lines={2} />
            <CardSkeleton lines={5} />
          </>
        ) : (
          <div className="empty-state">
            <p className="empty-state__title">
              {formatMessage({ id: 'errors.evaluationNotFound' })}
            </p>
          </div>
        )}
      </AppLayout>
    );
  }

  return (
    <AppLayout
      title={formatMessage(
        { id: 'controller.reviewTitleWithName' },
        { name: evaluation.employeeFullName },
      )}
    >
      <div className="form-page">
        <GoalsPlanningEmployeeCard
          evaluation={evaluation}
          employee={employee}
          showEvaluator
          showStatusHistory
          employeeAnalyticsPath={`/controller/employees/${evaluation.employeeId}`}
          ratingAside={
            <>
              <EvaluationStatusSummary
                evaluation={evaluation}
                showStatusHistory
              />
              <EvaluationHistoryButton evaluation={evaluation} />
            </>
          }
          footer={
            isAwaitingReview && evaluation.rejectionReason ? (
              <div className="alert alert-info goals-employee-card__controller-comment">
                <strong>
                  {formatMessage({
                    id: 'evaluation.previousRevisionReasonLabel',
                  })}
                </strong>{' '}
                {evaluation.rejectionReason}
              </div>
            ) : evaluation.controllerComment && !canReview ? (
              <div className="alert alert-info goals-employee-card__controller-comment">
                <strong>
                  {formatMessage({ id: 'evaluation.controllerCommentLabel' })}
                </strong>{' '}
                {evaluation.controllerComment}
              </div>
            ) : undefined
          }
        />

        <EvaluationPlanningOverview
          evaluation={evaluation}
          ratingLevels={ratingLevels}
          editable={false}
          onEvaluationChange={setEvaluation}
          showConditionsToggle
          conditionsFulfilled={evaluation.conditionsFulfilled !== false}
          conditionsNotMetComment={evaluation.conditionsNotMetComment ?? ''}
        />

        {evaluation.conditionsFulfilled !== false && (
          <>
            <MeasuresEditorSection
              measures={measures}
              measureTypes={measureTypes}
              ratingLevels={ratingLevels}
              editable={false}
              onMeasuresChange={setMeasures}
            />

            <TrainingSection
              trainingsAttended={trainingsAttended}
              missingKnowledgeSkills={missingKnowledgeSkills}
              selfDevelopmentSuggestions={selfDevelopmentSuggestions}
              evaluatorComment={trainingEvaluatorComment}
              editable={false}
              onTrainingsAttendedChange={setTrainingsAttended}
              onMissingKnowledgeSkillsChange={setMissingKnowledgeSkills}
              onSelfDevelopmentSuggestionsChange={setSelfDevelopmentSuggestions}
              onEvaluatorCommentChange={setTrainingEvaluatorComment}
            />
          </>
        )}

        <section className="evaluation-submit-footer">
          {evaluation.conditionsFulfilled !== false && (
            <EvaluationScoresSummary
              evaluation={evaluation}
              incompleteRatings={incompleteRatings}
            />
          )}
          {canReview && (
            <ControllerDecisionPanel
              comment={decisionComment}
              saving={saving}
              onCommentChange={setDecisionComment}
              onApprove={approve}
              onReturnForRevision={returnForRevision}
            />
          )}
        </section>
      </div>
    </AppLayout>
  );
}
