namespace Smart_test_task.Providers;

public interface IDynamoDbProvider
{
    Task<string?> GetPlaceIdFromLookupAsync(string normalizedAddress);
    Task<string?> GetGeoResponseFromPlacesAsync(string placeId);
    Task SaveToTablesAsync(string normalizedAddress, string placeId, string geoResponse);
}
