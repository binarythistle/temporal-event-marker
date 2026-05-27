using System.Text.Json;

public record RegionMarker(Guid Id, string WorkflowId, string RunId, long StartEventId, long EndEventId, string Label, string Color);

public sealed class RegionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _filePath;
    private readonly object _lock = new();
    private readonly List<RegionMarker> _regions;

    public RegionStore(string filePath)
    {
        _filePath = filePath;
        if (File.Exists(_filePath))
        {
            var json = File.ReadAllText(_filePath);
            _regions = JsonSerializer.Deserialize<List<RegionMarker>>(json, JsonOptions) ?? new();
        }
        else
        {
            _regions = new();
        }
    }

    public IReadOnlyList<RegionMarker> ForRun(string workflowId, string runId)
    {
        lock (_lock)
        {
            return _regions
                .Where(r => r.WorkflowId == workflowId && r.RunId == runId)
                .OrderBy(r => r.StartEventId)
                .ToList();
        }
    }

    public RegionMarker Add(string workflowId, string runId, long startEventId, long endEventId, string label, string color)
    {
        var (lo, hi) = startEventId <= endEventId ? (startEventId, endEventId) : (endEventId, startEventId);
        var region = new RegionMarker(Guid.NewGuid(), workflowId, runId, lo, hi, label, color);
        lock (_lock)
        {
            _regions.Add(region);
            Persist();
        }
        return region;
    }

    public bool Delete(Guid id)
    {
        lock (_lock)
        {
            if (_regions.RemoveAll(r => r.Id == id) == 0) return false;
            Persist();
            return true;
        }
    }

    private void Persist()
    {
        var temp = _filePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_regions, JsonOptions));
        File.Move(temp, _filePath, overwrite: true);
    }
}
