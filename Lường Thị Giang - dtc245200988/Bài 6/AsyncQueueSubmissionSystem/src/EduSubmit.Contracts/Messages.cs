public static class MessagingNames
{
    public const string GradingQueue = "edusubmit.grading.jobs";
}
public sealed record SubmitAssignmentRequest(
    int AssignmentId, string StudentId, string AnswerText, int Priority = 1);
public sealed record GradingJobMessage(
    int SubmissionId, int AssignmentId, string StudentId,
    string AnswerText, DateTimeOffset SubmittedAt, int Priority = 1);
public sealed record SubmissionAcceptedResponse(
    int SubmissionId, string Status, string StatusUrl);
public sealed record SubmissionStatusResponse(
    int SubmissionId, string Status);