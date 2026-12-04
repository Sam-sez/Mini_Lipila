using Orleans.Configuration;
using Orleans.Hosting;
using StackExchange.Redis;

namespace MiniLipila.Extensions;

public static class OrleansExtensions
{
    // Starts an Orleans silo inside this app (one process, local only for now).
    // ClusterId and ServiceId must never change between runs: reminders are stored under them.
    public static WebApplicationBuilder AddOrleansSilo(this WebApplicationBuilder builder)
    {
        var redisConnectionString = builder.Configuration.GetConnectionString("Redis")
                                    ?? throw new InvalidOperationException("Connection string 'Redis' is missing.");

        builder.Host.UseOrleans(silo =>
        {
            silo.UseLocalhostClustering(siloPort: 11112, gatewayPort: 40001);

            silo.Configure<ClusterOptions>(options =>
            {
                options.ClusterId = "minilipila-dev";
                options.ServiceId = "minilipila";
            });

            // Grain state is saved in Redis under the name "redis"
            silo.AddRedisGrainStorage("redis",
                options => { options.ConfigurationOptions = ConfigurationOptions.Parse(redisConnectionString); });
            
            // Reminders are saved in Redis too, so they survive restarts
            silo.UseRedisReminderService(options =>
            {
                options.ConfigurationOptions = ConfigurationOptions.Parse(redisConnectionString);
            });
        });
        
        

        return builder;
    }
}