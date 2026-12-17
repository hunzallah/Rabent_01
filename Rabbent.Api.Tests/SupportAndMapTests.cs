using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Rabbent.Api.Configuration;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Services;
using Rabbent.UI.Services;

namespace Rabbent.Api.Tests;

public class SupportAndMapTests
{
    // 15550100 style numbers are reserved for examples.
    [Theory]
    [InlineData("+1 (555) 010-0123", "15550100123")]
    [InlineData("0015550100123", "15550100123")]
    [InlineData("15550100123", "15550100123")]
    [InlineData("05550100123", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("YOUR_NUMBER", null)]
    [InlineData("+1234567", null)]
    [InlineData("+1234567890123456", null)]
    public void WhatsAppNumber_AcceptsOnlyInternationalNumbers(string? input, string? expected) =>
        Assert.Equal(expected, WhatsAppNumber.Normalize(input));

    [Fact]
    public void WhatsAppLink_EncodesTheMessageAndOrderNumber()
    {
        Assert.Equal("https://wa.me/15550100123?text=Hi%20%26%20hello%3F%20%23%C3%A9%0A%2B1", WhatsAppLink.Build("15550100123", "Hi & hello? #é\n+1"));
        Assert.Equal("https://wa.me/15550100123?text=About%20RBN-20261218-1234.", WhatsAppLink.Build("15550100123", "About {orderNumber}.", "RBN-20261218-1234"));
    }

    [Fact]
    public async Task Geocoding_ReadsTheProviderAnswer_AndSendsTheRequest()
    {
        var provider = new FakeProvider(HttpStatusCode.OK,
            """{"results":[{"lat":31.5,"lon":74.3,"formatted":"12 Test Road, Lahore","housenumber":"12","street":"Test Road","city":"Lahore","country":"Pakistan"}]}""");
        var place = await Service(provider).ReverseAsync(31.5, 74.3, default);
        Assert.Equal("12 Test Road", place!.AddressLine1);
        Assert.Equal("Lahore", place.City);
        Assert.Contains("reverse?lat=31.5&lon=74.3", provider.Url);

        await Service(provider).SearchAsync("A & B", default);
        Assert.Contains("text=A%20%26%20B", provider.Url);
        Assert.Contains("filter=countrycode:pk", provider.Url);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "{}")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "{}")]
    public async Task Geocoding_FailsSafely(HttpStatusCode status, string body)
    {
        var error = await Assert.ThrowsAsync<ApiException>(() => Service(new FakeProvider(status, body)).ReverseAsync(1, 1, default));
        Assert.Equal(503, error.StatusCode);
        Assert.DoesNotContain("test-key", error.Message);
    }

    [Fact]
    public void SharedMapFiles_AreIdenticalInBothFrontEnds()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Rabbent.sln"))) root = Path.GetDirectoryName(root)!;
        foreach (var file in new[] { "js/maps.js", "lib/leaflet/leaflet.js", "lib/leaflet/leaflet.css" })
            Assert.Equal(File.ReadAllText(Path.Combine(root, "wwwroot", file)), File.ReadAllText(Path.Combine(root, "Rabbent.UI", "wwwroot", file)));
    }

    private static GeoapifyGeocodingService Service(FakeProvider provider) =>
        new(new HttpClient(provider), Options.Create(new MapOptions { GeocodingApiKey = "test-key" }), NullLogger<GeoapifyGeocodingService>.Instance);

    private sealed class FakeProvider(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string Url { get; private set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri!.AbsoluteUri;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
