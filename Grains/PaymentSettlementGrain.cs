using MiniLipila.Services;



namespace MiniLipila.Grains;

public class PaymentSettlementGrain(
    IServiceScopeFactory scopeFactory,
    IConfiguration config,
    ILogger<PaymentSettlementGrain> logger)
    : Grain, IPaymentSettlementGrain, IRemindable
{
    private const string ReminderName = "settlement";

    public async Task StartAsync()
    {
        var minutes = config.GetValue<int>("Orleans:SettlementMinutes");
        var period = TimeSpan.FromMinutes(Math.Max(minutes, 1));

        await this.RegisterOrUpdateReminder(ReminderName, dueTime: period, period: period);
        logger.LogInformation("Settlement reminder registered, every {Minutes} minute(s)", period.TotalMinutes);
    }

    public async Task ReceiveReminder(string reminderName, TickStatus status)
    {
        logger.LogInformation("Settlement reminder {Reminder} fired", reminderName);

        try
        {
            // A grain lives for a long time, but Payme
            // ntStatusJob needs a fresh scoped
            
            await using var scope = scopeFactory.CreateAsyncScope();
            var job = scope.ServiceProvider.GetRequiredService<PaymentStatusJob>();
            await job.CheckPendingPaymentsAsync();

            logger.LogInformation("Settlement run finished");
        }
        catch (Exception ex)
        {
            // Never let an exception escape: the next tick is the retry.
            logger.LogError(ex, "Settlement run failed, will try again next tick");
        }
    }
}