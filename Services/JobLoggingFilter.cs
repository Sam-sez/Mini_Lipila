using Hangfire.Common;
using Hangfire.Server;
using Hangfire.States;
using Serilog;

namespace MiniLipila.Services;

public class JobLoggingFilter : JobFilterAttribute, IServerFilter, IElectStateFilter
{
    public void OnPerforming(PerformingContext ctx) =>
        Log.Information("Job {JobId} {JobName} starting",
            ctx.BackgroundJob.Id, ctx.BackgroundJob.Job.Method.Name);

    public void OnPerformed(PerformedContext ctx)
    {
        if (ctx.Exception is null)
            Log.Information("Job {JobId} {JobName} finished",
                ctx.BackgroundJob.Id, ctx.BackgroundJob.Job.Method.Name);
    }

    public void OnStateElection(ElectStateContext ctx)
    {
        if (ctx.CandidateState is FailedState failed)
            Log.Error(failed.Exception, "Job {JobId} {JobName} failed, retry count {RetryCount}",
                ctx.BackgroundJob.Id, ctx.BackgroundJob.Job.Method.Name,
                ctx.GetJobParameter<int>("RetryCount"));
    }
}