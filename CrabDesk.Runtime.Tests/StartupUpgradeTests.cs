using CrabDesk.Runtime;
using Microsoft.Win32;
using Xunit;

namespace CrabDesk.Runtime.Tests;

public sealed class StartupUpgradeTests
{
    [Theory]
    [InlineData("\"{0}\"", true)]
    [InlineData("\"{0}\" --background", true)]
    [InlineData("{0}", true)]
    [InlineData("\"{0}\" --custom", false)]
    [InlineData("\"{0}.other\"", false)]
    [InlineData(null, false)]
    public void RemovedWinUiHostOnlyMigratesKnownCommandsInSameDirectory(string? format, bool migrate)
    {
        using var fixture = new StartupFixture();
        var legacy = Path.Combine(fixture.Directory.FullName, "CrabDesk.WinUI.exe");
        string? command = format is null ? null : string.Format(format, legacy);
        if (command != null) fixture.Key.SetValue("CrabDesk", command);
        StartupRegistration.NormalizeLaunchCommand(Registry.CurrentUser, fixture.Path, fixture.Host);
        Assert.Equal(migrate ? $"\"{fixture.Host}\"" : command, fixture.Key.GetValue("CrabDesk"));
        Assert.Equal(migrate, StartupRegistration.IsEnabled(Registry.CurrentUser, fixture.Path));
    }

    [Fact]
    public void DevelopmentHostNeverTakesOverAnotherInstallationsStartupEntry()
    {
        using var fixture = new StartupFixture();
        var command = $"\"{fixture.Directory.FullName}\\other\\CrabDesk.WinUI.exe\"";
        fixture.Key.SetValue("CrabDesk", command);
        StartupRegistration.NormalizeLaunchCommand(Registry.CurrentUser, fixture.Path, fixture.Host);
        Assert.Equal(command, fixture.Key.GetValue("CrabDesk"));
    }

    private sealed class StartupFixture : IDisposable
    {
        public readonly DirectoryInfo Directory = System.IO.Directory.CreateTempSubdirectory("CrabDesk upgrade ");
        public readonly string Path = @"Software\CrabDesk\Tests\Startup-" + Guid.NewGuid().ToString("N");
        public RegistryKey Key { get; }
        public string Host => System.IO.Path.Combine(Directory.FullName, "CrabDesk.exe");
        public StartupFixture()
        {
            Key = Registry.CurrentUser.CreateSubKey(Path);
            File.WriteAllText(Host, "fixture");
        }
        public void Dispose()
        {
            Key.Dispose();
            Registry.CurrentUser.DeleteSubKey(Path);
            Directory.Delete(true);
        }
    }
}
