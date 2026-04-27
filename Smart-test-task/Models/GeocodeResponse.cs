using Newtonsoft.Json;

namespace Smart_test_task.Models;

public class GeocodeResponse
{
    [JsonProperty("status")]
    public string Status { get; set; } = string.Empty;

    [JsonProperty("results")]
    public List<GeocodeResult> Results { get; set; } = new();
}

public class GeocodeResult
{
    [JsonProperty("place_id")]
    public string PlaceId { get; set; } = string.Empty;

    [JsonProperty("formatted_address")]
    public string FormattedAddress { get; set; } = string.Empty;
}
