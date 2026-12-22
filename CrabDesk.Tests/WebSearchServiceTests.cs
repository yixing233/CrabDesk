using System.Net;
using System.Text;
using System.Text.Json;
using CrabDesk.Core;

namespace CrabDesk.Tests;

public sealed class WebSearchServiceTests
{
    [Fact]
    public void CatalogExposesSixBuiltInProviders()
    {
        var ids = WebSearchProviderCatalog.All.Select(provider => provider.Id).ToArray();

        Assert.Equal(
            ["tavily", "brave", "serper", "bing", "exa", "searxng"],
            ids);
        Assert.All(
            WebSearchProviderCatalog.All,
            provider => Assert.False(string.IsNullOrWhiteSpace(provider.DisplayName)));
    }

    [Theory]
    [InlineData("tavily", WebSearchProvider.Tavily)]
    [InlineData("Brave", WebSearchProvider.Brave)]
    [InlineData("SERPER", WebSearchProvider.Serper)]
    [InlineData("bing", WebSearchProvider.Bing)]
    [InlineData("exa", WebSearchProvider.Exa)]
    [InlineData("searxng", WebSearchProvider.SearXng)]
    public void WireIdsRoundTrip(string wire, WebSearchProvider expected)
    {
        Assert.True(WebSearchProviderCatalog.TryParse(wire, out var parsed));
        Assert.Equal(expected, parsed);
        Assert.Equal(wire.ToLowerInvariant(), WebSearchProviderCatalog.ToWire(parsed));
    }

    [Fact]
    public async Task BraveUsesSubscriptionHeaderAndReadsWebResults()
    {
        HttpRequestMessage? captured = null;
        using var service = new WebSearchService(new HttpClient(new Stub(request =>
        {
            captured = request;
            return Json("""{"web":{"results":[{"title":"Brave tool","description":"Independent index."}]}}""");
        })));

        var result = await service.SearchAsync(
            new WebSearchOptions(WebSearchProvider.Brave, "brave-key"),
            [new AiClassificationInput("1", "Example Tool")]);

        Assert.Equal(HttpMethod.Get, captured!.Method);
        Assert.StartsWith("https://api.search.brave.com/res/v1/web/search", captured.RequestUri!.AbsoluteUri);
        Assert.Equal("brave-key", captured.Headers.GetValues("X-Subscription-Token").Single());
        Assert.Contains("Brave tool", Assert.Single(result).WebEvidence);
        Assert.Contains("Independent index", result[0].WebEvidence);
    }

    [Fact]
    public async Task SerperPostsQueryAndReadsOrganicResults()
    {
        string? body = null;
        HttpRequestMessage? captured = null;
        using var service = new WebSearchService(new HttpClient(new Stub(async request =>
        {
            captured = request;
            body = await request.Content!.ReadAsStringAsync();
            return Json("""{"organic":[{"title":"Serper hit","snippet":"Google relay snippet."}]}""");
        })));

        var result = await service.SearchAsync(
            new WebSearchOptions(WebSearchProvider.Serper, "serper-key"),
            [new AiClassificationInput("1", "Example Tool")]);

        Assert.Equal(HttpMethod.Post, captured!.Method);
        Assert.Equal("serper-key", captured.Headers.GetValues("X-API-KEY").Single());
        using var document = JsonDocument.Parse(body!);
        Assert.Equal("Example Tool", document.RootElement.GetProperty("q").GetString());
        Assert.Equal(3, document.RootElement.GetProperty("num").GetInt32());
        Assert.Contains("Serper hit", Assert.Single(result).WebEvidence);
    }

    [Fact]
    public async Task BingReadsWebPageValues()
    {
        using var service = new WebSearchService(new HttpClient(new Stub(_ =>
            Json("""{"webPages":{"value":[{"name":"Bing page","snippet":"Bing snippet."}]}}"""))));

        var result = await service.SearchAsync(
            new WebSearchOptions(WebSearchProvider.Bing, "bing-key"),
            [new AiClassificationInput("1", "Example Tool")]);

        var evidence = Assert.Single(result).WebEvidence!;
        Assert.Contains("Bing page", evidence);
        Assert.Contains("Bing snippet", evidence);
    }

    [Fact]
    public async Task ExaReadsTitleAndText()
    {
        using var service = new WebSearchService(new HttpClient(new Stub(_ =>
            Json("""{"results":[{"title":"Exa doc","text":"Semantic snippet."}]}"""))));

        var result = await service.SearchAsync(
            new WebSearchOptions(WebSearchProvider.Exa, "exa-key"),
            [new AiClassificationInput("1", "Example Tool")]);

        Assert.Contains("Exa doc", Assert.Single(result).WebEvidence);
    }

    [Fact]
    public async Task SearXngUsesConfiguredHttpsEndpointWithoutKey()
    {
        HttpRequestMessage? captured = null;
        using var service = new WebSearchService(new HttpClient(new Stub(request =>
        {
            captured = request;
            return Json("""{"results":[{"title":"Meta hit","content":"Aggregated snippet."}]}""");
        })));

        var result = await service.SearchAsync(
            new WebSearchOptions(WebSearchProvider.SearXng, string.Empty, "https://search.example.com"),
            [new AiClassificationInput("1", "Example Tool")]);

        Assert.StartsWith("https://search.example.com/search?", captured!.RequestUri!.AbsoluteUri);
        Assert.Contains("format=json", captured.RequestUri.AbsoluteUri);
        Assert.Contains("Meta hit", Assert.Single(result).WebEvidence);
    }

    [Fact]
    public async Task SearXngRejectsNonHttpsEndpoint()
    {
        using var service = new WebSearchService(new HttpClient(new Stub(_ => Json("{}"))));

        var error = await Assert.ThrowsAsync<AiWebSearchRequestException>(() =>
            service.SearchAsync(
                new WebSearchOptions(WebSearchProvider.SearXng, string.Empty, "http://insecure.example.com"),
                [new AiClassificationInput("1", "Example Tool")]));

        Assert.Contains("https", error.TechnicalMessage);
    }

    [Fact]
    public async Task MissingKeyIsRejectedBeforeAnyRequest()
    {
        var calls = 0;
        using var service = new WebSearchService(new HttpClient(new Stub(_ =>
        {
            calls++;
            return Json("{}");
        })));

        await Assert.ThrowsAsync<AiWebSearchRequestException>(() =>
            service.SearchAsync(
                new WebSearchOptions(WebSearchProvider.Brave, string.Empty),
                [new AiClassificationInput("1", "Example Tool")]));

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task ProviderErrorsDoNotLeakTheRequestBody()
    {
        using var service = new WebSearchService(new HttpClient(new Stub(_ =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("key=super-secret", Encoding.UTF8, "text/plain")
            }))));

        var error = await Assert.ThrowsAsync<AiWebSearchRequestException>(() =>
            service.SearchAsync(
                new WebSearchOptions(WebSearchProvider.Exa, "exa-key"),
                [new AiClassificationInput("1", "Example Tool")]));

        Assert.DoesNotContain("super-secret", error.Message);
        Assert.DoesNotContain("super-secret", error.TechnicalMessage);
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class Stub(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        public Stub(Func<HttpRequestMessage, HttpResponseMessage> handler)
            : this(request => Task.FromResult(handler(request)))
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => handler(request);
    }
}
