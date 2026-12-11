using NJsonSchema;
using NSwag.Generation.Processors;
using NSwag.Generation.Processors.Contexts;

namespace MiniLipila.Extensions;

// Swagger groups endpoints by the FIRST segment of the route by default,
// which lumps everything under /merchants into one giant tag. This
// processor re-assigns tags by what the route actually does, so the
// Swagger UI stays usable. No route changes.
public class SwaggerTagProcessor : IOperationProcessor
{
    public bool Process(OperationProcessorContext context)
    {
        var path = context.OperationDescription.Path;

        var tag = path switch
        {
            string p when p.StartsWith("/auth") => "Auth",
            string p when p.StartsWith("/users") => "Users",
            string p when p.StartsWith("/collection") => "Collections",
            string p when p.StartsWith("/disbursements") => "Disbursements",

            string p when p.StartsWith("/merchants") && p.Contains("/users") => "Merchant Users",
            string p when p.StartsWith("/merchants") && (p.Contains("/wallets") || p.Contains("/balance")) => "Wallets",
            string p when p.StartsWith("/merchants") && p.Contains("/customers") => "Customers",
            string p when p.StartsWith("/merchants") => "Merchants",

            _ => "Other"
        };

        context.OperationDescription.Operation.Tags.Clear();
        context.OperationDescription.Operation.Tags.Add(tag);

        return true;
    }
}
