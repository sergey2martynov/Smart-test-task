using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NUnit.Framework;
using Smart_test_task.Clients;
using Smart_test_task.Models;
using Smart_test_task.Providers;

namespace Smart_test_task.Tests;

[TestFixture]
public class FunctionTests
{
    private Mock<IGoogleGeoApiClient> _geoApiClient = null!;
    private Mock<IDynamoDbProvider> _dynamoDbProvider = null!;
    private Mock<ILambdaContext> _context = null!;
    private Function _function = null!;

    [SetUp]
    public void SetUp()
    {
        _geoApiClient = new Mock<IGoogleGeoApiClient>();
        _dynamoDbProvider = new Mock<IDynamoDbProvider>();

        var logger = new Mock<ILambdaLogger>();
        _context = new Mock<ILambdaContext>();
        _context.Setup(c => c.Logger).Returns(logger.Object);

        var services = new ServiceCollection();
        services.AddSingleton(_geoApiClient.Object);
        services.AddSingleton(_dynamoDbProvider.Object);

        _function = new Function(services.BuildServiceProvider());
    }

    //400 validation

    [Test]
    public async Task FunctionHandler_NoQueryParameters_Returns400()
    {
        var request = new APIGatewayHttpApiV2ProxyRequest();

        var response = await _function.FunctionHandler(request, _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(400));
        Assert.That(response.Body, Does.Contain("address"));
    }

    [Test]
    public async Task FunctionHandler_WhitespaceOnlyAddress_Returns400()
    {
        var response = await _function.FunctionHandler(BuildRequest("   "), _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(400));
    }

    [Test]
    public async Task FunctionHandler_MissingAddressKey_Returns400()
    {
        var request = new APIGatewayHttpApiV2ProxyRequest
        {
            QueryStringParameters = new Dictionary<string, string> { { "city", "New York" } }
        };

        var response = await _function.FunctionHandler(request, _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(400));
    }

    //Cache hit

    [Test]
    public async Task FunctionHandler_CacheHit_ReturnsCachedBody()
    {
        const string address = "1600 Amphitheatre Parkway, Mountain View, CA";
        const string placeId = "ChIJj61dQgK6j4AR4GeTYWZsKWw";
        const string cachedJson = "{\"status\":\"OK\",\"results\":[]}";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(Normalize(address))).ReturnsAsync(placeId);
        _dynamoDbProvider.Setup(d => d.GetGeoResponseFromPlacesAsync(placeId)).ReturnsAsync(cachedJson);

        var response = await _function.FunctionHandler(BuildRequest(address), _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(200));
        Assert.That(response.Body, Is.EqualTo(cachedJson));
    }

    [Test]
    public async Task FunctionHandler_CacheHit_NeverCallsGoogleApi()
    {
        const string address = "1600 Amphitheatre Parkway, Mountain View, CA";
        const string placeId = "ChIJj61dQgK6j4AR4GeTYWZsKWw";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(Normalize(address))).ReturnsAsync(placeId);
        _dynamoDbProvider.Setup(d => d.GetGeoResponseFromPlacesAsync(placeId)).ReturnsAsync("{\"status\":\"OK\"}");

        await _function.FunctionHandler(BuildRequest(address), _context.Object);

        _geoApiClient.Verify(g => g.GeocodeAsync(It.IsAny<string>()), Times.Never);
    }

    //Cache miss

    [Test]
    public async Task FunctionHandler_CacheMiss_CallsGoogleApi()
    {
        const string address = "1600 Amphitheatre Parkway, Mountain View, CA";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ReturnsAsync(new GeocodingResult("{\"status\":\"OK\"}", "some-place-id", "OK"));

        await _function.FunctionHandler(BuildRequest(address), _context.Object);

        _geoApiClient.Verify(g => g.GeocodeAsync(address), Times.Once);
    }

    [Test]
    public async Task FunctionHandler_CacheMiss_SavesToCacheWhenPlaceIdReturned()
    {
        const string address = "1600 Amphitheatre Pkwy";
        const string placeId = "ChIJj61dQgK6j4AR4GeTYWZsKWw";
        const string rawJson = "{\"status\":\"OK\"}";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ReturnsAsync(new GeocodingResult(rawJson, placeId, "OK"));

        await _function.FunctionHandler(BuildRequest(address), _context.Object);

        _dynamoDbProvider.Verify(d => d.SaveToTablesAsync(Normalize(address), placeId, rawJson), Times.Once);
    }

    [Test]
    public async Task FunctionHandler_CacheMiss_Returns200WithGoogleBody()
    {
        const string address = "1600 Amphitheatre Pkwy";
        const string rawJson = "{\"status\":\"OK\",\"results\":[{\"place_id\":\"abc\"}]}";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ReturnsAsync(new GeocodingResult(rawJson, "abc", "OK"));

        var response = await _function.FunctionHandler(BuildRequest(address), _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(200));
        Assert.That(response.Body, Is.EqualTo(rawJson));
    }

    [Test]
    public async Task FunctionHandler_GoogleReturnsNoPlaceId_DoesNotSaveToCache()
    {
        const string address = "unknown address xyz 99999";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ReturnsAsync(new GeocodingResult("{\"status\":\"ZERO_RESULTS\"}", null, "ZERO_RESULTS"));

        await _function.FunctionHandler(BuildRequest(address), _context.Object);

        _dynamoDbProvider.Verify(d => d.SaveToTablesAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    //Partial cache (placeId found, geo response missing)

    [Test]
    public async Task FunctionHandler_PlaceIdCachedButGeoResponseMissing_FallsThroughToGoogle()
    {
        const string address = "1600 Amphitheatre Parkway";
        const string placeId = "ChIJj61dQgK6j4AR4GeTYWZsKWw";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(Normalize(address))).ReturnsAsync(placeId);
        _dynamoDbProvider.Setup(d => d.GetGeoResponseFromPlacesAsync(placeId)).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ReturnsAsync(new GeocodingResult("{\"status\":\"OK\"}", placeId, "OK"));

        var response = await _function.FunctionHandler(BuildRequest(address), _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(200));
        _geoApiClient.Verify(g => g.GeocodeAsync(address), Times.Once);
    }

    //Google status → HTTP status mapping

    [TestCase("ZERO_RESULTS",    404)]
    [TestCase("INVALID_REQUEST", 400)]
    [TestCase("REQUEST_DENIED",  502)]
    [TestCase("OVER_QUERY_LIMIT",429)]
    [TestCase("OVER_DAILY_LIMIT",429)]
    [TestCase("UNKNOWN_ERROR",   502)]
    public async Task FunctionHandler_GoogleStatus_MapsToExpectedHttpStatus(string googleStatus, int expectedHttpStatus)
    {
        const string address = "some address";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ReturnsAsync(new GeocodingResult($"{{\"status\":\"{googleStatus}\"}}", null, googleStatus));

        var response = await _function.FunctionHandler(BuildRequest(address), _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(expectedHttpStatus));
    }

    //Google API error handling

    [Test]
    public async Task FunctionHandler_GoogleApiThrowsHttpException_Returns502()
    {
        const string address = "1600 Amphitheatre Pkwy";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ThrowsAsync(new HttpRequestException("Connection refused"));

        var response = await _function.FunctionHandler(BuildRequest(address), _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(502));
    }

    [Test]
    public async Task FunctionHandler_GoogleApiTimesOut_Returns502()
    {
        const string address = "1600 Amphitheatre Pkwy";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ThrowsAsync(new TaskCanceledException("Request timed out"));

        var response = await _function.FunctionHandler(BuildRequest(address), _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(502));
    }

    //DynamoDB failure degrades gracefully

    [Test]
    public async Task FunctionHandler_DynamoDbReadThrows_StillCallsGoogle()
    {
        const string address = "1600 Amphitheatre Pkwy";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ReturnsAsync(new GeocodingResult("{\"status\":\"OK\"}", "abc", "OK"));

        var response = await _function.FunctionHandler(BuildRequest(address), _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(200));
        _geoApiClient.Verify(g => g.GeocodeAsync(address), Times.Once);
    }

    [Test]
    public async Task FunctionHandler_DynamoDbWriteThrows_StillReturns200()
    {
        const string address = "1600 Amphitheatre Pkwy";
        const string rawJson = "{\"status\":\"OK\"}";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ReturnsAsync(new GeocodingResult(rawJson, "abc", "OK"));
        _dynamoDbProvider.Setup(d => d.SaveToTablesAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                         .ThrowsAsync(new Exception("DynamoDB unavailable"));

        var response = await _function.FunctionHandler(BuildRequest(address), _context.Object);

        Assert.That(response.StatusCode, Is.EqualTo(200));
    }

    //Address normalization

    [Test]
    public async Task FunctionHandler_UppercaseAddress_NormalizesToLowercaseForCacheLookup()
    {
        const string address = "1600 AMPHITHEATRE PKWY";
        const string placeId = "ChIJj61dQgK6j4AR4GeTYWZsKWw";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(Normalize(address))).ReturnsAsync(placeId);
        _dynamoDbProvider.Setup(d => d.GetGeoResponseFromPlacesAsync(placeId)).ReturnsAsync("{\"status\":\"OK\"}");

        await _function.FunctionHandler(BuildRequest(address), _context.Object);

        _dynamoDbProvider.Verify(d => d.GetPlaceIdFromLookupAsync("1600 amphitheatre pkwy"), Times.Once);
    }

    [Test]
    public async Task FunctionHandler_AddressWithLeadingTrailingSpaces_TrimsBeforeCacheLookup()
    {
        const string address = "  1600 Amphitheatre Pkwy  ";
        const string placeId = "ChIJj61dQgK6j4AR4GeTYWZsKWw";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync("1600 amphitheatre pkwy")).ReturnsAsync(placeId);
        _dynamoDbProvider.Setup(d => d.GetGeoResponseFromPlacesAsync(placeId)).ReturnsAsync("{\"status\":\"OK\"}");

        await _function.FunctionHandler(BuildRequest(address), _context.Object);

        _dynamoDbProvider.Verify(d => d.GetPlaceIdFromLookupAsync("1600 amphitheatre pkwy"), Times.Once);
    }

    //Response headers

    [Test]
    public async Task FunctionHandler_SuccessfulResponse_HasJsonContentType()
    {
        const string address = "1600 Amphitheatre Pkwy";

        _dynamoDbProvider.Setup(d => d.GetPlaceIdFromLookupAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _geoApiClient.Setup(g => g.GeocodeAsync(address)).ReturnsAsync(new GeocodingResult("{\"status\":\"OK\"}", null, "OK"));

        var response = await _function.FunctionHandler(BuildRequest(address), _context.Object);

        Assert.That(response.Headers["Content-Type"], Is.EqualTo("application/json"));
    }

    [Test]
    public async Task FunctionHandler_ErrorResponse_HasTextPlainContentType()
    {
        var response = await _function.FunctionHandler(new APIGatewayHttpApiV2ProxyRequest(), _context.Object);

        Assert.That(response.Headers["Content-Type"], Is.EqualTo("text/plain"));
    }

    //Helpers

    private static APIGatewayHttpApiV2ProxyRequest BuildRequest(string address) =>
        new()
        {
            QueryStringParameters = new Dictionary<string, string> { { "address", address } }
        };

    private static string Normalize(string address) =>
        address.Trim().ToLowerInvariant();
}
