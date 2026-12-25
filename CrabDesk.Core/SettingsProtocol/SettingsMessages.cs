using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrabDesk.Core.SettingsProtocol;

public sealed class SettingsRequestEnvelope
{
    public string Type { get; set; } = "request";
    public string Id { get; set; } = string.Empty;
    public string Method { get; set; } = string.Empty;
    public JsonElement Params { get; set; }
}

public sealed class SettingsResponseEnvelope
{
    public string Type { get; init; } = "response";
    public string Id { get; init; } = string.Empty;
    public object? Result { get; init; }
    public SettingsProtocolError? Error { get; init; }
}

public sealed class SettingsEventEnvelope
{
    public string Type { get; init; } = "event";
    public string Event { get; init; } = SettingsEventNames.SettingsChanged;
    public required object Data { get; init; }
}

public static class SettingsEventNames
{
    public const string SettingsChanged = "settings.changed";
    public const string DesktopChanged = "desktop.changed";
}

public sealed record SettingsProtocolError(string Code, string Message, long? Revision = null);

public sealed record HelloParams(int[] ProtocolVersions);

public sealed record SettingsCapabilities(bool AcrylicSupported, IReadOnlyList<string> FontFamilies)
{
    public IReadOnlyList<WebSearchProviderInfo> WebSearchProviders => WebSearchProviderCatalog.All;
}

public sealed record HelloResult(int ProtocolVersion, string SessionId, string[] Routes, SettingsCapabilities Capabilities);

public sealed record HotkeyStatusSnapshot(string ShowDesktop, string OrganizeDesktop, string WidgetCenter);

public sealed record DesktopStatusSnapshot(bool Connected, bool Paused, HotkeyStatusSnapshot Hotkeys);

public sealed record SetIconSkinStyleParams(string? Style, long? ExpectedRevision);

public sealed record SetIconSkinStyleResult(long Revision, string IconSkinStyle);

public static class SettingsProtocolMethods
{
    public const string Hello = "hello";
    public const string SettingsGet = "settings.get";
    public const string AppearanceSetIconSkinStyle = "appearance.setIconSkinStyle";
    public const string General = "settings.setGeneral";
    public const string BoxSurface = "settings.setBoxSurface";
    public const string TitleBar = "settings.setTitleBar";
    public const string Icons = "settings.setIcons";
    public const string DesktopIconLabel = "settings.setDesktopIconLabel";
    public const string IconSkin = "settings.setIconSkin";
    public const string WidgetAppearance = "settings.setWidgetAppearance";
    public const string Hotkeys = "settings.setHotkeys";
    public const string Backup = "settings.setBackup";
    public const string Updates = "settings.setUpdates";
    public const string ResetAppearance = "settings.resetAppearance";
    public const string ResetAppearanceGroup = "settings.resetAppearanceGroup";
    public const string DesktopStatus = "desktop.getStatus";
    public const string Reconnect = "desktop.reconnect";
    public const string SetPaused = "desktop.setPaused";
}

public static class SettingsProtocolJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string ToWireThemeMode(ApplicationThemeMode mode) => mode switch
    {
        ApplicationThemeMode.Light => "light",
        ApplicationThemeMode.Dark => "dark",
        _ => "system"
    };

    public static ApplicationThemeMode FromWireThemeMode(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "light" => ApplicationThemeMode.Light,
        "dark" => ApplicationThemeMode.Dark,
        _ => ApplicationThemeMode.System
    };

    public static string ToWireIconSkinStyle(IconSkinStyle style) =>
        style == IconSkinStyle.Gradient ? "gradient" : "flat";

    public static bool TryParseIconSkinStyle(string? value, out IconSkinStyle style)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "flat":
                style = IconSkinStyle.Flat;
                return true;
            case "gradient":
                style = IconSkinStyle.Gradient;
                return true;
            default:
                style = default;
                return false;
        }
    }
}
