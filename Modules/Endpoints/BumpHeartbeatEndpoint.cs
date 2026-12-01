using FastEndpoints;
using MiniLipila.Grains;

namespace MiniLipila.Modules.Endpoints;

public class BumpHeartbeatEndpoint(IGrainFactory grains) : EndpointWithoutRequest<HeartbeatResponse>
{
    public override void Configure()
    {
        Post("/heartbeat/bump");
        Summary(s =>
        {
            s.Description = "`this adds 1 to the heartbeat counter by hand. Temporary, Admin only`";
            s.Summary = "Bump the heartbeat counter";
        });
        Roles(MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var grain = grains.GetGrain<IHeartbeatGrain>("heartbeat");
        var state = await grain.BumpAsync();

        await Send.OkAsync(HeartbeatResponse.From(state), ct);
    }
}

// Shared by both heartbeat endpoints. Dates are shown the way we agreed (23 Nov 2026, 05:09).
public class HeartbeatResponse
{
    public int FireCount { get; set; }
    public string? LastFiredAt { get; set; }

    public static HeartbeatResponse From(HeartbeatState state) => new()
    {
        FireCount = state.FireCount,
        LastFiredAt = state.LastFiredAt?.ToOffset(TimeSpan.FromHours(2)).ToString("dd MMM yyyy, HH:mm:ss")
    };
}