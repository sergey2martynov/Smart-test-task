using Amazon.Lambda.Core;
using Amazon.Lambda.APIGatewayEvents;
using Microsoft.Extensions.DependencyInjection;
using Smart_test_task.Clients;
using Smart_test_task.Models;
using Smart_test_task.Providers;
using Smart_test_task.Utils;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace Smart_test_task;

public class Function
{
    private readonly IGoogleGeoApiClient _geoApiClient;
    private readonly IDynamoDbProvider _dynamoDbProvider;
    
    public Function() : this(Startup.BuildServiceProvider()) { }

    // For tests
    public Function(IServiceProvider serviceProvider)
    {
        _geoApiClient = serviceProvider.GetRequiredService<IGoogleGeoApiClient>();
        _dynamoDbProvider = serviceProvider.GetRequiredService<IDynamoDbProvider>();
    }

    public async Task<APIGatewayHttpApiV2ProxyResponse> FunctionHandler(APIGatewayHttpApiV2ProxyRequest request, ILambdaContext context)
    {
        string? address = null;
        request.QueryStringParameters?.TryGetValue("address", out address);

        if (string.IsNullOrWhiteSpace(address))
            return PlainTextResponse(400, "Missing 'address' query parameter");

        var normalizedAddress = GeocodingHelper.NormalizeAddress(address);

        var cachedPlaceId = await _dynamoDbProvider.GetPlaceIdFromLookupAsync(normalizedAddress);
        if (cachedPlaceId is not null)
        {
            var cachedResponse = await _dynamoDbProvider.GetGeoResponseFromPlacesAsync(cachedPlaceId);
            if (cachedResponse is not null)
            {
                context.Logger.LogInformation($"Cache hit for: {normalizedAddress}");
                return JsonResponse(200, cachedResponse);
            }
        }

        context.Logger.LogInformation($"Cache miss, calling Google for: {normalizedAddress}");

        GeocodingResult result;

        try
        {
            result = await _geoApiClient.GeocodeAsync(address);
        }
        catch (Exception ex)
        {
            context.Logger.LogError($"Google Geocoding API error: {ex.Message}");
            return PlainTextResponse(502, "Geocoding service unavailable");
        }

        context.Logger.LogInformation($"Google status={result.Status} for: {normalizedAddress}");

        if (result.PlaceId is not null)
        {
            try
            {
                await _dynamoDbProvider.SaveToTablesAsync(normalizedAddress, result.PlaceId, result.RawJson);
                context.Logger.LogInformation($"Cached place_id={result.PlaceId}");
            }
            catch (Exception ex)
            {
                context.Logger.LogError($"Failed to cache result: {ex.Message}");
            }
        }

        return JsonResponse(GeocodingHelper.MapGoogleStatus(result.Status), result.RawJson);
    }

    private static APIGatewayHttpApiV2ProxyResponse JsonResponse(int statusCode, string body) =>
        new()
        {
            StatusCode = statusCode,
            Body = body,
            Headers = new Dictionary<string, string> { { "Content-Type", "application/json" } }
        };

    private static APIGatewayHttpApiV2ProxyResponse PlainTextResponse(int statusCode, string body) =>
        new()
        {
            StatusCode = statusCode,
            Body = body,
            Headers = new Dictionary<string, string> { { "Content-Type", "text/plain" } }
        };
}
