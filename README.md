# Temporal Event Viewer

A small, self-hosted viewer for Temporal workflow histories, designed for live demos. It lists recent workflows in a namespace, shows their event history with smart summaries, and lets you annotate runs with **markers** (single-event flags) and **regions** (colored ranges spanning a start/end event id). Annotations are stored locally in JSON files and are never written back to Temporal.

## Features

- Live-updating list of the latest ~50 workflows in the configured namespace (polls every ~2s).
- Detail page per run with:
  - Compact event rows (id, time, type, summary) and click-to-expand raw JSON.
  - Pending activities panel with attempt counts and next retry time.
  - Toggle to show/hide `WorkflowTask*` machinery events.
  - SDK name/version detected from the history.
- Markers and regions: pick a color + label, attach to an event; persists to `markers.json` / `regions.json` on disk, scoped per `(workflowId, runId)`.
- Works against a local dev server out of the box, and against Temporal Cloud with an API key.

## Requirements

- .NET 10 SDK
- A reachable Temporal frontend (local dev server, self-hosted, or Temporal Cloud)

## Configuration

Edit `appsettings.json` (or override via environment / `appsettings.Development.json`):

```json
{
  "Temporal": {
    "Target": "localhost:7233",
    "Namespace": "default",
    "ApiKey": ""
  }
}
```

- `Target` — Temporal frontend host:port. For Temporal Cloud use `<namespace>.<account>.tmprl.cloud:7233`.
- `Namespace` — Temporal namespace to view.
- `ApiKey` — leave blank for a local dev server. When set, the client connects with TLS + API key auth.

You can also override via environment variables, e.g.:

```sh
export Temporal__Target=my-ns.abcde.tmprl.cloud:7233
export Temporal__Namespace=my-ns
export Temporal__ApiKey=...
```

## Running

```sh
dotnet run
```

Then open http://localhost:5262.

The launch profile in `Properties/launchSettings.json` also exposes https://localhost:7138.

## API

The web UI is backed by these endpoints:

- `GET /api/workflows` — latest workflows in the namespace.
- `GET /api/workflows/{workflowId}/{runId}/events` — full history, pending activities, SDK info.
- `GET|POST /api/markers`, `DELETE /api/markers/{id}` — single-event annotations.
- `GET|POST /api/regions`, `DELETE /api/regions/{id}` — event-id range annotations.

## Notes

- Read-only viewer — there are no signal / cancel / start controls.
- Annotations live in `markers.json` and `regions.json` next to the binary. Delete those files to reset.
- See `docs/DESIGN.md` for the design rationale behind each UX choice.
