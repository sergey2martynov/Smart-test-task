using System.Web;
using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;
using Newtonsoft.Json;
using Smart_test_task.Models;

namespace Smart_test_task.Clients;

public class GoogleGeoApiClient : IGoogleGeoApiClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IAmazonSimpleSystemsManagement _ssmClient;
    private static string? _apiKey;

    public GoogleGeoApiClient(IHttpClientFactory httpClientFactory, IAmazonSimpleSystemsManagement ssmClient)
    {
        _httpClientFactory = httpClientFactory;
        _ssmClient = ssmClient;
    }

    private async Task<string> GetApiKeyAsync()
    {
        if (_apiKey is not null)
            return _apiKey;

        var response = await _ssmClient.GetParameterAsync(new GetParameterRequest
        {
            Name = "/smart-test-task/google-geocode-api-key",
            WithDecryption = true
        });

        _apiKey = response.Parameter.Value;
        return _apiKey;
    }

    public async Task<GeocodingResult> GeocodeAsync(string address)
    {
        var apiKey = await GetApiKeyAsync();
        var encodedAddress = HttpUtility.UrlEncode(address);
        var url = $"https://maps.googleapis.com/maps/api/geocode/json?address={encodedAddress}&key={apiKey}";

        var httpClient = _httpClientFactory.CreateClient(nameof(GoogleGeoApiClient));
        var rawJson = await httpClient.GetStringAsync(url);

        var geocodeResponse = JsonConvert.DeserializeObject<GeocodeResponse>(rawJson);
        var status = geocodeResponse?.Status ?? "UNKNOWN_ERROR";
        var placeId = geocodeResponse?.Results.FirstOrDefault()?.PlaceId;

        return new GeocodingResult(rawJson, placeId, status);
    }
}
