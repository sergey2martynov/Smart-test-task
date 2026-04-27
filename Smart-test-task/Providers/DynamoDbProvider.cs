using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Smart_test_task;

namespace Smart_test_task.Providers;

public class DynamoDbProvider : IDynamoDbProvider
{
    private readonly IAmazonDynamoDB _dynamoClient;

    public DynamoDbProvider(IAmazonDynamoDB dynamoClient)
    {
        _dynamoClient = dynamoClient;
    }

    private const string AttrNormalizedAddress = "normalized_address";
    private const string AttrPlaceId           = "place_id";
    private const string AttrGeoResponse       = "geo_response";
    private const string AttrTtl               = "ttl";

    public async Task<string?> GetPlaceIdFromLookupAsync(string normalizedAddress)
    {
        var response = await _dynamoClient.GetItemAsync(new GetItemRequest
        {
            TableName = DynamoSettings.LookupTableName,
            Key = new Dictionary<string, AttributeValue>
            {
                [AttrNormalizedAddress] = new AttributeValue { S = normalizedAddress }
            }
        });

        return response.Item.TryGetValue(AttrPlaceId, out var placeId) ? placeId.S : null;
    }

    public async Task<string?> GetGeoResponseFromPlacesAsync(string placeId)
    {
        var response = await _dynamoClient.GetItemAsync(new GetItemRequest
        {
            TableName = DynamoSettings.PlacesTableName,
            Key = new Dictionary<string, AttributeValue>
            {
                [AttrPlaceId] = new AttributeValue { S = placeId }
            }
        });

        return response.Item.TryGetValue(AttrGeoResponse, out var geoResponse) ? geoResponse.S : null;
    }

    public async Task SaveToTablesAsync(string normalizedAddress, string placeId, string geoResponse)
    {
        var ttl = new AttributeValue { N = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + DynamoSettings.CacheDurationSeconds).ToString() };

        await Task.WhenAll(
            _dynamoClient.PutItemAsync(new PutItemRequest
            {
                TableName = DynamoSettings.LookupTableName,
                Item = new Dictionary<string, AttributeValue>
                {
                    [AttrNormalizedAddress] = new AttributeValue { S = normalizedAddress },
                    [AttrPlaceId]           = new AttributeValue { S = placeId },
                    [AttrTtl]               = ttl
                }
            }),
            _dynamoClient.PutItemAsync(new PutItemRequest
            {
                TableName = DynamoSettings.PlacesTableName,
                Item = new Dictionary<string, AttributeValue>
                {
                    [AttrPlaceId]     = new AttributeValue { S = placeId },
                    [AttrGeoResponse] = new AttributeValue { S = geoResponse },
                    [AttrTtl]         = ttl
                }
            })
        );
    }
}
