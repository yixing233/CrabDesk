using System.Text.Json;
using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;

namespace CrabDesk.Runtime;

internal sealed class SettingsMaintenance(CrabDeskRuntime runtime, Func<IntPtr> windowHandle)
{
    private SettingsOperation? _operation;
    private string? _installer;
    private bool _confirmPreview;
    private Guid _listId;
    private IReadOnlyList<JsonElement[]> _pages = [];
    private readonly Dictionary<string, (DateTime Modified, DateTime? Preview)> _listed = new(StringComparer.OrdinalIgnoreCase);

    private bool _changingLayout;
    public bool ChangingLayout => Running && _changingLayout;
    private bool Running => _operation?.Running == true;

    public void Disconnect()
    {
        _operation?.Cancel();
        _installer = null;
        _listId = Guid.Empty;
        _pages = [];
        _listed.Clear();
    }

    public async Task<SettingsResponseEnvelope> HandleAsync(SettingsRequestEnvelope request)
    {
        try
        {
            var result = await ExecuteAsync(request.Method, request.Params);
            return new() { Id = request.Id, Result = result };
        }
        catch (Exception error)
        {
            return new() { Id = request.Id, Error = new("maintenanceError", error.Message) };
        }
    }

    private async Task<object?> ExecuteAsync(string method, JsonElement args)
    {
        if (method is "operation.status" or "operation.cancel" or "about.install")
        {
            if (_operation is null || args.GetProperty("id").GetGuid() != _operation.Id)
                throw new InvalidOperationException("操作已过期。");
            if (method == "operation.cancel") _operation.Cancel();
            if (method == "about.install")
            {
                if (Running || _installer is null || (_confirmPreview && !args.GetProperty("confirmPreview").GetBoolean()))
                    throw new InvalidOperationException("请先完成更新验证与确认。");
                var path = _installer;
                _installer = null;
                runtime.LaunchUpdateInstaller(path);
                return true;
            }
            return _operation.Snapshot();
        }

        if (method == "about.get")
            return new { Version = runtime.CurrentVersion, runtime.ConfigDirectory, runtime.BackupDirectory,
                Update = Update(runtime.LastUpdateCheck) };
        if (method == "diagnostics.hostText") return runtime.GetDesktopHostDiagnosticsText();
        if (Running) throw new InvalidOperationException("请等待当前操作完成。");

        switch (method)
        {
            case "backup.list":
                var entries = await runtime.GetBackupsAsync();
                _pages = await Task.Run(() => BuildPages(entries));
                _listId = Guid.NewGuid();
                _listed.Clear();
                foreach (var item in entries)
                {
                    var png = JsonBackupService.GetPreviewPath(item.Path);
                    _listed[item.Path] = (item.CreatedAt.UtcDateTime,
                        string.Equals(png, item.DesktopPreviewPath, StringComparison.OrdinalIgnoreCase)
                            ? File.GetLastWriteTimeUtc(png) : null);
                }
                return Page(0);
            case "backup.preview":
                var path = ListedPath(args);
                var offset = args.GetProperty("offset").GetInt32();
                var modified = _listed[path].Preview ?? throw new InvalidOperationException("未找到桌面快照。");
                return await Task.Run(() => ReadPreview(path, modified, offset));
            case "backup.more":
                if (args.GetProperty("id").GetGuid() != _listId) throw new InvalidOperationException("请刷新备份记录。");
                return Page(args.GetProperty("index").GetInt32());
            case "backup.create":
                return new { (await runtime.CreateBackupAsync()).FileName };
            case "backup.delete":
                await runtime.DeleteBackupAsync(ListedPath(args));
                return true;
            case "backup.restore":
                return Restore(ListedPath(args));
            case "backup.directory":
                return await SettingsPicker.PickFolderAsync(windowHandle());
            case "backup.export":
                var save = await SettingsPicker.PickSaveFileAsync(windowHandle(), $"CrabDesk-layout-{DateTime.Now:yyyyMMdd-HHmm}", ".json");
                if (save is null) return false;
                await runtime.ExportBackupAsync(save);
                return true;
            case "backup.import":
                var file = await SettingsPicker.PickOpenFileAsync(windowHandle(), ".json");
                return file is null ? null : Restore(file);
            case "backup.migrate":
                if (!runtime.IsLocalCoodeskerInstalled()) throw new InvalidOperationException("未检测到本机酷呆桌面配置。");
                return Migrate(null);
            case "backup.importCoodesker":
                var source = await SettingsPicker.PickOpenFileAsync(windowHandle(), ".backup", ".json", ".cache");
                return source is null ? null : Migrate(source);
            case "about.check":
                return Update(await runtime.CheckForUpdatesAsync());
            case "about.download":
                if (runtime.LastUpdateCheck.LatestVersion != args.GetProperty("version").GetString())
                    throw new InvalidOperationException("可用版本已变化，请重新检查更新。");
                return Start("正在准备下载", DownloadAsync);
            case "about.openRelease":
                runtime.OpenLatestReleasePage();
                return true;
            case "about.openConfig":
                runtime.OpenConfigDirectory();
                return true;
            case "about.clearCache":
                return runtime.ClearThumbnailCache();
            case "about.reset":
                var reset = await runtime.ResetLayoutAsync();
                return new { BackupFileName = reset.Backup.FileName, reset.DisabledRuleCount };
            case "diagnostics.run":
                return Start("正在测量桌面线程响应", async operation =>
                    Report(await runtime.RunDesktopStallDiagnosticsAsync(operation.Token)));
            default:
                throw new InvalidOperationException("不支持的维护操作。");
        }
    }

    private object Start(string stage, Func<SettingsOperation, Task<object>> execute, bool changingLayout = false)
    {
        _changingLayout = changingLayout;
        _installer = null;
        _operation = new SettingsOperation(stage);
        _ = _operation.RunAsync(execute);
        return _operation.Snapshot();
    }

    private object Restore(string path) => Start("正在备份当前布局并读取文件", async operation =>
    {
        await runtime.RestoreBackupAsync(path, operation.Token, operation.BeginApply);
        return true;
    }, changingLayout: true);

    private object Migrate(string? path) => Start("正在备份当前布局并读取酷呆桌面数据", async operation =>
    {
        var result = path is null
            ? await runtime.MigrateFromLocalCoodeskerAsync(true, operation.Token, operation.BeginApply)
            : await runtime.ImportFromCoodeskerBackupAsync(path, true, operation.Token, operation.BeginApply);
        return new { result.Success, result.Message };
    }, changingLayout: true);

    private async Task<object> DownloadAsync(SettingsOperation operation)
    {
        var result = await runtime.DownloadUpdateAsync(new Progress<UpdateDownloadProgress>(operation.Report), operation.Token);
        operation.Token.ThrowIfCancellationRequested();
        if (!result.Success) throw new InvalidOperationException(result.Message);
        _installer = result.InstallerPath;
        _confirmPreview = result.IsPrerelease && !result.SignatureTrusted;
        return new { ConfirmPreview = _confirmPreview, result.Message };
    }

    private string ListedPath(JsonElement args)
    {
        var path = args.GetProperty("path").GetString();
        if (path is null || !_listed.TryGetValue(path, out var timestamp) ||
            !string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(Path.GetFullPath(runtime.BackupDirectory)),
                StringComparison.OrdinalIgnoreCase) || File.GetLastWriteTimeUtc(path) != timestamp.Modified)
            throw new InvalidOperationException("备份记录已变化，请刷新后重试。");
        return path;
    }

    private static object ReadPreview(string backup, DateTime modified, int offset)
    {
        // Accept only the companion written by JsonBackupService. Never accept a client-supplied image path.
        var png = JsonBackupService.GetPreviewPath(backup);
        var file = new FileInfo(png);
        if (!file.Exists || file.LastWriteTimeUtc != modified || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException("桌面快照已变化，请刷新备份列表。");
        using var stream = File.OpenRead(png);
        const int chunk = 384 * 1024;
        if (offset < 0 || offset % chunk != 0 || offset >= stream.Length || stream.Length > 64 * 1024 * 1024)
            throw new InvalidDataException("快照大小或读取位置无效。");
        Span<byte> header = stackalloc byte[8];
        stream.ReadExactly(header);
        if (!header.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new InvalidDataException("快照格式无效。");
        stream.Position = offset;
        var data = new byte[Math.Min(chunk, stream.Length - offset)];
        stream.ReadExactly(data);
        // Base64url avoids JSON escaping '+' and keeps each reply below the 1 MiB pipe limit.
        return new { Data = Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_'),
            Next = stream.Position, Total = stream.Length };
    }

    private object Page(int index)
    {
        if (index < 0 || index >= _pages.Count) throw new InvalidOperationException("请刷新备份记录。");
        var page = new { Id = _listId, Entries = _pages[index], HasMore = index + 1 < _pages.Count };
        if (!page.HasMore) _pages = [];
        return page;
    }

    // Account for escaped filenames and titles in the 1 MiB wire limit.
    private static List<JsonElement[]> BuildPages(IReadOnlyList<LayoutBackupInfo> entries)
    {
        var pages = new List<JsonElement[]>();
        var page = new List<JsonElement>();
        var bytes = 0;
        foreach (var entry in entries)
        {
            var encoded = JsonSerializer.SerializeToUtf8Bytes(Entry(entry), SettingsProtocolJson.Options);
            if (encoded.Length > SettingsFrameCodec.MaxFrameBytes - 1024)
            {
                // A single oversized preview must not hide other backups or prevent restoring it.
                encoded = JsonSerializer.SerializeToUtf8Bytes(Entry(entry, omitPreview: true), SettingsProtocolJson.Options);
            }
            if (bytes + encoded.Length + 1 > SettingsFrameCodec.MaxFrameBytes - 1024)
            {
                pages.Add(page.ToArray());
                page.Clear();
                bytes = 0;
            }
            page.Add(JsonSerializer.Deserialize<JsonElement>(encoded));
            bytes += encoded.Length + 1;
        }
        pages.Add(page.ToArray());
        return pages;
    }

    // Windows stores #AARRGGBB while CSS expects #RRGGBBAA.
    private static string CssColor(string color) =>
        color is { Length: 9 } && color[0] == '#' ? "#" + color[3..] + color[1..3] : color;

    private static object Entry(LayoutBackupInfo entry, bool omitPreview = false)
    {
        var snapshot = entry.Snapshot;
        var file = new FileInfo(entry.Path);
        return new
        {
            entry.Path, entry.FileName, entry.CreatedAt, SizeBytes = file.Exists ? file.Length : 0,
            entry.SchemaVersion, entry.BoxCount, entry.RuleCount, entry.MonitorCount, entry.IconCount,
            Snapshot = new
            {
                snapshot.DesktopBounds,
                PreviewOmitted = omitPreview,
                Boxes = omitPreview ? [] : snapshot.Boxes.Select(box => box with
                {
                    Background = CssColor(box.Background), Accent = CssColor(box.Accent)
                }),
                IconPositions = omitPreview ? [] : snapshot.IconPositions ?? [],
                WallpaperPath = omitPreview ? "" : snapshot.WallpaperPath, HasPreviewImage = entry.HasDesktopPreview,
                PreviewIncludesBoxes = snapshot.DesktopPreviewIncludesBoxes
            }
        };
    }

    private static object Update(UpdateCheckResult result) => new
    {
        Status = JsonNamingPolicy.CamelCase.ConvertName(result.Status.ToString()),
        result.Message, result.CurrentVersion, result.LatestVersion, result.ReleasePageUrl,
        CanDownload = result.Status == UpdateCheckStatus.UpdateAvailable &&
            !string.IsNullOrWhiteSpace(result.InstallerUrl) && !string.IsNullOrWhiteSpace(result.Sha256Url)
    };

    private static object Report(DesktopStallReport report) => new
    {
        report.CapturedAt, report.IdleBaselineMs, report.OrdinaryFolderMs, report.DesktopFolderMs,
        report.CrabDeskSurfaceMs, Verdict = JsonNamingPolicy.CamelCase.ConvertName(report.Verdict.ToString()),
        Extensions = report.Extensions.Select(item => new
        {
            item.Name, item.Product, item.Path, Kind = JsonNamingPolicy.CamelCase.ConvertName(item.Kind.ToString())
        }).ToArray(),
        report.Notes
    };
}
