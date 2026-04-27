using Amazon.DynamoDBv2;
using Amazon.SimpleSystemsManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Smart_test_task.Clients;
using Smart_test_task.Providers;

namespace Smart_test_task;

internal static class Startup
{
    internal static IServiceProvider BuildServiceProvider()
    {
        var services = new ServiceCollection();

        services.AddHttpClient(nameof(GoogleGeoApiClient))
                .ConfigureHttpClient(c => c.Timeout = TimeSpan.FromSeconds(5))
                .AddResilienceHandler("geo-api-pipeline", pipeline =>
                {
                    pipeline.AddRetry(new HttpRetryStrategyOptions
                    {
                        MaxRetryAttempts = 3,
                        Delay            = TimeSpan.FromSeconds(1),
                        BackoffType      = DelayBackoffType.Exponential,
                        UseJitter        = true
                    });

                    pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                    {
                        SamplingDuration  = TimeSpan.FromSeconds(30),
                        FailureRatio      = 0.5,
                        MinimumThroughput = 5,
                        BreakDuration     = TimeSpan.FromSeconds(30)
                    });
                });

        services.AddSingleton<IAmazonSimpleSystemsManagement, AmazonSimpleSystemsManagementClient>();
        services.AddSingleton<IAmazonDynamoDB, AmazonDynamoDBClient>();
        services.AddSingleton<IGoogleGeoApiClient, GoogleGeoApiClient>();
        services.AddSingleton<IDynamoDbProvider, DynamoDbProvider>();

        return services.BuildServiceProvider();
    }
}
