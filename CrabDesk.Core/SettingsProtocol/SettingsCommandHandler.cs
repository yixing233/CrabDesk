using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrabDesk.Core.SettingsProtocol;

public interface ISettingsRuntime
{
    DesktopBox? FirstBox { get; }
    string? BackupDirectory => null;
    SettingsCapabilities Capabilities { get; }
    DesktopStatusSnapshot DesktopStatus { get; }
    Task ApplyAsync(SettingsPatch patch);
    Task ReconnectDesktopAsync();
    void SetPaused(bool paused);
}

/// <summary>
/// Validates and executes the settings commands the Tauri window sends over the
/// pipe. It holds no UI types: the host supplies delegates that read the live
/// settings object and apply changes on its own UI thread.
/// </summary>
/// <remarks>
/// Not thread-safe by design. The host serializes every call on one dispatcher
/// so that reading, validating, applying and computing the revision happen in a
/// single step.
/// </remarks>
public sealed class SettingsCommandHandler
{
    public const int ProtocolVersion = 1;
    public static readonly string[] Routes = ["general", "hotkeys", "desktop-icons", "appearance", "widgets",
        "boxes", "organization", "file-shelf", "backup", "about", "ai"];

    private readonly Func<AppSettings> _readSettings;
    private readonly Action<IconSkinStyle> _applyIconSkinStyle;
    private readonly string _sessionId;
    private readonly ISettingsRuntime? _runtime;
    private SettingsSnapshot? _snapshot;

    public SettingsCommandHandler(
        Func<AppSettings> readSettings,
        Action<IconSkinStyle> applyIconSkinStyle,
        string sessionId,
        ISettingsRuntime? runtime = null)
    {
        _readSettings = readSettings ?? throw new ArgumentNullException(nameof(readSettings));
        _applyIconSkinStyle = applyIconSkinStyle ?? throw new ArgumentNullException(nameof(applyIconSkinStyle));
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        _sessionId = sessionId;
        _runtime = runtime;
    }

    /// <summary>
    /// Returns the current snapshot, advancing the revision only when one of the
    /// exported settings actually changed. Reading through the delegate each
    /// time keeps a replaced <see cref="AppSettings"/> instance observable.
    /// </summary>
    public SettingsSnapshot Snapshot()
    {
        var next = SettingsSnapshot.Capture(_readSettings(), _runtime?.FirstBox, _runtime?.BackupDirectory);
        if (_snapshot is null || next != (_snapshot with { Revision = 0, SessionId = null }))
        {
            _snapshot = next with { Revision = (_snapshot?.Revision ?? 0) + 1, SessionId = _sessionId };
        }

        return _snapshot;
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record PatchParams(JsonElement Patch, long? ExpectedRevision);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record PauseParams(bool? Paused);

    public async Task<SettingsResponseEnvelope> HandleAsync(SettingsRequestEnvelope request)
    {
        if (_runtime is null) return Handle(request);

        switch (request.Method)
        {
            case SettingsProtocolMethods.DesktopStatus:
                return Succeed(request, _runtime.DesktopStatus);
            case SettingsProtocolMethods.Reconnect:
                await _runtime.ReconnectDesktopAsync();
                return Succeed(request, _runtime.DesktopStatus);
            case SettingsProtocolMethods.SetPaused:
                if (!TryDeserialize(request.Params, out PauseParams? pause) || pause?.Paused is not bool paused)
                    return InvalidParams(request);
                _runtime.SetPaused(paused);
                return Succeed(request, _runtime.DesktopStatus);
            case SettingsProtocolMethods.General:
            case SettingsProtocolMethods.BoxSurface:
            case SettingsProtocolMethods.TitleBar:
            case SettingsProtocolMethods.Icons:
            case SettingsProtocolMethods.DesktopIconLabel:
            case SettingsProtocolMethods.IconSkin:
            case SettingsProtocolMethods.WidgetAppearance:
            case SettingsProtocolMethods.Hotkeys:
            case SettingsProtocolMethods.Backup:
            case SettingsProtocolMethods.Updates:
            case SettingsProtocolMethods.ResetAppearance:
            case SettingsProtocolMethods.ResetAppearanceGroup:
                break;
            default:
                return Handle(request);
        }

        if (!TryDeserialize(request.Params, out PatchParams? parameters) || parameters is null)
            return InvalidParams(request);
        if (request.Method == SettingsProtocolMethods.ResetAppearance &&
            parameters.Patch.ValueKind != JsonValueKind.Undefined)
            return InvalidParams(request);

        SettingsPatch? patch;
        try
        {
            patch = request.Method == SettingsProtocolMethods.ResetAppearance
                ? new SettingsPatch.ResetAppearance()
                : SettingsPatch.Parse(request.Method, parameters.Patch);
        }
        catch (JsonException)
        {
            return InvalidParams(request);
        }

        if (patch is null) return InvalidParams(request);
        var current = Snapshot();
        if (parameters.ExpectedRevision is { } expected && expected != current.Revision)
            return Conflict(request, current.Revision);

        await _runtime.ApplyAsync(patch);
        return Succeed(request, Snapshot());
    }

    public SettingsResponseEnvelope Handle(SettingsRequestEnvelope request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Method switch
        {
            SettingsProtocolMethods.Hello => HandleHello(request),
            SettingsProtocolMethods.SettingsGet => Succeed(request, Snapshot()),
            SettingsProtocolMethods.AppearanceSetIconSkinStyle => HandleSetIconSkinStyle(request),
            _ => Fail(request, new SettingsProtocolError(
                "unsupportedMethod",
                $"不支持的方法：{request.Method}。"))
        };
    }

    private SettingsResponseEnvelope HandleHello(SettingsRequestEnvelope request)
    {
        if (!TryDeserialize(request.Params, out HelloParams? hello) || hello?.ProtocolVersions is null)
        {
            return Fail(request, new SettingsProtocolError("invalidParams", "hello 参数无效。"));
        }

        if (!hello.ProtocolVersions.Contains(ProtocolVersion))
        {
            return Fail(request, new SettingsProtocolError(
                "protocolVersionUnsupported",
                $"不支持的协议版本：{string.Join(",", hello.ProtocolVersions)}。"));
        }

        return Succeed(request, new HelloResult(ProtocolVersion, _sessionId, Routes,
            _runtime?.Capabilities ?? new SettingsCapabilities(false, [])));
    }

    private SettingsResponseEnvelope HandleSetIconSkinStyle(SettingsRequestEnvelope request)
    {
        if (!TryDeserialize(request.Params, out SetIconSkinStyleParams? parameters) || parameters is null)
        {
            return Fail(request, new SettingsProtocolError("invalidParams", "缺少图标样式参数。"));
        }

        if (!SettingsProtocolJson.TryParseIconSkinStyle(parameters.Style, out var style))
        {
            return Fail(request, new SettingsProtocolError(
                "invalidParams",
                $"无效的图标样式：{parameters.Style ?? "(null)"}。"));
        }

        // Refresh first so a change made by another entry point is visible
        // before the client's expected revision is compared.
        var current = Snapshot();
        if (parameters.ExpectedRevision is { } expected && expected != current.Revision)
        {
            return Conflict(request, current.Revision);
        }

        _applyIconSkinStyle(style);
        var updated = Snapshot();
        return Succeed(request, new SetIconSkinStyleResult(
            updated.Revision,
            updated.Appearance.IconSkinStyle));
    }

    private static bool TryDeserialize<T>(JsonElement element, out T? value)
    {
        if (element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            value = default;
            return false;
        }

        try
        {
            value = element.Deserialize<T>(SettingsProtocolJson.Options);
            return value is not null;
        }
        catch (JsonException)
        {
            value = default;
            return false;
        }
    }

    private static SettingsResponseEnvelope Succeed(SettingsRequestEnvelope request, object result) =>
        new() { Id = request.Id, Result = result };

    private static SettingsResponseEnvelope InvalidParams(SettingsRequestEnvelope request) =>
        Fail(request, new SettingsProtocolError("invalidParams", "设置参数无效。"));

    private static SettingsResponseEnvelope Conflict(SettingsRequestEnvelope request, long revision) =>
        Fail(request, new SettingsProtocolError("revisionConflict", "设置已更新，请重新读取后再修改。", revision));

    private static SettingsResponseEnvelope Fail(SettingsRequestEnvelope request, SettingsProtocolError error) =>
        new() { Id = request.Id, Error = error };
}
