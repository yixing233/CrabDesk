using System.Runtime.InteropServices;
using CrabDesk.Core;
using CrabDesk.Native;
using Xunit;

namespace CrabDesk.Runtime.Tests;

public sealed class DesktopLaunchTests
{
    [Theory]
    [InlineData(@"C:\Users\Public\Desktop\Google Chrome.LNK", true)]
    [InlineData(@"C:\Program Files\Browser\browser.exe", true)]
    [InlineData(@"C:\Desktop\Site.url", true)]
    [InlineData(@"C:\Desktop\Application.appref-ms", true)]
    [InlineData(@"C:\Desktop\readme.txt", false)]
    [InlineData(@"C:\Desktop\Application.exe.txt", false)]
    [InlineData(@"shell:RecycleBinFolder", false)]
    [InlineData("relative.lnk", false)]
    public void ExplorerLaunchOnlyHandlesFullyQualifiedApplicationPaths(string path, bool expected)
    {
        Assert.Equal(expected, FileOperationService.UseExplorerForLaunch(path));
    }

    private sealed class ExplorerFactAttribute : FactAttribute
    {
        public ExplorerFactAttribute()
        {
            if (!Environment.UserInteractive || GetShellWindow() == IntPtr.Zero)
                Skip = "Requires an interactive Explorer desktop.";
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [ExplorerFact]
    public async Task ShortcutPreservesArgumentsAndWorkingDirectoryWithoutInheritingHostEnvironment()
    {
        var folder = Directory.CreateTempSubdirectory("CrabDesk launch ");
        var path = Path.Combine(folder.FullName, "Application (shortcut).lnk");
        var output = Path.Combine(folder.FullName, "result.txt");
        var marker = "CRABDESK_TEST_" + Guid.NewGuid().ToString("N");
        try
        {
            Environment.SetEnvironmentVariable(marker, "host-only");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic shortcut = shell.CreateShortcut(path);
            try
            {
                shortcut.TargetPath = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                shortcut.WorkingDirectory = folder.FullName;
                shortcut.WindowStyle = 7;
                shortcut.Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" +
                    $"$file='{output.Replace("'", "''")}'; " +
                    $"[IO.File]::WriteAllLines(($file+'.tmp'), " +
                    $"[string[]]@('argument with spaces', [Environment]::CurrentDirectory, ('marker=' + $env:{marker}))); " +
                    // Release the working directory before signalling completion to the test.
                    "[Environment]::CurrentDirectory=[Environment]::SystemDirectory; " +
                    "[IO.File]::Move(($file+'.tmp'), $file)\"";
                shortcut.Save();
            }
            finally
            {
                Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
            }
            new FileOperationService().Open(new DesktopItemRef
            {
                Key = new DesktopItemKey("path", path),
                Kind = DesktopItemKind.Shortcut,
                DisplayName = "Application",
                ParsingName = path,
                FileSystemPath = path
            });

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            while (!File.Exists(output)) await Task.Delay(100, timeout.Token);
            var lines = await File.ReadAllLinesAsync(output, timeout.Token);
            Assert.Equal("argument with spaces", lines[0]);
            Assert.Equal(folder.FullName, lines[1], ignoreCase: true);
            Assert.Equal("marker=", lines[2]);
        }
        finally
        {
            Environment.SetEnvironmentVariable(marker, null);
            folder.Delete(true);
        }
    }
}
