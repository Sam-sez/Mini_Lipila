namespace MiniLipila.Grains;

// The grain's public menu. Other code calls the grain only through this.
public interface IHeartbeatGrain : IGrainWithStringKey
{
    Task<HeartbeatState> GetStateAsync();
    Task<HeartbeatState> BumpAsync();   // temporary: adds 1 by hand, to prove persistence
    Task StartAsync();                  // registers the reminder (safe to call again)
}