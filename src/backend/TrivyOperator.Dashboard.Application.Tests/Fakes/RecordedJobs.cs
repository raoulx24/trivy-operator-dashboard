using System.Collections.Concurrent;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Models;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

// what the jobs report, as "started", "ok summary", "failed error" and "skipped reason"
internal sealed class RecordedJobs : IJobStatusRegistry
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim finished = new(0);
    private readonly ConcurrentQueue<string> reports = [];

    public JobDefinition? Definition { get; private set; }

    // the next run, as the job gave it with its last result
    public DateTime? NextRunAt { get; private set; }

    public void Register(JobDefinition definition) => Definition = definition;

    public void Started(string name) => reports.Enqueue("started");

    public void Succeeded(string name, string? summary = null, DateTime? nextRunAt = null) =>
        Finish($"ok {summary}", nextRunAt);

    public void Failed(string name, string error, DateTime? nextRunAt = null) => Finish($"failed {error}", nextRunAt);

    public void Skipped(string name, string reason) => Finish("skipped", null);

    public IReadOnlyList<JobStatus> GetAll() => throw new NotSupportedException();

    // the reports since the last call
    public string[] Take()
    {
        string[] taken = [.. reports,];
        reports.Clear();

        return taken;
    }

    // until a run ends
    public async Task UntilFinished()
    {
        if (!await finished.WaitAsync(Limit))
        {
            throw new TimeoutException("The job does not end.");
        }
    }

    private void Finish(string report, DateTime? nextRunAt)
    {
        reports.Enqueue(report);
        NextRunAt = nextRunAt;
        finished.Release();
    }
}