namespace MiniLipila.Grains;

// What the grain remembers. Orleans saves this to Redis.
// [GenerateSerializer] and [Id(n)] are required, or saving fails at runtime.
[GenerateSerializer]
public class HeartbeatState
{
    [Id(0)] public int FireCount { get; set; }
    [Id(1)] public DateTimeOffset? LastFiredAt { get; set; }
}