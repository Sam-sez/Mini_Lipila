using MiniLipila.Grains;

namespace MiniLipila.Services;

// Runs once at startup: makes sure every reminder exists.
// Safe on every restart, because registering again updates the same reminder.
public class ReminderStarter(IGrainFactory grains, ILogger<ReminderStarter> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        await grains.GetGrain<IHeartbeatGrain>("heartbeat").StartAsync();
        await grains.GetGrain<IPaymentSettlementGrain>("settlement").StartAsync();
        logger.LogInformation("Reminders ensured at startup");
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}