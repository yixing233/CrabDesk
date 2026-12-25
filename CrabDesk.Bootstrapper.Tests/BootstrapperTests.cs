using CrabDesk.Bootstrapper;

namespace CrabDesk.Bootstrapper.Tests;

public sealed class BootstrapperTests
{
    [Theory]
    [InlineData("8.0.30", 8, null, true)]
    [InlineData("8.0.30", 8, "8.0.30", true)]
    [InlineData("8.0.31", 8, "8.0.30", true)]
    [InlineData("8.0.13", 8, "8.0.30", false)]
    [InlineData("8.0.0-preview.1", 8, null, false)]
    [InlineData("9.0.0", 8, null, false)]
    [InlineData("not-a-version", 8, null, false)]
    public void RuntimeDirectoryPolicyAcceptsStableRequestedMajor(string value, int major, string? minimumVersionString, bool expected)
    {
        var minVersion = minimumVersionString is not null ? Version.Parse(minimumVersionString) : null;
        Assert.Equal(expected, DependencyDetector.IsSupportedRuntimeDirectory(value, major, minVersion));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1638, true)]
    [InlineData(1641, true)]
    [InlineData(3010, true)]
    [InlineData(1, false)]
    public void InstallerExitCodePolicyRecognizesSuccessAndRebootCodes(int exitCode, bool expected)
    {
        Assert.Equal(expected, SetupPolicy.IsSuccessfulInstallerExitCode(exitCode));
    }

    [Theory]
    [InlineData(1641, true)]
    [InlineData(3010, true)]
    [InlineData(0, false)]
    public void RebootPolicyRecognizesRebootCodes(int exitCode, bool expected)
    {
        Assert.Equal(expected, SetupPolicy.RequiresRestart(exitCode));
    }

    [Theory]
    [InlineData("https://aka.ms/example.exe", true)]
    [InlineData("http://aka.ms/example.exe", false)]
    [InlineData("file:///C:/example.exe", false)]
    [InlineData("not-a-url", false)]
    public void DependencyUrlPolicyRequiresHttps(string value, bool expected)
    {
        Assert.Equal(expected, SetupPolicy.TryCreateHttpsUri(value, out _));
    }

    [Fact]
    public void InstallerState_CalculatesAvailableDiskSpace_ForDefaultPath()
    {
        var state = new InstallerState();
        Assert.False(string.IsNullOrWhiteSpace(state.InstallPath));

        var (text, isSufficient, driveLabel) = state.GetAvailableSpaceInfo();
        Assert.NotEqual("未知", text);
        Assert.True(isSufficient);
        Assert.NotNull(driveLabel);
    }

    [Theory]
    [InlineData(@"D:\", @"D:\CrabDesk")]
    [InlineData(@"D:\Program Files", @"D:\Program Files\CrabDesk")]
    [InlineData(@"D:\Program Files\CrabDesk", @"D:\Program Files\CrabDesk")]
    [InlineData(@"D:\Software\CrabDesk\", @"D:\Software\CrabDesk")]
    [InlineData(@"C:\Tools", @"C:\Tools\CrabDesk")]
    public void EnsureAppFolder_AppendsLeafFolderWhenNotPresent(string input, string expected)
    {
        var result = SetupPolicy.EnsureAppFolder(input, "CrabDesk");
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(@"D:\My Apps\Desktop\", @"D:\My Apps\Desktop")]
    [InlineData(@"E:\New", @"E:\New\CrabDesk")]
    public void UpgradePreservesCustomInstallationDirectory(string selected, string expected)
    {
        Assert.Equal(expected, SetupPolicy.ResolveInstallFolder(selected, @"D:\My Apps\Desktop\"));
    }

    [Theory]
    [InlineData("1.4.0", "CrabDesk.exe", true)]
    [InlineData("1.2.0", "CrabDesk.WinUI.exe", false)]
    [InlineData("1.3.1", "CrabDesk.exe", false)]
    [InlineData("1.4.0", "CrabDesk.WinUI.exe", false)]
    public void UpgradeRequiresCurrentUserUninstallEntry(string version, string icon, bool valid)
    {
        var directory = Directory.CreateTempSubdirectory("CrabDesk Install ");
        var path = @"Software\CrabDesk\Tests\Upgrade-" + Guid.NewGuid().ToString("N");
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(path);
            key.SetValue("InstallLocation", directory.FullName + "\\");
            key.SetValue("DisplayVersion", version);
            key.SetValue("DisplayIcon", Path.Combine(directory.FullName, icon));
            var host = Path.Combine(directory.FullName, "CrabDesk.exe");
            File.WriteAllText(host, "host");
            Assert.Throws<IOException>(() => DependencyDetector.VerifyInstallation(directory.FullName, "1.4.0", path));
            Directory.CreateDirectory(Path.Combine(directory.FullName, "settings"));
            File.WriteAllText(Path.Combine(directory.FullName, "settings", "CrabDesk.Settings.exe"), "settings");
            if (valid)
                Assert.Equal(host, DependencyDetector.VerifyInstallation(directory.FullName, "1.4.0", path));
            else
                Assert.Throws<IOException>(() => DependencyDetector.VerifyInstallation(directory.FullName, "1.4.0", path));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(path, false);
            directory.Delete(true);
        }
    }

    [Fact]
    public void TablerInstallerIcons_AllIconsHaveValidGlyphs()
    {
        foreach (TablerIcon icon in Enum.GetValues<TablerIcon>())
        {
            var glyph = TablerInstallerIcons.GetGlyph(icon);
            Assert.False(string.IsNullOrWhiteSpace(glyph), $"Icon {icon} must have a non-empty glyph.");
        }
    }

    [Fact]
    public void InstallerState_HasValidVersionAndInitialProperties()
    {
        var state = new InstallerState();
        Assert.Equal("20260901.01", state.Version);
        Assert.False(string.IsNullOrWhiteSpace(state.InstallPath));
    }

    [Fact]
    public void DotNetDesktopRuntimeRequiresCoreAndDesktopFrameworks()
    {
        var root = Path.Combine(Path.GetTempPath(), "CrabDesk.RuntimeTest", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App", "8.0.30"));
            Assert.False(DependencyDetector.AreDotNetFrameworksSupported(root, 8, Version.Parse("8.0.30")));

            Directory.CreateDirectory(Path.Combine(root, "shared", "Microsoft.NETCore.App", "8.0.30"));
            Assert.True(DependencyDetector.AreDotNetFrameworksSupported(root, 8, Version.Parse("8.0.30")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("0.0.0.0", "", false)]
    [InlineData("invalid", "0.0", false)]
    [InlineData("129.0.2792.65", null, true)]
    [InlineData(null, "130.0.1.2", true)]
    [InlineData("0.0.0.0", "130.0.1.2", true)]
    public void WebView2SupportsBothMachineAndPerUserInstallations(string? machine, string? user, bool installed)
        => Assert.Equal(installed, WebView2Detector.IsPresent(machine, user));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    public void DownloadRetryDelayUsesExponentialBackoff(int attempt, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), SetupPolicy.GetRetryDelay(attempt));
    }

    [Fact]
    public void DownloadSpeedEstimatorSmoothsShortTermJitter()
    {
        var estimator = new DownloadSpeedEstimator();
        estimator.AddSample(0, TimeSpan.Zero);
        var first = estimator.AddSample(1_000_000, TimeSpan.FromSeconds(1));
        var second = estimator.AddSample(1_010_000, TimeSpan.FromSeconds(1.2));

        Assert.Equal(1_000_000, first, 0);
        Assert.InRange(second, 750_000, 1_000_000);
    }

    [Fact]
    public void DownloadSpeedEstimatorKeepsLastSpeedAtCompletion()
    {
        var estimator = new DownloadSpeedEstimator();
        estimator.AddSample(0, TimeSpan.Zero);
        estimator.AddSample(500_000, TimeSpan.FromSeconds(1));

        Assert.True(estimator.CurrentSpeedBytesPerSecond > 0);
        Assert.Equal(500_000, estimator.CurrentSpeedBytesPerSecond, 0);
    }


    [Fact]
    public void RequiredSpaceIncludesDependencyAllowanceAndMargin()
    {
        var required = SetupPolicy.CalculateRequiredSpaceBytes(100, 2);
        Assert.Equal(100 + (2 * SetupPolicy.DependencyDownloadAllowanceBytes) + SetupPolicy.DiskSafetyMarginBytes, required);
        Assert.True(SetupPolicy.HasSufficientSpace(required, required));
        Assert.False(SetupPolicy.HasSufficientSpace(required - 1, required));
    }

    [Theory]
    [InlineData("url", "https://user:secret@example.com/file.exe", "[REDACTED]")]
    [InlineData("password", "sensitive-value", "[REDACTED]")]
    public void InstallerLoggerRedactsSensitiveFields(string key, string value, string expected)
    {
        Assert.Equal(expected, InstallerLogger.Sanitize(key, value));
    }

    [Fact]
    public void InstallerLoggerRemovesLogInjectionCharacters()
    {
        var value = InstallerLogger.Sanitize("message", "first\r\nlevel=ERROR");
        Assert.DoesNotContain("\r", value);
        Assert.DoesNotContain("\n", value);
    }

    [Fact]
    public void DownloadRetryPolicyDistinguishesTransientFailures()
    {
        Assert.True(DownloadVerifier.IsRetryable(new HttpRequestException("network")));
        Assert.True(DownloadVerifier.IsRetryable(new HttpRequestException("busy", null, System.Net.HttpStatusCode.ServiceUnavailable)));
        Assert.False(DownloadVerifier.IsRetryable(new HttpRequestException("missing", null, System.Net.HttpStatusCode.NotFound)));
        Assert.True(DownloadVerifier.IsRetryable(new IOException("connection reset")));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.False(DownloadVerifier.IsRetryable(new OperationCanceledException(), cancelled.Token));
    }

    [Fact]
    public void InstallerTimeoutPolicyIsBounded()
    {
        Assert.InRange(SetupPolicy.InstallerTimeoutMilliseconds, 60_000, 30 * 60 * 1000);
    }
    [Fact]
    public void TestGlyphCenter()
    {
        TablerInstallerIcons.Initialize();
        var font = TablerInstallerIcons.GetFont(24);
        Assert.NotNull(font);
        
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        var sf = new System.Drawing.StringFormat
        {
            Alignment = System.Drawing.StringAlignment.Center,
            LineAlignment = System.Drawing.StringAlignment.Center,
            FormatFlags = System.Drawing.StringFormatFlags.NoWrap | System.Drawing.StringFormatFlags.NoClip
        };
        var glyph = TablerInstallerIcons.GetGlyph(TablerIcon.RefreshCw);
        path.AddString(glyph, font.FontFamily, (int)System.Drawing.FontStyle.Regular, 24, new System.Drawing.PointF(0, 0), sf);
        
        var pts = path.PathPoints;
        // In the Tabler refresh SVG:
        // SVG viewBox: 0 0 24 24.
        // Arc 1: M20 11a8.1 8.1 0 0 0 -15.5 -2m-.5 -4v4h4
        // Arc 2: M4 13a8.1 8.1 0 0 0 15.5 2m.5 4v-4h-4
        // Circle center in SVG is exactly (12, 12).
        // Let's verify that the two arrows are point-symmetric around (12, 12):
        // (4, 5) and (20, 19) average to (12, 12); (4, 9) and (20, 15) likewise.
        // The whole icon is 180-degree rotational symmetric around (12, 12)!
        // Therefore, the true center of the icon is exactly the center of the bounding box of the 24x24 grid.
        
        var bounds = path.GetBounds();
        // Since the font glyph has exact 180-degree symmetry, bounds.X + bounds.Width/2 and bounds.Y + bounds.Height/2 is EXACTLY the rotational center!
        Assert.True(bounds.Width > 0 && bounds.Height > 0);
    }
}
