import { describe, expect, it } from 'vitest';
import type { EvaluationSummary } from '../api/types';
import { classifyForController } from './controllerBuckets';
import {
  classifyEvaluation,
  evaluationDisplayClass,
  isReturnedEvaluation,
} from './evaluationBuckets';

function evaluation(patch: Partial<EvaluationSummary>): EvaluationSummary {
  return {
    id: 1,
    employeeId: 10,
    employeeFullName: 'Ana Anić',
    organizationUnitName: 'Razvoj',
    evaluatorEmployeeId: 2,
    evaluatorFullName: 'Milan Petrović',
    controllerEmployeeId: 3,
    controllerFullName: 'Jelena Jović',
    year: 2026,
    quarter: 1,
    status: 'Draft',
    overallAverage: null,
    descriptiveRatingName: null,
    submittedAt: null,
    approvedAt: null,
    version: 1,
    goalsPlanningComplete: true,
    ...patch,
  };
}

describe('classifyEvaluation', () => {
  it('puts an evaluation returned for revision in the returned bucket', () => {
    const returned = evaluation({
      status: 'Returned',
      controllerComment: 'Dopuniti merila.',
    });

    expect(classifyEvaluation(returned)).toBe('returned');
    expect(isReturnedEvaluation(returned)).toBe(true);
    expect(evaluationDisplayClass(returned)).toBe('badge badge-returned');
    expect(classifyForController(returned)).toBe('returned');
  });

  it('reads the status, not the controller comment', () => {
    // Before the Returned status a draft with a controller comment was a
    // returned evaluation; now it is an ordinary draft.
    const draft = evaluation({ controllerComment: 'Stari komentar.' });

    expect(classifyEvaluation(draft)).toBe('unrated');
    expect(isReturnedEvaluation(draft)).toBe(false);
    expect(classifyForController(draft)).toBeNull();
  });

  it('keeps drafts in planning until the plan is agreed', () => {
    expect(
      classifyEvaluation(evaluation({ goalsPlanningComplete: false })),
    ).toBe('planning');
  });
});
