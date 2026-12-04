using FastEndpoints;
using MiniLipila.Grains;

namespace MiniLipila.Modules.Endpoints;

public class GetHeartbeatEndpoint(IGrainFactory grains) : EndpointWithoutRequest<HeartbeatResponse>
{
    public override void Configure()
    {
        Get("/heartbeat");
        Summary(s =>
        {
            s.Description = "`this shows how many times the heartbeat has fired. Admin only`";
            s.Summary = "Get the heartbeat counter";
        });
        Roles(MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var grain = grains.GetGrain<IHeartbeatGrain>("heartbeat");
        var state = await grain.GetStateAsync();

        await Send.OkAsync(HeartbeatResponse.From(state), ct);
    }
}