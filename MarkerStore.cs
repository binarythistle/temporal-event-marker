using System.Text.Json;

public record Marker(Guid Id, string WorkflowId, string RunId, string Label, string Color, DateTimeOffset Timestamp);

public sealed class MarkerStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _filePath;
    private readonly object _lock = new();
    private readonly List<Marker> _markers;

    public MarkerStore(string filePath)
    {
        _filePath = filePath;
        if (File.Exists(_filePath))
        {
            var json = File.ReadAllText(_filePath);
            _markers = JsonSerializer.Deserialize<List<Marker>>(json, JsonOptions) ?? new();
        }
        else
        {
            _markers = new();
        }
    }

    public IReadOnlyList<Marker> ForRun(string workflowId, string runId)
    {
        lock (_lock)
        {
            return _markers
                .Where(m => m.WorkflowId == workflowId && m.RunId == runId)
                .OrderBy(m => m.Timestamp)
                .ToList();
        }
    }

    public Marker Add(string workflowId, string runId, string label, string color, DateTimeOffset timestamp)
    {
        var marker = new Marker(Guid.NewGuid(), workflowId, runId, label, color, timestamp);
        lock (_lock)
        {
            _markers.Add(marker);
            Persist();
        }
        return marker;
    }

    public bool Delete(Guid id)
    {
        lock (_lock)
        {
            if (_markers.RemoveAll(m => m.Id == id) == 0) return false;
            Persist();
            return true;
        }
    }

    private void Persist()
    {
        var temp = _filePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_markers, JsonOptions));
        File.Move(temp, _filePath, overwrite: true);
    }
}
