using Hangfire;
using Hangfire.Redis.StackExchange;
using MiniLipila.Services;
using StackExchange.Redis;

namespace MiniLipila.Extensions;

public static class HangfireExtensions
{
    // Registers Hangfire: Redis storage, job logging, and the background workers.
    public static IServiceCollection AddHangfireWithRedis(
        this IServiceCollection services, IConfiguration config)
    {
        var redisConnectionString = config.GetConnectionString("Redis")
                                    ?? throw new InvalidOperationException("Connection string 'Redis' is missing.");

        // one shared connection to Redis for the whole app
        var redis = ConnectionMultiplexer.Connect(redisConnectionString);
        services.AddSingleton<IConnectionMultiplexer>(redis);

        // storage: where jobs and schedules are written down
        services.AddHangfire(c => c
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseFilter(new JobLoggingFilter())
            .UseRedisStorage(redis, new RedisStorageOptions
            {
                Prefix = "minilipila:hangfire:"
            }));

        // workers: the threads that actually run the jobs
        services.AddHangfireServer(options =>
        {
            options.ServerName = "minilipila-worker";
            options.WorkerCount = 2;
            options.Queues = ["default"];
        });

        return services;
    }
}