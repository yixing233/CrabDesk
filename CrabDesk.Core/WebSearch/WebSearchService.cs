using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace CrabDesk.Core;

/// <summary>
/// Dispatches bounded, opt-in web evidence retrieval to one of the built-in
/// providers. Search results stay untrusted input data: only titles and short
/// snippets are forwarded, never full pages.
/// </summary>
public sealed class WebSearchService : IDisposable
{
    public const int MaxItemsPerRun = TavilySearchService.MaxItemsPerRun;
    private const int MaxResultsPerItem = 3;
    private const int MaxTitleLength = 180;
    private const int MaxSnippetLength = 360;
    private const int MaxEvidenceLength = 1200;

    private readonly HttpClient _client;
    private readonly bool _ownsClient;
    private readonly TavilySearchService _tavily;

    public WebSearchService(HttpClient? client = null)
    {
        _ownsClient = client is null;
        _client = client ?? new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _tavily = new TavilySearchService(_client);
    }

    public async Task<IReadOnlyList<AiClassificationInput>> SearchAsync(
        WebSearchOptions options,
        IReadOnlyList<AiClassificationInput> items,
        CancellationToken cancellationToken = default)
    {
        var info = WebSearchProviderCatalog.Get(options.Provider);
        if (info.RequiresApiKey && string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new AiWebSearchRequestException($"{info.DisplayName} API key is missing.");
        }

        var endpoint = ResolveEndpoint(options, info);
        if (options.Provider == WebSearchProvider.Tavily)
        {
            // Keep the fixed-endpoint implementation and its strict payload.
            return await _tavily.SearchAsync(options.ApiKey, items, cancellationToken).ConfigureAwait(false);
        }

        var candidates = items
            .Where(item => !string.IsNullOrWhiteSpace(item.DisplayName))
            .GroupBy(item => item.DisplayName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Take(MaxItemsPerRun)
            .ToArray();
        var evidenceItems = new List<AiClassificationInput>(candidates.Length);
        foreach (var item in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var evidence = await SearchOneAsync(options, endpoint, item.DisplayName.Trim(), cancellationToken)
                .ConfigureAwait(false);
            if (!string.IsNullOrEmpty(evidence))
            {
                evidenceItems.Add(item with { WebEvidence = evidence });
            }
        }

        return evidenceItems;
    }

    private static Uri ResolveEndpoint(WebSearchOptions options, WebSearchProviderInfo info)
    {
        if (info.RequiresEndpoint)
        {
            if (string.IsNullOrWhiteSpace(options.Endpoint) ||
                !Uri.TryCreate(options.Endpoint.Trim(), UriKind.Absolute, out var custom) ||
                custom.Scheme != Uri.UriSchemeHttps)
            {
                throw new AiWebSearchRequestException($"{info.DisplayName} endpoint must be an https URL.");
            }

            return custom;
        }

        return new Uri(info.DefaultEndpoint);
    }

    private async Task<string?> SearchOneAsync(
        WebSearchOptions options,
        Uri endpoint,
        string query,
        CancellationToken cancellationToken)
    {
        using var request = options.Provider switch
        {
            WebSearchProvider.Brave => BuildGetRequest(
                new Uri($"{endpoint}?q={Uri.EscapeDataString(query)}&count={MaxResultsPerItem}"),
                "X-Subscription-Token",
                options.ApiKey),
            WebSearchProvider.Bing => BuildGetRequest(
                new Uri($"{endpoint}?q={Uri.EscapeDataString(query)}&count={MaxResultsPerItem}&responseFilter=Webpages"),
                "Ocp-Apim-Subscription-Key",
                options.ApiKey),
            WebSearchProvider.SearXng => BuildGetRequest(
                new Uri($"{endpoint.ToString().TrimEnd('/')}/search?q={Uri.EscapeDataString(query)}&format=json&limit={MaxResultsPerItem}"),
                null,
                null),
            WebSearchProvider.Serper => BuildJsonRequest(
                endpoint,
                new { q = query, num = MaxResultsPerItem },
                "X-API-KEY",
                options.ApiKey),
            WebSearchProvider.Exa => BuildJsonRequest(
                endpoint,
                new
                {
                    query,
                    numResults = MaxResultsPerItem,
                    contents = new { text = new { maxCharacters = MaxSnippetLength } }
                },
                "x-api-key",
                options.ApiKey),
            _ => throw new AiWebSearchRequestException("Unsupported web search provider.")
        };

        try
        {
            using var response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiWebSearchRequestException(
                    $"{WebSearchProviderCatalog.Get(options.Provider).DisplayName} endpoint returned HTTP {(int)response.StatusCode}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return ReadEvidence(options.Provider, document.RootElement);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (AiWebSearchRequestException)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException)
        {
            throw new AiWebSearchRequestException("Web search request failed.", exception);
        }
    }

    private static HttpRequestMessage BuildGetRequest(Uri uri, string? headerName, string? headerValue)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (headerName is not null)
        {
            request.Headers.TryAddWithoutValidation(headerName, headerValue?.Trim());
        }

        return request;
    }

    private static HttpRequestMessage BuildJsonRequest(
        Uri uri,
        object payload,
        string headerName,
        string apiKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.TryAddWithoutValidation(headerName, apiKey.Trim());
        return request;
    }

    private static string? ReadEvidence(WebSearchProvider provider, JsonElement root)
    {
        var results = provider switch
        {
            WebSearchProvider.Brave => TryArray(root, "web", "results"),
            WebSearchProvider.Serper => TryPropertyArray(root, "organic"),
            WebSearchProvider.Bing => TryArray(root, "webPages", "value"),
            WebSearchProvider.Exa => TryPropertyArray(root, "results"),
            WebSearchProvider.SearXng => TryPropertyArray(root, "results"),
            _ => null
        };

        if (results is not { } entries)
        {
            throw new AiWebSearchRequestException("Web search response did not contain a results array.");
        }

        var snippets = new List<string>(MaxResultsPerItem);
        foreach (var entry in entries.EnumerateArray().Take(MaxResultsPerItem))
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var title = NormalizeText(provider switch
            {
                WebSearchProvider.Bing => ReadString(entry, "name"),
                _ => ReadString(entry, "title")
            }, MaxTitleLength);
            var content = NormalizeText(provider switch
            {
                WebSearchProvider.Brave => ReadString(entry, "description"),
                WebSearchProvider.Serper or WebSearchProvider.Bing => ReadString(entry, "snippet"),
                WebSearchProvider.Exa => ReadString(entry, "text") ?? ReadString(entry, "summary"),
                _ => ReadString(entry, "content")
            }, MaxSnippetLength);
            if (title.Length == 0 && content.Length == 0)
            {
                continue;
            }

            snippets.Add(title.Length == 0
                ? content
                : content.Length == 0
                    ? title
                    : $"{title}: {content}");
        }

        return snippets.Count == 0
            ? null
            : NormalizeText(string.Join("\n", snippets), MaxEvidenceLength);
    }

    private static JsonElement? TryPropertyArray(JsonElement root, string propertyName) =>
        root.ValueKind == JsonValueKind.Object &&
        root.TryGetProperty(propertyName, out var value) &&
        value.ValueKind == JsonValueKind.Array
            ? value
            : null;

    private static JsonElement? TryArray(JsonElement root, string outerName, string innerName)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty(outerName, out var outer) ||
            outer.ValueKind != JsonValueKind.Object ||
            !outer.TryGetProperty(innerName, out var inner) ||
            inner.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        return inner;
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string NormalizeText(string? value, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var withoutControlCharacters = new string(value
            .Where(character => !char.IsControl(character))
            .ToArray());
        var normalized = string.Join(" ", withoutControlCharacters.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return normalized.Length <= maximumLength
            ? normalized
            : normalized[..maximumLength];
    }

    public void Dispose()
    {
        _tavily.Dispose();
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }
}
