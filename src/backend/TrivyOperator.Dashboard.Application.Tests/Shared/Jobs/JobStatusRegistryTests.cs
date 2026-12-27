using TrivyOperator.Dashboard.Application.Shared.Jobs;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Models;

namespace TrivyOperator.Dashboard.Application.Tests.Shared.Jobs;

public sealed class JobStatusRegistryTests
{
    private const string Job = "made-up job";
    private readonly JobStatusRegistry registry = new();

    private JobStatus Status => Assert.Single(registry.GetAll());

    [Fact]
    public void Registered_job_has_no_run_yet()
    {
        registry.Register(new JobDefinition(Job, "group", TimeSpan.FromHours(1)));

        Assert.Equal(
            new JobStatus(Job, "group", TimeSpan.FromHours(1), JobState.NotRun, null, null, null, null, null, null, 0),
            Status
        );
    }

    [Fact]
    public void Run_goes_from_running_to_ok()
    {
        registry.Register(new JobDefinition(Job, Job, TimeSpan.FromHours(1)));

        registry.Started(Job);
        Assert.Equal(JobState.Running, Status.State);
        Assert.NotNull(Status.LastStartedAt);

        registry.Succeeded(Job, "3 removed");
        Assert.Equal((JobState.Ok, "3 removed"), (Status.State, Status.Summary));
        Assert.Equal(Status.LastFinishedAt, Status.LastSuccessAt);
        Assert.Equal(Status.LastFinishedAt + TimeSpan.FromHours(1), Status.NextRunAt);
    }

    // the last success and its summary stay, so the user sees how old the data is
    [Fact]
    public void Failures_are_counted_until_a_run_is_ok()
    {
        DateTime nextRunAt = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        registry.Succeeded(Job, "3 removed");
        DateTime? lastSuccess = Status.LastSuccessAt;

        registry.Failed(Job, "first failure");
        registry.Failed(Job, "second failure", nextRunAt);
        Assert.Equal(
            (JobState.Failed, "second failure", 2, "3 removed"),
            (Status.State, Status.LastError, Status.ConsecutiveFailures, Status.Summary)
        );
        Assert.Equal((lastSuccess, nextRunAt), (Status.LastSuccessAt, Status.NextRunAt));

        registry.Succeeded(Job);
        Assert.Equal((JobState.Ok, 0), (Status.State, Status.ConsecutiveFailures));
        Assert.Null(Status.LastError);
    }

    [Fact]
    public void Skipped_job_tells_why()
    {
        registry.Skipped(Job, "it is off");

        Assert.Equal((JobState.Skipped, "it is off"), (Status.State, Status.Summary));
        // no interval: nobody knows when it runs again
        Assert.Null(Status.NextRunAt);
    }

    // the service started again
    [Fact]
    public void Second_registration_keeps_the_last_run()
    {
        registry.Succeeded(Job, "3 removed");

        registry.Register(new JobDefinition(Job, "group", TimeSpan.FromHours(1)));

        Assert.Equal((JobState.Ok, "3 removed", "group"), (Status.State, Status.Summary, Status.Group));
    }
}