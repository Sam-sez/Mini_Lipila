using FastEndpoints;
using MiniLipila.Grains;

namespace MiniLipila.Modules.Endpoints;

public class StartHeartbeatEndpoint(IGrainFactory grains) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Post("/heartbeat/start");
        Summary(s =>
        {
            s.Description = "`this registers the heartbeat reminder. Temporary, Admin only`";
            s.Summary = "Start the heartbeat reminder";
        });
        Roles(MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        await grains.GetGrain<IHeartbeatGrain>("heartbeat").StartAsync();
        await Send.OkAsync(ct);
    }
}