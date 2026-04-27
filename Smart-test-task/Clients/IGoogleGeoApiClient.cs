using Smart_test_task.Models;

namespace Smart_test_task.Clients;

public interface IGoogleGeoApiClient
{
    Task<GeocodingResult> GeocodeAsync(string address);
}
