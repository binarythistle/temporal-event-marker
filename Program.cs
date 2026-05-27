using Google.Protobuf;
using Temporalio.Api.Common.V1;
using Temporalio.Api.Enums.V1;
using Temporalio.Api.WorkflowService.V1;
using Temporalio.Client;

var builder = WebApplication.CreateBuilder(args);

var temporalTarget = builder.Configuration["Temporal:Target"] ?? "localhost:7233";
var temporalNamespace = builder.Configuration["Temporal:Namespace"] ?? "default";
var temporalApiKey = builder.Configuration["Temporal:ApiKey"];

var indentedJsonFormatter = new JsonFormatter(
    JsonFormatter.Settings.Default.WithIndentation("  "));

builder.Services.AddSingleton(new MarkerStore(Path.Combine(builder.Environment.ContentRootPath, "markers.json")));
builder.Services.AddSingleton(new RegionStore(Path.Combine(builder.Environment.ContentRootPath, "regions.json")));

builder.Services.AddSingleton<ITemporalClient>(sp =>
{
    var logger = sp.GetRequiredService<ILogger<Program>>();
    var options = new TemporalClientConnectOptions(temporalTarget)
    {
        Namespace = temporalNamespace,
    };
    if (!string.IsNullOrWhiteSpace(temporalApiKey))
    {
        options.ApiKey = temporalApiKey;
        options.Tls = new TlsOptions();
    }
    var client = TemporalClient.ConnectAsync(options).GetAwaiter().GetResult();
    logger.LogInformation(
        "Connected to Temporal at {Target}, namespace '{Namespace}' ({Mode})",
        temporalTarget, temporalNamespace,
        string.IsNullOrWhiteSpace(temporalApiKey) ? "no API key" : "API key + TLS");
    return client;
});

var app = builder.Build();

_ = app.Services.GetRequiredService<ITemporalClient>();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/workflows", async (ITemporalClient client) =>
{
    var results = new List<WorkflowListItem>();
    await foreach (var wf in client.ListWorkflowsAsync(""))
    {
        results.Add(new WorkflowListItem(
            wf.Id,
            wf.RunId,
            wf.WorkflowType,
            wf.Status.ToString(),
            wf.StartTime));
        if (results.Count >= 50) break;
    }
    return results;
});

app.MapGet("/api/workflows/{workflowId}/{runId}/events", async (
    string workflowId, string runId, ITemporalClient client) =>
{
    var executionRef = new Temporalio.Api.Common.V1.WorkflowExecution { WorkflowId = workflowId, RunId = runId };
    var describe = await client.WorkflowService.DescribeWorkflowExecutionAsync(new DescribeWorkflowExecutionRequest
    {
        Namespace = temporalNamespace,
        Execution = executionRef,
    });

    var events = new List<EventDto>();
    var activityIdToScheduledEventId = new Dictionary<string, long>();
    string? sdkName = null;
    string? sdkVersion = null;
    ByteString pageToken = ByteString.Empty;
    do
    {
        var resp = await client.WorkflowService.GetWorkflowExecutionHistoryAsync(new GetWorkflowExecutionHistoryRequest
        {
            Namespace = temporalNamespace,
            Execution = executionRef,
            MaximumPageSize = 1000,
            NextPageToken = pageToken,
        });
        foreach (var ev in resp.History.Events)
        {
            if (ev.EventType == EventType.ActivityTaskScheduled)
            {
                var actId = ev.ActivityTaskScheduledEventAttributes?.ActivityId;
                if (!string.IsNullOrEmpty(actId)) activityIdToScheduledEventId[actId] = ev.EventId;
            }
            if (sdkName is null && ev.EventType == EventType.WorkflowTaskCompleted)
            {
                var meta = ev.WorkflowTaskCompletedEventAttributes?.SdkMetadata;
                if (!string.IsNullOrEmpty(meta?.SdkName))
                {
                    sdkName = meta.SdkName;
                    sdkVersion = meta.SdkVersion;
                }
            }
            events.Add(new EventDto(
                ev.EventId,
                ev.EventTime.ToDateTime(),
                ev.EventType.ToString(),
                EventSummary.Summarize(ev),
                EventSummary.GetAttempt(ev),
                indentedJsonFormatter.Format(ev)));
        }
        pageToken = resp.NextPageToken;
    } while (!pageToken.IsEmpty);

    var pendingActivities = new List<PendingActivityDto>();
    foreach (var pa in describe.PendingActivities)
    {
        long? scheduledEventId = activityIdToScheduledEventId.TryGetValue(pa.ActivityId, out var id) ? id : null;
        pendingActivities.Add(new PendingActivityDto(
            pa.ActivityId,
            pa.ActivityType?.Name ?? "",
            scheduledEventId,
            pa.State.ToString(),
            pa.Attempt,
            pa.MaximumAttempts,
            pa.NextAttemptScheduleTime?.ToDateTime(),
            pa.LastFailure?.Message));
    }

    var statusEnum = describe.WorkflowExecutionInfo?.Status ?? WorkflowExecutionStatus.Unspecified;
    var status = statusEnum.ToString();
    var isClosed = statusEnum != WorkflowExecutionStatus.Running;
    return new EventsResponse(workflowId, runId, status, isClosed, events, pendingActivities, sdkName, sdkVersion);
});

app.MapGet("/api/markers", (string workflowId, string runId, MarkerStore store) =>
    store.ForRun(workflowId, runId));

app.MapPost("/api/markers", (CreateMarkerRequest req, MarkerStore store) =>
{
    if (string.IsNullOrWhiteSpace(req.WorkflowId) ||
        string.IsNullOrWhiteSpace(req.RunId) ||
        string.IsNullOrWhiteSpace(req.Label) ||
        string.IsNullOrWhiteSpace(req.Color))
    {
        return Results.BadRequest("workflowId, runId, label, color are required");
    }
    var marker = store.Add(req.WorkflowId, req.RunId, req.Label, req.Color, req.Timestamp);
    return Results.Ok(marker);
});

app.MapDelete("/api/markers/{id:guid}", (Guid id, MarkerStore store) =>
    store.Delete(id) ? Results.NoContent() : Results.NotFound());

app.MapGet("/api/regions", (string workflowId, string runId, RegionStore store) =>
    store.ForRun(workflowId, runId));

app.MapPost("/api/regions", (CreateRegionRequest req, RegionStore store) =>
{
    if (string.IsNullOrWhiteSpace(req.WorkflowId) ||
        string.IsNullOrWhiteSpace(req.RunId) ||
        string.IsNullOrWhiteSpace(req.Label) ||
        string.IsNullOrWhiteSpace(req.Color))
    {
        return Results.BadRequest("workflowId, runId, label, color are required");
    }
    if (req.StartEventId <= 0 || req.EndEventId <= 0)
    {
        return Results.BadRequest("startEventId and endEventId must be positive");
    }
    var region = store.Add(req.WorkflowId, req.RunId, req.StartEventId, req.EndEventId, req.Label, req.Color);
    return Results.Ok(region);
});

app.MapDelete("/api/regions/{id:guid}", (Guid id, RegionStore store) =>
    store.Delete(id) ? Results.NoContent() : Results.NotFound());

app.Run();

record WorkflowListItem(string WorkflowId, string RunId, string Type, string Status, DateTime StartTime);
record EventDto(long EventId, DateTime EventTime, string EventType, string Summary, int? Attempt, string RawJson);
record EventsResponse(string WorkflowId, string RunId, string Status, bool IsClosed, List<EventDto> Events, List<PendingActivityDto> PendingActivities, string? SdkName, string? SdkVersion);
record PendingActivityDto(
    string ActivityId,
    string ActivityType,
    long? ScheduledEventId,
    string State,
    int Attempt,
    int MaximumAttempts,
    DateTime? NextAttemptScheduleTime,
    string? LastFailure);
record CreateMarkerRequest(string WorkflowId, string RunId, string Label, string Color, DateTimeOffset Timestamp);
record CreateRegionRequest(string WorkflowId, string RunId, long StartEventId, long EndEventId, string Label, string Color);
