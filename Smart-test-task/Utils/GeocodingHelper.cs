namespace Smart_test_task.Utils;

internal static class GeocodingHelper
{
    internal static string NormalizeAddress(string address) =>
        address.Trim().ToLowerInvariant();

    internal static int MapGoogleStatus(string status) => status switch
    {
        "OK"               => 200,
        "ZERO_RESULTS"     => 404,
        "INVALID_REQUEST"  => 400,
        "REQUEST_DENIED"   => 502,
        "OVER_DAILY_LIMIT" => 429,
        "OVER_QUERY_LIMIT" => 429,
        _                  => 502
    };
}
