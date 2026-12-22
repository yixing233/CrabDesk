namespace CrabDesk.Core;

/// <summary>
/// Built-in web evidence providers. Values are persisted, so new members are
/// appended and retired ones keep their slot.
/// </summary>
public enum WebSearchProvider
{
    Tavily = 0,
    Brave = 1,
    Serper = 2,
    Bing = 3,
    Exa = 4,
    SearXng = 5
}

/// <summary>UI-facing description of one provider; the host exposes this list.</summary>
public sealed record WebSearchProviderInfo(
    string Id,
    string DisplayName,
    bool RequiresApiKey,
    bool RequiresEndpoint,
    string DefaultEndpoint,
    string ConsoleUrl,
    string Hint);

public sealed record WebSearchOptions(
    WebSearchProvider Provider,
    string ApiKey,
    string? Endpoint = null);

public static class WebSearchProviderCatalog
{
    public const WebSearchProvider Default = WebSearchProvider.Tavily;

    public static IReadOnlyList<WebSearchProviderInfo> All { get; } =
    [
        new("tavily", "Tavily", true, false, "https://api.tavily.com/search",
            "https://app.tavily.com", "面向 AI 的搜索接口，直接返回摘要文本。"),
        new("brave", "Brave Search", true, false, "https://api.search.brave.com/res/v1/web/search",
            "https://api.search.brave.com/app/keys", "独立索引，返回标题与描述。"),
        new("serper", "Serper", true, false, "https://google.serper.dev/search",
            "https://serper.dev/api-key", "Google 结果转接，返回自然搜索结果。"),
        new("bing", "Bing Web Search", true, false, "https://api.bing.microsoft.com/v7.0/search",
            "https://portal.azure.com", "Azure 资源，返回 Web 页面摘要。"),
        new("exa", "Exa", true, false, "https://api.exa.ai/search",
            "https://dashboard.exa.ai", "面向研究内容的语义搜索，可返回正文片段。"),
        new("searxng", "SearXNG（自建）", false, true, "",
            "https://docs.searxng.org", "自建元搜索实例，需要开启 JSON 输出，无需密钥。")
    ];

    public static WebSearchProviderInfo Get(WebSearchProvider provider) =>
        All.FirstOrDefault(item => ToWire(provider) == item.Id) ?? All[0];

    public static string ToWire(WebSearchProvider provider) => provider switch
    {
        WebSearchProvider.Brave => "brave",
        WebSearchProvider.Serper => "serper",
        WebSearchProvider.Bing => "bing",
        WebSearchProvider.Exa => "exa",
        WebSearchProvider.SearXng => "searxng",
        _ => "tavily"
    };

    public static bool TryParse(string? value, out WebSearchProvider provider)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "tavily":
                provider = WebSearchProvider.Tavily;
                return true;
            case "brave":
                provider = WebSearchProvider.Brave;
                return true;
            case "serper":
                provider = WebSearchProvider.Serper;
                return true;
            case "bing":
                provider = WebSearchProvider.Bing;
                return true;
            case "exa":
                provider = WebSearchProvider.Exa;
                return true;
            case "searxng":
                provider = WebSearchProvider.SearXng;
                return true;
            default:
                provider = Default;
                return false;
        }
    }
}
