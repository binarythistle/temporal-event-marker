# Temporal Event Viewer — Design

A small, self-hosted viewer for Temporal workflow histories that adds **markers** — colored, labeled annotations placed inline with events to help find specific moments during demos.

Markers are a visual aid only; they are stored locally and never written to Temporal.

---

## Design decisions

Each decision below was made by walking the design tree top-down, choosing the simplest option that satisfies the demo use case.

| # | Decision | Chosen approach | Why |
|---|---|---|---|
| 1 | **Marker trigger** | Button in the viewer UI | Demo flow stays fast; no coupling to the demo app. |
| 2 | **Marker label entry** | Always-visible label text box next to Add button; defaults to "Marker N" if blank | No modal interrupts the demo at the critical moment. |
| 3 | **Color** | User picks from ~5 primary color swatches per marker | Enables visual grouping (same color = related sequence). |
| 4 | **Start/end pairing** | Convention only — color is just a property; the system does not track pairs | Removes state-machine complexity; users bracket with same color by convention. |
| 5 | **Workflow scope (UI)** | List of recent workflows from namespace; click to open detail view; list auto-updates (no manual refresh) | Matches "I'm demoing, show me what's there" flow. Live updates were the user's primary annoyance with the existing Temporal UI. |
| 6 | **Page layout** | Two pages, browser navigation (list → detail) | Simplest plain-JS structure; URLs are shareable. |
| 7 | **Event row** | Compact one-line row (id, time, type, smart summary); click to expand raw JSON. Markers render as full-width colored bars between rows. | Scannable by default, full detail on demand. |
| 8 | **Event filter** | Hide `WorkflowTask*` machinery events by default; checkbox to show them | Cuts ~75% of noise during demos; pure client-side filter. |
| 9 | **Marker storage** | Single `markers.json` file on disk | Inspectable, no dependencies, fine for the data volume. |
| 10 | **Marker scope** | Per `(workflowId, runId)` | Re-running the same demo gives a clean slate; continue-as-new produces a fresh run. |
| 11 | **Marker edit affordances** | Delete only (`×` button); no rename or recolor | Faster to delete + re-add during a live demo than to fiddle with edit UI. |
| 12 | **Workflow list scope** | Latest ~50 workflows in the configured namespace, all statuses, newest first | No filter controls in v1; add later if needed. |
| 13 | **Polling cadence** | ~2 seconds for both pages | Snappy enough to feel live; stop polling on the detail page when the workflow closes. |
| 14 | **Server-side fetch strategy** | Full history per poll, no server cache | Trivial server; client diff-renders by `eventId` to avoid flicker. Acceptable up to a few thousand events per workflow. |
| 15 | **Connection config** | `appsettings.json`: target host, namespace, optional API key. Defaults to `localhost:7233`, namespace `default` | Works for local dev server out of the box; same config supports Temporal Cloud. |
| 16 | **Scope** | Read-only viewer — no signal/cancel/start controls | Keeps surface area minimal; other tools handle workflow control. |

---

## Recommended implementation

### Project shape

- `dotnet new web` (minimal API)
- NuGet: `Temporalio`
- Static files served from `wwwroot/`
  - `index.html` — workflow list page
  - `workflow.html` — event/marker detail page
  - `app.js` — shared JS (polling, rendering, marker controls)
  - `style.css` — minimal styling

### Temporal client

Single `TemporalClient` registered as a singleton in DI:

```csharp
var options = new TemporalClientConnectOptions(config["Temporal:Target"])
{
    Namespace = config["Temporal:Namespace"] ?? "default",
    // TLS / ApiKey set conditionally for Temporal Cloud
};
builder.Services.AddSingleton(_ => TemporalClient.ConnectAsync(options).GetAwaiter().GetResult());
```

### Marker store

A small singleton service wrapping the JSON file:

```csharp
public sealed class MarkerStore
{
    // Load on construct; lock-around-write; atomic File.Replace.
    IReadOnlyList<Marker> ForRun(string workflowId, string runId);
    Marker Add(string workflowId, string runId, string label, string color, DateTimeOffset timestamp);
    bool Delete(Guid id);
}

public record Marker(Guid Id, string WorkflowId, string RunId, string Label, string Color, DateTimeOffset Timestamp);
```

### API surface

| Method | Path | Returns |
|---|---|---|
| `GET` | `/api/workflows` | `[{ workflowId, runId, type, status, startTime }]` (latest 50) |
| `GET` | `/api/workflows/{workflowId}/{runId}/events` | `{ status, isClosed, events: [...] }` |
| `GET` | `/api/markers?workflowId=&runId=` | `[Marker]` |
| `POST` | `/api/markers` | created `Marker` |
| `DELETE` | `/api/markers/{id}` | 204 |

Events are returned as the SDK's `HistoryEvent` protobuf serialized to JSON; the client extracts the one-line summary per event type.

### Workflow list page (`index.html`)

- Polls `/api/workflows` every 2s.
- Render rows into a `<tbody>`; key rows by `runId` and update in place.
- Row click → `location.href = '/workflow/{workflowId}/{runId}'` (or use a query string if you'd rather skip URL rewrites).

### Detail page (`workflow.html`)

- Reads `workflowId` and `runId` from the URL.
- Polls `/api/workflows/{wf}/{run}/events` and `/api/markers?...` every 2s; stops the events poll when `isClosed` returns true.
- Maintains `seenEventIds: Set<number>` and `seenMarkerIds: Set<string>`; appends only new items to the DOM.
- Rendering order: merge events + markers, sort by timestamp, emit as `<div class="row event">` and `<div class="row marker" style="background:{color}">` so they interleave correctly. (Simpler than trying to insert markers between existing event nodes.)
- Sticky toolbar: label input, 5 color swatch buttons, Add button, "Show workflow task events" checkbox.

### File layout

```
temporal-event-viewer/
├── Program.cs                  # minimal API + DI
├── MarkerStore.cs              # JSON-file backed store
├── EventSummary.cs             # per-event-type one-liner extraction
├── appsettings.json
├── markers.json                # created on first write
└── wwwroot/
    ├── index.html
    ├── workflow.html
    ├── app.js
    └── style.css
```

---

## Deferred (not in v1)

- Marker rename / recolor
- Workflow list filters (status chips, workflow-id search)
- Multiple-namespace UI (currently single namespace from config)
- "Undo last marker" keyboard shortcut
- Server-side history cache (currently every poll hits Temporal)
- Workflow controls (signal / cancel / terminate)
- Export markers (e.g., as JSON download per workflow)
