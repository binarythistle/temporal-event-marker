using Temporalio.Api.Enums.V1;
using Temporalio.Api.History.V1;

internal static class EventSummary
{
    public static string Summarize(HistoryEvent ev) => ev.EventType switch
    {
        EventType.WorkflowExecutionStarted =>
            ev.WorkflowExecutionStartedEventAttributes?.WorkflowType?.Name ?? "",

        EventType.WorkflowExecutionFailed =>
            ev.WorkflowExecutionFailedEventAttributes?.Failure?.Message ?? "",

        EventType.WorkflowExecutionTerminated =>
            ev.WorkflowExecutionTerminatedEventAttributes?.Reason ?? "",

        EventType.WorkflowExecutionContinuedAsNew =>
            $"new run: {ev.WorkflowExecutionContinuedAsNewEventAttributes?.NewExecutionRunId ?? ""}",

        EventType.WorkflowExecutionSignaled =>
            $"signal: {ev.WorkflowExecutionSignaledEventAttributes?.SignalName ?? ""}",

        EventType.WorkflowExecutionUpdateAccepted =>
            $"update: {ev.WorkflowExecutionUpdateAcceptedEventAttributes?.ProtocolInstanceId ?? ""}",

        EventType.WorkflowExecutionUpdateCompleted =>
            $"update: {ev.WorkflowExecutionUpdateCompletedEventAttributes?.Meta?.UpdateId ?? ""}",

        EventType.WorkflowExecutionUpdateRejected =>
            $"update: {ev.WorkflowExecutionUpdateRejectedEventAttributes?.ProtocolInstanceId ?? ""}",

        EventType.ActivityTaskScheduled =>
            ev.ActivityTaskScheduledEventAttributes?.ActivityType?.Name ?? "",

        EventType.ActivityTaskStarted =>
            FormatRetryAttempt(
                ev.ActivityTaskStartedEventAttributes?.Attempt,
                ev.ActivityTaskStartedEventAttributes?.LastFailure?.Message),

        EventType.ActivityTaskFailed =>
            ev.ActivityTaskFailedEventAttributes?.Failure?.Message ?? "",

        EventType.ActivityTaskTimedOut =>
            ev.ActivityTaskTimedOutEventAttributes?.Failure?.Message ?? "",

        EventType.TimerStarted =>
            FormatTimer(
                ev.TimerStartedEventAttributes?.TimerId,
                ev.TimerStartedEventAttributes?.StartToFireTimeout?.ToTimeSpan()),

        EventType.TimerFired =>
            $"timer: {ev.TimerFiredEventAttributes?.TimerId ?? ""}",

        EventType.TimerCanceled =>
            $"timer: {ev.TimerCanceledEventAttributes?.TimerId ?? ""}",

        EventType.MarkerRecorded =>
            $"marker: {ev.MarkerRecordedEventAttributes?.MarkerName ?? ""}",

        EventType.StartChildWorkflowExecutionInitiated =>
            ev.StartChildWorkflowExecutionInitiatedEventAttributes?.WorkflowType?.Name ?? "",

        EventType.ChildWorkflowExecutionStarted =>
            ev.ChildWorkflowExecutionStartedEventAttributes?.WorkflowExecution?.WorkflowId ?? "",

        EventType.ChildWorkflowExecutionCompleted =>
            ev.ChildWorkflowExecutionCompletedEventAttributes?.WorkflowExecution?.WorkflowId ?? "",

        EventType.ChildWorkflowExecutionFailed =>
            ev.ChildWorkflowExecutionFailedEventAttributes?.WorkflowExecution?.WorkflowId ?? "",

        EventType.SignalExternalWorkflowExecutionInitiated =>
            $"signal: {ev.SignalExternalWorkflowExecutionInitiatedEventAttributes?.SignalName ?? ""} -> {ev.SignalExternalWorkflowExecutionInitiatedEventAttributes?.WorkflowExecution?.WorkflowId ?? ""}",

        EventType.WorkflowTaskFailed =>
            ev.WorkflowTaskFailedEventAttributes?.Failure?.Message ?? "",

        _ => "",
    };

    public static int? GetAttempt(HistoryEvent ev) => ev.EventType switch
    {
        EventType.ActivityTaskStarted => ev.ActivityTaskStartedEventAttributes?.Attempt,
        _ => null,
    };

    private static string FormatRetryAttempt(int? attempt, string? lastFailureMessage)
    {
        if (attempt is null or <= 1) return "";
        return string.IsNullOrEmpty(lastFailureMessage)
            ? $"attempt {attempt}"
            : $"attempt {attempt} · {lastFailureMessage}";
    }

    private static string FormatTimer(string? id, TimeSpan? duration)
    {
        if (string.IsNullOrEmpty(id) && duration is null) return "";
        if (duration is null) return $"timer: {id}";
        return $"timer: {id} ({FormatDuration(duration.Value)})";
    }

    private static string FormatDuration(TimeSpan d) =>
        d.TotalSeconds < 60 ? $"{d.TotalSeconds:0.##}s"
        : d.TotalMinutes < 60 ? $"{d.TotalMinutes:0.##}m"
        : $"{d.TotalHours:0.##}h";
}
