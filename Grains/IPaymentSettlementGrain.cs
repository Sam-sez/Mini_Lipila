namespace MiniLipila.Grains;

// Only job: own the settlement reminder. It keeps no state of its own.
public interface IPaymentSettlementGrain : IGrainWithStringKey
{
    Task StartAsync();   // registers the reminder (safe to call again)
}