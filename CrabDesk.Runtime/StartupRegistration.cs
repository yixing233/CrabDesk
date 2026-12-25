using Microsoft.Win32;

namespace CrabDesk.Runtime;

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "CrabDesk";

    internal static bool IsEnabled(RegistryKey? registryRoot = null, string runKey = RunKey)
    {
        using var key = (registryRoot ?? Registry.CurrentUser).OpenSubKey(runKey);
        var executable = GetExecutable(key?.GetValue(ValueName) as string);
        return executable is not null && File.Exists(executable);
    }

    internal static void SetEnabled(bool enabled, RegistryKey? registryRoot = null, string runKey = RunKey, string? executablePath = null)
    {
        var root = registryRoot ?? Registry.CurrentUser;
        using var key = enabled ? root.CreateSubKey(runKey) : root.OpenSubKey(runKey, writable: true);
        if (key is null) return;
        if (enabled)
        {
            // The launch-to-tray preference decides whether to show settings.
            // Forcing --background here overrides that preference at logon.
            var executable = executablePath ?? Environment.ProcessPath
                ?? Path.Combine(AppContext.BaseDirectory, "CrabDesk.exe");
            key.SetValue(ValueName, $"\"{executable}\"");
        }
        else
        {
            key.DeleteValue(ValueName, false);
        }
    }

    internal static void NormalizeLaunchCommand(RegistryKey? registryRoot = null, string runKey = RunKey, string? hostPath = null)
    {
        var root = registryRoot ?? Registry.CurrentUser;
        using var key = root.OpenSubKey(runKey);
        if (key?.GetValue(ValueName) is not string command) return;
        hostPath ??= Environment.ProcessPath;
        if (!File.Exists(hostPath)) return;
        var normalized = command.Trim();
        const string background = " --background";
        if (normalized.EndsWith(background, StringComparison.OrdinalIgnoreCase))
            normalized = normalized[..^background.Length].TrimEnd();
        // Only migrate a previous host in this directory, even if its file has already been removed.
        var legacy = Path.Combine(Path.GetDirectoryName(hostPath)!, "CrabDesk.WinUI.exe");
        var migrate = Path.GetFileName(hostPath).Equals("CrabDesk.exe", StringComparison.OrdinalIgnoreCase) &&
                      (normalized.Equals(legacy, StringComparison.OrdinalIgnoreCase) ||
                       normalized.Equals($"\"{legacy}\"", StringComparison.OrdinalIgnoreCase));
        var removeBackground = command.Trim().Equals($"\"{hostPath}\" --background", StringComparison.OrdinalIgnoreCase);
        if (!migrate && !removeBackground) return;
        try
        {
            SetEnabled(true, root, runKey, hostPath);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // A read-only startup policy should not block desktop initialization.
            System.Diagnostics.Trace.TraceWarning("Could not migrate CrabDesk startup: {0}", exception.Message);
        }
    }

    private static string? GetExecutable(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        command = command.Trim();
        if (command[0] == '"')
        {
            var end = command.IndexOf('"', 1);
            return end > 1 ? command[1..end] : null;
        }
        var separator = command.IndexOf(' ');
        return separator < 0 ? command : command[..separator];
    }
}
