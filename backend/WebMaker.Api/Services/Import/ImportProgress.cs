using System.Collections.Concurrent;

namespace WebMaker.Api.Services.Import;

/// <summary>Hvad et kørende job laver lige nu (kun i hukommelsen) – vises som fremdrift i frontenden.</summary>
public record JobProgress(string Phase, int Done, int Total, DateTime StartedAt);

public class ImportProgress
{
    private readonly ConcurrentDictionary<int, JobProgress> _jobs = new();

    public void Set(int jobId, string phase, int done = 0, int total = 0)
        => _jobs.AddOrUpdate(jobId,
            _ => new JobProgress(phase, done, total, DateTime.UtcNow),
            (_, old) => old with { Phase = phase, Done = done, Total = total });

    public void Remove(int jobId) => _jobs.TryRemove(jobId, out _);

    public JobProgress? Get(int jobId) => _jobs.TryGetValue(jobId, out var p) ? p : null;
}
