import type { IntlFormatters } from 'react-intl';
import type { EvaluationContent } from '../api/types';
import { formatDateTime } from './formatLocale';
import { formatGoalWeight } from './goalsPlanning';
import { formatMeasureTypeName } from './measureRatingDefaults';

type FormatMessage = IntlFormatters['formatMessage'];

/**
 * Jedna izmenjena vrednost, pre i posle. Kod teksta `null` znači da ga nije
 * bilo (dodat je) ili da ga više nema (obrisan je).
 */
export interface ChangedValue {
  label: string | null;
  before: string | null;
  after: string | null;
  isText: boolean;
}

/** Stavka ocene i sve što je na njoj izmenjeno: „Cilj 2“, ocena i komentar. */
export interface VersionChange {
  item: string;
  values: ChangedValue[];
}

const TRAINING_FIELDS = [
  ['attended', 'trainingDescription'],
  ['missingKnowledge', 'knowledgeDescription'],
  ['selfDevelopment', 'developmentDescription'],
  ['evaluatorComment', 'evaluatorComment'],
] as const;

/** Tačne razlike između dve uzastopne verzije, redom kojim stoje u prikazu. */
export function describeChanges(
  before: EvaluationContent,
  after: EvaluationContent,
  formatMessage: FormatMessage,
): VersionChange[] {
  const label = (id: string, values?: Record<string, number>) =>
    formatMessage({ id }, values) as string;
  const list: VersionChange[] = [];
  const add = (item: string, values: ChangedValue[]) => {
    const changed = values.filter((value) => value.before !== value.after);
    if (changed.length > 0) list.push({ item, values: changed });
  };
  const text = (
    id: string | null,
    a: string | null | undefined,
    b: string | null | undefined,
  ): ChangedValue => ({
    label: id && label(id),
    before: a ?? null,
    after: b ?? null,
    isText: true,
  });
  const value = (
    id: string | null,
    a: string | null | undefined,
    b: string | null | undefined,
  ): ChangedValue => ({
    label: id && label(id),
    before: a ?? '/',
    after: b ?? '/',
    isText: false,
  });
  const rating = (a?: { value: number }, b?: { value: number }) =>
    value(
      'evaluation.rating',
      a?.value ? String(a.value) : null,
      b?.value ? String(b.value) : null,
    );
  const yesNo = (yes: boolean) => label(yes ? 'common.yes' : 'common.no');
  const date = (at: string | null) => at && formatDateTime(at);
  const average = (a: number | null) => a?.toFixed(2);

  add(label('evaluation.conditionsFulfilledShort'), [
    value(
      null,
      yesNo(before.conditionsFulfilled),
      yesNo(after.conditionsFulfilled),
    ),
    text(
      'common.comment',
      before.conditionsNotMetComment,
      after.conditionsNotMetComment,
    ),
  ]);

  // Ciljevi nemaju oznaku u istoriji, pa se porede po rednom broju. Kad se plan
  // postavi, broj i redosled ciljeva se više ne menjaju.
  const goalCount = Math.max(before.goals.length, after.goals.length);
  for (let index = 0; index < goalCount; index++) {
    const a = before.goals[index];
    const b = after.goals[index];
    add(label('evaluation.history.goal', { index: index + 1 }), [
      text('common.description', a?.description, b?.description),
      value(
        'evaluation.goalShare',
        formatGoalWeight(a?.weight ?? null),
        formatGoalWeight(b?.weight ?? null),
      ),
      rating(a?.rating, b?.rating),
      text('common.comment', a?.comment, b?.comment),
    ]);
  }

  for (const key of ['conditions', 'criteria'] as const) {
    const count = Math.max(before[key].length, after[key].length);
    add(
      label(`evaluation.${key}Title`),
      Array.from({ length: count }, (_, index) => ({
        ...text(null, before[key][index], after[key][index]),
        label: String(index + 1),
      })),
    );
  }

  // Merilo kojeg u prethodnoj verziji nema još nije bilo ocenjeno.
  const measureIds = new Set(
    [...before.measures, ...after.measures].map((m) => m.measureTypeId),
  );
  for (const id of measureIds) {
    const a = before.measures.find((m) => m.measureTypeId === id);
    const b = after.measures.find((m) => m.measureTypeId === id);
    add(formatMeasureTypeName(formatMessage as never, b ?? a ?? {}), [
      rating(a?.rating, b?.rating),
      text('common.comment', a?.comment, b?.comment),
    ]);
  }

  add(
    label('evaluation.trainingAndDevelopment'),
    TRAINING_FIELDS.map(([id, field]) =>
      text(
        `evaluation.trainingFields.${id}`,
        before.training[field],
        after.training[field],
      ),
    ),
  );

  add(label('evaluation.conversation'), [
    value(
      'evaluation.conversationDate',
      date(before.conversationAt),
      date(after.conversationAt),
    ),
    text('evaluation.note', before.evaluatorComment, after.evaluatorComment),
  ]);

  add(label('evaluation.average'), [
    value(
      'evaluation.summaryGoals',
      average(before.goalsAverage),
      average(after.goalsAverage),
    ),
    value(
      'evaluation.summaryMeasures',
      average(before.measuresAverage),
      average(after.measuresAverage),
    ),
    value(
      'evaluation.summaryOverall',
      average(before.overallAverage),
      average(after.overallAverage),
    ),
    value(
      'evaluation.descriptiveLabel',
      before.descriptiveRatingName,
      after.descriptiveRatingName,
    ),
  ]);

  return list;
}
