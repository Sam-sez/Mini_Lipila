using Orleans.Runtime;

namespace MiniLipila.Grains;

public class HeartbeatGrain(
    [PersistentState("heartbeat", "redis")] IPersistentState<HeartbeatState> state,
    IConfiguration config,
    ILogger<HeartbeatGrain> logger)
    : Grain, IHeartbeatGrain, IRemindable
{
    private const string ReminderName = "heartbeat";

    public Task<HeartbeatState> GetStateAsync() => Task.FromResult(state.State);

    public async Task<HeartbeatState> BumpAsync()
    {
        await CountOneAsync();
        logger.LogInformation("Heartbeat bumped by hand, count is now {FireCount}", state.State.FireCount);
        return state.State;
    }

    // Registers the reminder. Calling it again updates the same reminder, never a second one.
    public async Task StartAsync()
    {
        var minutes = config.GetValue<int>("Orleans:ReminderMinutes");
        var period = TimeSpan.FromMinutes(Math.Max(minutes, 1));

        await this.RegisterOrUpdateReminder(ReminderName, dueTime: period, period: period);
        logger.LogInformation("" +
                              "Heartbeat" +
                              " reminder registered, every {Minutes} minute(s)", period.TotalMinutes);
    }

    // Orleans calls this every time the reminder fires, even after a restart.
    public async Task ReceiveReminder(string reminderName, TickStatus status)
    {
        await CountOneAsync();
        logger.LogInformation(
            "Heartbeat reminder {Reminder} fired, count is now {FireCount}",
            reminderName, state.State.FireCount);
    }

    private async Task CountOneAsync()
    {
        state.State.FireCount++;
        state.State.LastFiredAt = DateTimeOffset.UtcNow;
        await state.WriteStateAsync();   // nothing is saved until we call this
    }
}