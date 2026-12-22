using Microsoft.Win32;

namespace CrabDesk.Bootstrapper;

internal static class WebView2Detector
{
    // https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution
    private const string Client = @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

    internal static bool IsInstalled() =>
        IsPresent(Read(RegistryHive.LocalMachine, RegistryView.Registry32),
                  Read(RegistryHive.CurrentUser, RegistryView.Default));

    internal static bool IsPresent(string? machine, string? user) => Valid(machine) || Valid(user);

    private static bool Valid(string? value) =>
        Version.TryParse(value, out var version) && version > new Version(0, 0, 0, 0);

    private static string? Read(RegistryHive hive, RegistryView view)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var key = root.OpenSubKey(Client);
            return key?.GetValue("pv") as string;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }
}
