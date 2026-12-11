namespace VariableCompensation.Domain.Enums;

public enum EvaluationStatus
{
    Draft = 0,
    Submitted = 1,
    UnderReview = 2,
    Approved = 3,

    /// <summary>
    /// Returned for revision by the controller: the evaluator corrects the ratings, comments and training and sends
    /// it again. The controller's reason is in ControllerComment and RejectionReason.
    /// </summary>
    Returned = 4,
}
