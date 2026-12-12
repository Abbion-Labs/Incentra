import type {
  EvaluationContent,
  EvaluationContentRating,
} from '../../../api/types';
import { FormSection } from '../../../components/forms/FormSection';
import { ReadOnlyText } from '../../../components/forms/ReadOnlyText';
import { useIntl } from '../../../i18n';
import { formatDateTime } from '../../../utils/formatLocale';
import { formatGoalWeight } from '../../../utils/goalsPlanning';
import { formatMeasureTypeName } from '../../../utils/measureRatingDefaults';
import { formatLocalizedRatingDisplay } from '../../../utils/ratingLevelLabels';
import { EvaluationScoresSummary } from './EvaluationRatingMeta';

const UNRATED: EvaluationContentRating = { value: 0, label: '/' };

interface ContentItem {
  text: string;
  weight?: number | null;
  comment?: string | null;
  rating?: EvaluationContentRating;
}

interface ComparedItem extends ContentItem {
  /** Ista stavka u prethodnoj verziji: `null` kad je nije bilo, a `undefined` kad nema sa čim da se poredi. */
  before?: ContentItem | null;
}

function changedClass(changed: boolean): string | undefined {
  return changed ? 'evaluation-history__changed' : undefined;
}

function isChanged({ before, ...item }: ComparedItem): boolean {
  if (before === undefined) return false;
  return (
    before === null ||
    before.text !== item.text ||
    before.weight !== item.weight ||
    before.comment !== item.comment ||
    before.rating?.value !== item.rating?.value
  );
}

/** Precrtana ranija vrednost; nema je kad je ista ili kad je nije ni bilo. */
function Earlier({
  before,
  now,
}: {
  before: string | null | undefined;
  now: string | null | undefined;
}) {
  if (!before || before === now) return null;
  return <del className="evaluation-history__earlier">{before}</del>;
}

/** Stavke jedne verzije; izmenjene su istaknute, a ranija vrednost precrtana. */
function ContentItemList({ items }: { items: ComparedItem[] }) {
  const { formatMessage } = useIntl();
  return (
    <ol className="plan-item-list">
      {items.map((item, index) => {
        const { before } = item;
        const weight = formatGoalWeight(item.weight ?? null);
        return (
          <li key={index} className={changedClass(isChanged(item))}>
            <span className="plan-item-list__index" aria-hidden>
              {index + 1}
            </span>
            <span className="plan-item-list__text">
              <Earlier before={before?.text} now={item.text} /> {item.text}
              {(item.comment || before?.comment) && (
                <span className="evaluation-history__comment">
                  <Earlier before={before?.comment} now={item.comment} />
                  {item.comment}
                </span>
              )}
            </span>
            {weight && (
              <span className="plan-item-list__meta">
                <Earlier
                  before={formatGoalWeight(before?.weight ?? null)}
                  now={weight}
                />{' '}
                {weight}
              </span>
            )}
            {item.rating && (
              <strong className="evaluation-history__rating">
                <Earlier
                  before={
                    before?.rating?.value ? String(before.rating.value) : null
                  }
                  now={String(item.rating.value)}
                />{' '}
                {formatLocalizedRatingDisplay(
                  formatMessage,
                  item.rating.value,
                  item.rating.label,
                )}
              </strong>
            )}
          </li>
        );
      })}
    </ol>
  );
}

/**
 * Sadržaj jedne verzije ocene. Namerno nema nijedno polje za unos ni dugme:
 * verzija se samo čita. Šta je izmenjeno u odnosu na `previous` je istaknuto.
 */
export function EvaluationContentView({
  content,
  previous,
}: {
  content: EvaluationContent;
  previous?: EvaluationContent;
}) {
  const { formatMessage } = useIntl();
  const trainingFields = [
    ['attended', 'trainingDescription'],
    ['missingKnowledge', 'knowledgeDescription'],
    ['selfDevelopment', 'developmentDescription'],
    ['evaluatorComment', 'evaluatorComment'],
  ] as const;
  const changed = (value: (from: EvaluationContent) => unknown) =>
    changedClass(previous != null && value(previous) !== value(content));
  // Stavke nemaju oznaku u istoriji, pa se porede po rednom broju.
  const compared = (value: (from: EvaluationContent) => ContentItem[]) => {
    const before = previous && value(previous);
    return value(content).map((item, index) => ({
      ...item,
      before: before && (before[index] ?? null),
    }));
  };

  return (
    <>
      {!content.conditionsFulfilled && (
        <FormSection
          title={`${formatMessage({ id: 'evaluation.conditionsFulfilledShort' })}: ${formatMessage({ id: 'common.no' })}`}
        >
          <div className={changed((from) => from.conditionsNotMetComment)}>
            <ReadOnlyText
              id="history-conditions-comment"
              label={formatMessage({
                id: 'evaluation.conditionsNotMetCommentLabel',
              })}
              value={content.conditionsNotMetComment ?? ''}
            />
          </div>
        </FormSection>
      )}

      {/* Kad uslovi nisu ispunjeni ništa se ne ocenjuje, isto kao na stranici ocene. */}
      {content.conditionsFulfilled && (
        <>
          <FormSection title={formatMessage({ id: 'evaluation.goalsTitle' })}>
            {content.goals.length > 0 ? (
              <ContentItemList
                items={compared((from) =>
                  from.goals.map((goal) => ({
                    ...goal,
                    text: goal.description,
                  })),
                )}
              />
            ) : (
              <p className="empty-inline">
                {formatMessage({ id: 'evaluation.noGoalsSet' })}
              </p>
            )}
          </FormSection>

          <div className="form-section-grid">
            {(['conditions', 'criteria'] as const).map(
              (key) =>
                content[key].length > 0 && (
                  <FormSection
                    key={key}
                    title={formatMessage({ id: `evaluation.${key}Title` })}
                  >
                    <ContentItemList
                      items={compared((from) =>
                        from[key].map((text) => ({ text })),
                      )}
                    />
                  </FormSection>
                ),
            )}
          </div>

          {content.measures.length > 0 && (
            <FormSection
              title={formatMessage({ id: 'evaluation.measuresTitle' })}
            >
              <ContentItemList
                items={content.measures.map((measure) => {
                  const text = formatMeasureTypeName(formatMessage, measure);
                  const before = previous?.measures.find(
                    (m) => m.measureTypeId === measure.measureTypeId,
                  );
                  // Merilo kojeg u prethodnoj verziji nema još nije bilo ocenjeno.
                  return {
                    text,
                    rating: measure.rating,
                    comment: measure.comment,
                    before: previous && {
                      text,
                      rating: before?.rating ?? UNRATED,
                      comment: before?.comment ?? null,
                    },
                  };
                })}
              />
            </FormSection>
          )}

          {trainingFields.some(([, field]) => content.training[field]) && (
            <FormSection
              title={formatMessage({ id: 'evaluation.trainingAndDevelopment' })}
            >
              <div className="form-list training-fields">
                {trainingFields.map(([key, field]) => (
                  <div
                    key={key}
                    className={changed((from) => from.training[field])}
                  >
                    <ReadOnlyText
                      id={`history-training-${key}`}
                      label={formatMessage({
                        id: `evaluation.trainingFields.${key}`,
                      })}
                      value={content.training[field] ?? ''}
                    />
                  </div>
                ))}
              </div>
            </FormSection>
          )}
        </>
      )}

      {(content.conversationAt || content.evaluatorComment) && (
        <FormSection title={formatMessage({ id: 'evaluation.conversation' })}>
          <div className="form-list">
            {content.conversationAt && (
              <div className={changed((from) => from.conversationAt)}>
                <ReadOnlyText
                  id="history-conversation-date"
                  label={formatMessage({ id: 'evaluation.conversationDate' })}
                  value={formatDateTime(content.conversationAt)}
                />
              </div>
            )}
            {content.evaluatorComment && (
              <div className={changed((from) => from.evaluatorComment)}>
                <ReadOnlyText
                  id="history-conversation-note"
                  label={formatMessage({ id: 'evaluation.note' })}
                  value={content.evaluatorComment}
                />
              </div>
            )}
          </div>
        </FormSection>
      )}

      {content.conditionsFulfilled && (
        <EvaluationScoresSummary
          evaluation={{ ...content, descriptiveRatingId: null }}
          incompleteRatings={content.overallAverage == null}
        />
      )}
    </>
  );
}
