# Implementation slices

Each slice is a vertical milestone: at the end, the app runs and the new behavior is visible. Build them in order; do not start the next slice until the current one works end-to-end.

See [DESIGN.md](./DESIGN.md) for the underlying design decisions referenced below.

---

## Slice 1 — Walking skeleton

**Goal:** Toolchain works end-to-end. .NET serves a static page; the app connects to Temporal at startup.

- `dotnet new web -n TemporalEventViewer`
- Add `Temporalio` NuGet package
- `appsettings.json`: `Temporal:Target` (default `localhost:7233`), `Temporal:Namespace` (default `default`)
- DI: register `TemporalClient` as singleton (call `TemporalClient.ConnectAsync` at startup)
- Enable static files; create `wwwroot/index.html` with a placeholder heading
- Log "connected to namespace X" on startup

**Done when:** `dotnet run` against a local `temporal server start-dev` logs the namespace and `http://localhost:5000` serves the placeholder page.

---

## Slice 2 — Workflow list (static)

**Goal:** Listing workflows from Temporal works; render them on page load.

- `GET /api/workflows` → `client.ListWorkflowsAsync("")` (empty query = all), take first 50, project to `{ workflowId, runId, type, status, startTime }`
- `index.html` JS: on `DOMContentLoaded`, fetch `/api/workflows`, render rows into a `<tbody>` (id, type, status, start time)
- No styling beyond a basic table

**Done when:** loading `/` shows the latest 50 workflows from your namespace. Start a workflow via CLI/SDK — refresh to see it.

---

## Slice 3 — Workflow list (live)

**Goal:** List updates without manual refresh.

- Wrap the fetch+render in a function; call every 2s via `setInterval`
- Diff render: build a `Map<runId, row>`; reuse rows if present, update fields in place; remove rows no longer in the response
- Visual cue: status cell gets a class (`running`/`completed`/`failed`/...) with CSS color

**Done when:** start/complete a workflow — the list updates within ~2s without reloading.

---

## Slice 4 — Detail page (static)

**Goal:** Click a workflow row, see its events.

- Row click handler: `location.href = '/workflow.html?wf={id}&run={run}'`
- `wwwroot/workflow.html` reads query params on load
- `GET /api/workflows/{workflowId}/{runId}/events` → call `client.GetWorkflowHandle(wfId, runId).FetchHistoryAsync()`; return `{ status, isClosed, events: [...] }`
- Render each event as a compact row: id, time, type, one-line summary (start with just `event.EventType` — refine summary extraction later)
- Click row → toggle a `<pre>` showing the raw event JSON

**Done when:** clicking a workflow on the home page shows all its events; clicking an event row expands the JSON.

---

## Slice 5 — Detail page (live)

**Goal:** Events appear as they happen.

- Add 2s polling on the detail page
- Maintain `seenEventIds: Set<number>`; append only new events to the DOM
- When the response has `isClosed: true`, `clearInterval` and show a small "closed" indicator

**Done when:** signal/progress a running workflow — new events appear within ~2s, no flicker, scroll position preserved.

---

## Slice 6 — Event filter toggle

**Goal:** Hide the noisy task-machinery events by default.

- Checkbox in the detail-page toolbar: "Show workflow task events" (unchecked by default)
- Pure client-side filter: when unchecked, rows whose type starts with `WorkflowTask` get `display: none`
- Toggle re-runs the filter against existing rows (and new ones as they arrive)

**Done when:** by default, `WorkflowTaskScheduled/Started/Completed/TimedOut/Failed` rows are hidden; checking the box reveals them instantly.

---

## Slice 7 — Marker model + read API

**Goal:** Server can persist and return markers. No UI yet — verify with curl.

- `Marker` record: `Id (Guid), WorkflowId, RunId, Label, Color, Timestamp (DateTimeOffset)`
- `MarkerStore` singleton: loads `markers.json` on construct, exposes `ForRun(wf, run)` / `Add(...)` / `Delete(id)`; serializes on every change using `File.WriteAllTextAsync` → `File.Replace` for atomic swap; lock around writes
- `GET /api/markers?workflowId=&runId=` → `MarkerStore.ForRun(...)`
- `POST /api/markers` body `{ workflowId, runId, label, color, timestamp }` → returns the created `Marker`
- `DELETE /api/markers/{id}` → 204

**Done when:** curl can POST a marker, GET it back, DELETE it, and `markers.json` reflects each change.

---

## Slice 8 — Marker Add UI

**Goal:** Place markers from the detail page; see them inline with events.

- Sticky toolbar at the top of `workflow.html`: label `<input>`, 5 color swatch buttons (red/blue/green/orange/purple — clicking sets the active color), "Add marker" button
- Add button click: POST to `/api/markers` with current label (default `Marker {n}`), active color, `new Date().toISOString()` as timestamp; on success, add to local marker list and re-render
- Add a parallel `GET /api/markers` poll (also 2s) so markers stay in sync if you delete the JSON file or two browser tabs are open
- Render: when rendering the row list, merge events + markers, sort by timestamp ascending, emit event rows and marker rows in order. Marker row = full-width colored bar with label text.

**Done when:** typing a label + clicking Add inserts a colored bar at the right position in the event stream; marker survives a page refresh.

---

## Slice 9 — Marker delete

**Goal:** Remove a stray or wrong marker.

- Each marker row renders a small `×` button on the right
- Click → DELETE `/api/markers/{id}`; on success, remove from local list and re-render

**Done when:** clicking `×` removes the bar; `markers.json` no longer contains it; refresh confirms.

---

## Slice 10 — Polish

**Goal:** Demo-ready quality.

- Status color coding in workflow list (green=Completed, blue=Running, red=Failed, gray=Canceled/Terminated, etc.)
- Time formatting (`HH:mm:ss.fff` absolute; consider also `Xs ago` relative)
- Per-event-type one-liner summary in `EventSummary.cs`:
  - `ActivityTaskScheduled` → `"{ActivityType}"`
  - `WorkflowExecutionSignaled` → `"signal: {SignalName}"`
  - `MarkerRecorded` → `"marker: {MarkerName}"` (note: these are Temporal SDK markers, not ours)
  - etc.
- Temporal Cloud config path: read `Temporal:ApiKey`, set TLS + API key in connect options if present
- Visual: tidy CSS for the marker bars and color swatches; confirm scroll doesn't jump when new events arrive

**Done when:** the app is something you'd happily demo a workflow with.

---

## After v1

Pick from `DESIGN.md` → *Deferred*:

- Marker rename / recolor
- Workflow list filters / search
- Multiple namespace UI
- Server-side history cache (only if histories get large enough to slow polling)
- Workflow controls (signal / cancel / terminate)
- Export markers per workflow

---

# Feature: Region Markers

Distinct from point-in-time markers. A *region* marks a contiguous range of events (start event ID → end event ID) with a label and color. Point markers and `markers.json` stay completely untouched.

Decisions (from `/grill-me` design session):
- Storage: separate concept; new `RegionMarker` record, `RegionStore`, `regions.json`, `/api/regions` endpoints.
- Selection UX: shift+click two events; first sets start, second sets end and saves instantly using the label/color in a new region toolbar.
- Rendering: full-width labeled header bar above the first event; ~10% color tint on rows inside; thin colored bottom line below the last event.
- Overlap allowed; visuals layer naturally.
- Delete only (× on header bar). No rename/recolor/resize.

## R1 — RegionStore + API (no UI)

**Goal:** Server can persist and return regions. Verify with curl.

- `RegionMarker` record: `Id (Guid), WorkflowId, RunId, StartEventId (long), EndEventId (long), Label, Color`.
- `RegionStore` singleton mirroring `MarkerStore`: loads `regions.json` on construct, `ForRun(wf, run)` / `Add(...)` / `Delete(id)`, single lock, atomic temp-file + `File.Move(overwrite: true)`.
- Endpoints: `GET /api/regions?workflowId=&runId=`, `POST /api/regions` (body: `workflowId, runId, startEventId, endEventId, label, color`), `DELETE /api/regions/{id:guid}`.
- POST auto-sorts start/end so start ≤ end.

**Done when:** curl can POST a region, GET it back, DELETE it, and `regions.json` reflects each change.

## R2 — Region toolbar (no selection yet)

**Goal:** Visible region toolbar holds label + color picker. Wired to local client state only.

- Below the existing point-marker toolbar, a new `region-toolbar` div: label input, 5 color swatches (same palette as point markers), small status text.
- Selecting a swatch updates `currentRegionColor`. Typing in the label updates `currentRegionLabel`. No save action yet — toolbar is read by Slice R4.
- Status text reads "Shift+click two events to mark a region with the above" when idle.

**Done when:** toolbar visible, swatches toggle visual selection, label input accepts text. No backend interaction.

## R3 — Shift+click selection state

**Goal:** Shift+click two events to capture start/end in client state. No save yet.

- Listen for `shiftKey` on event-row clicks. Plain click still toggles raw JSON.
- First shift+click: highlight that row with a dashed outline (`region-start-pending` class); update toolbar status to "Start: event N — shift+click end or Esc to cancel".
- Second shift+click: highlight both rows; auto-sort by event ID; update status to "Saving…" (transition to R4 will trigger POST here).
- Esc key: clear partial selection, reset status.
- Selection state survives full re-render (apply highlight class in `makeEventNodes` based on stored pending start ID).

**Done when:** shift+clicking two rows highlights them and Esc clears it. No persistence.

## R4 — POST on second shift+click; render header bar + tint + bottom line

**Goal:** Saved regions render with label header and tinted rows.

- On second shift+click, POST to `/api/regions` with current toolbar label/color and the two event IDs. On success, push the returned region into local state and re-render.
- Render integration in the merged-sort pipeline: when emitting events, before the first event whose ID ≥ a region's startEventId, emit a `region-header` row (full-width colored bar with label). After the last event whose ID ≤ endEventId, emit a `region-footer` (thin line).
- Each event row inside any region gets a `region-tint` style with that region's color at low alpha. If inside multiple regions, layer them (multiple `box-shadow` insets or multiple background gradients).

**Done when:** completing a shift+click selection produces a persisted, visible region with header bar, tinted rows, and bottom line. Survives refresh.

## R5 — Delete region via × on header bar

**Goal:** Same delete-only pattern as point markers.

- Header bar renders an `×` button on the right.
- Click → DELETE `/api/regions/{id}` → on success, filter from local state and re-render. 404 treated as already gone.
- Button disabled during in-flight request.

**Done when:** clicking × removes the header/footer/tint immediately; refresh confirms the region is gone from `regions.json`.

## R6 — Polling integration

**Goal:** Regions stay in sync with events + markers; survive two-tab edits.

- Extend `pollOnce()` to `Promise.all([events, markers, regions])`.
- `regions` array replaces local state each tick; re-render picks it up.
- No new state; same stop-on-isClosed behavior covers all three.

**Done when:** opening the page on a workflow with existing regions shows them immediately; adding a region in one tab appears in another within ~2s.
