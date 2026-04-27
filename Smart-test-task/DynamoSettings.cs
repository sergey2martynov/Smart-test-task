namespace Smart_test_task;

internal static class DynamoSettings
{
    internal static readonly string LookupTableName =
        Environment.GetEnvironmentVariable("LOOKUP_TABLE_NAME")
        ?? throw new InvalidOperationException("LOOKUP_TABLE_NAME environment variable is not set.");

    internal static readonly string PlacesTableName =
        Environment.GetEnvironmentVariable("PLACES_TABLE_NAME")
        ?? throw new InvalidOperationException("PLACES_TABLE_NAME environment variable is not set.");

    internal static readonly long CacheDurationSeconds =
        (long)TimeSpan.FromDays(
            int.TryParse(Environment.GetEnvironmentVariable("CACHE_TTL_DAYS"), out var days) ? days : 30
        ).TotalSeconds;
}
