using CrabDesk.Core;
using CrabDesk.Native;
using Xunit;

namespace CrabDesk.Runtime.Tests;

public sealed class DesktopShortcutRefreshTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("CrabDesk-Shortcut-");

    [Fact]
    public async Task ShortcutKeepsItsIdentityAcrossExclusiveInstallerWrite()
    {
        using var provider = new DesktopItemProvider([_root.FullName]);
        var path = Path.Combine(_root.FullName, "Application.lnk");
        DesktopItemRef during;
        using (var stream = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stream.WriteByte(1);
            during = Assert.Single(await provider.EnumerateAsync(), item => item.FileSystemPath == path);
        }
        var after = Assert.Single(await provider.EnumerateAsync(), item => item.FileSystemPath == path);
        Assert.Equal(after.Key, during.Key);
        Assert.NotEqual(path.ToUpperInvariant(), after.Key.Value);
    }

    [Fact]
    public async Task InstallerShortcutIsReportedWhileOtherDesktopFilesAreStillBeingWritten()
    {
        var user = _root.CreateSubdirectory("User").FullName;
        var common = _root.CreateSubdirectory("Public").FullName;
        using var provider = new DesktopItemProvider([user, common]);
        var notified = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        provider.ItemsChanged += (_, _) => notified.TrySetResult();
        var shortcut = Path.Combine(common, "Application.lnk");
        File.WriteAllText(Path.Combine(common, "setup.tmp"), "shortcut");
        File.Move(Path.Combine(common, "setup.tmp"), shortcut);

        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (!notified.Task.IsCompleted && deadline.Elapsed < TimeSpan.FromSeconds(2))
        {
            File.AppendAllText(Path.Combine(user, "install.log"), ".");
            await Task.Delay(45);
        }
        Assert.True(notified.Task.IsCompleted, "Continuous writes postponed the shortcut notification.");
        Assert.Contains(await provider.EnumerateAsync(), item =>
            item.Kind == DesktopItemKind.Shortcut && item.FileSystemPath == shortcut);
    }

    [Fact]
    public async Task PublicDesktopCreatedAfterStartupIsIncludedInTheNextSnapshot()
    {
        var user = _root.CreateSubdirectory("User").FullName;
        var common = Path.Combine(_root.FullName, "Public");
        using var provider = new DesktopItemProvider([user, common]);
        var before = await provider.EnumerateAsync();
        Assert.False(provider.HasUnreportedDesktopItems(before));
        Directory.CreateDirectory(common);
        var shortcut = Path.Combine(common, "Installed.lnk");
        File.WriteAllText(shortcut, "shortcut");
        Assert.DoesNotContain(before, item => item.FileSystemPath == shortcut);
        Assert.True(provider.HasUnreportedDesktopItems(before));
        var after = await provider.EnumerateAsync();
        Assert.Contains(after, item => item.FileSystemPath == shortcut);
        Assert.False(provider.HasUnreportedDesktopItems(after));
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Public")]
    public async Task ReconciliationDetectsARevealedShortcutWithoutRefreshingForHiddenFiles(string directory)
    {
        var user = _root.CreateSubdirectory("User").FullName;
        var common = _root.CreateSubdirectory("Public").FullName;
        using var original = new DesktopItemProvider([user, common]);
        var snapshot = await original.EnumerateAsync();
        var folder = Path.Combine(_root.FullName, directory);
        var shortcut = Path.Combine(folder, "Installed.lnk");
        File.WriteAllText(Path.Combine(folder, "desktop.ini"), "");
        File.WriteAllText(Path.Combine(folder, "~$document.docx"), "");
        File.WriteAllText(shortcut, "shortcut");
        File.SetAttributes(shortcut, FileAttributes.Hidden);
        Assert.False(original.HasUnreportedDesktopItems(snapshot));
        File.SetAttributes(shortcut, FileAttributes.Normal);
        // Simulate losing notifications between the previous snapshot and
        // a fresh watch subscription. No new event will identify this file.
        using var provider = new DesktopItemProvider([user, common]);
        Assert.True(provider.HasUnreportedDesktopItems(snapshot));
        var latest = await provider.EnumerateAsync();
        Assert.False(provider.HasUnreportedDesktopItems(latest));
        Assert.Contains(latest, item => item.Kind == DesktopItemKind.Shortcut && item.FileSystemPath == shortcut);
    }

    public void Dispose() => _root.Delete(recursive: true);
}
