using FastEndpoints;

namespace MiniLipila.Modules.Endpoints;

public class CrashEndpoint : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/debug/crash");
        AllowAnonymous();
    }

    public override Task HandleAsync(CancellationToken ct)
        => throw new InvalidOperationException("Test exception for Seq");
}