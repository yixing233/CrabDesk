using System.Diagnostics;
using Microsoft.Win32;

namespace CrabDesk.Bootstrapper;

internal static class DependencyDetector
{
    internal static bool IsInstalled(SetupDependency dependency) => dependency.Kind switch
    {
        SetupDependencyKind.DotNetDesktopRuntime =>
            IsDotNetDesktopRuntimeInstalled(dependency.RequiredMajorVersion, dependency.MinimumVersion),
        SetupDependencyKind.VisualCppRuntime =>
            IsVisualCppRuntimeInstalled(dependency.MinimumVersion ?? new Version(14, 0)),
        SetupDependencyKind.WebView2 =>
            WebView2Detector.IsInstalled(),
        _ => false
    };

    internal static bool IsSupportedRuntimeDirectory(string directoryName, int requiredMajorVersion, Version? minimumVersion = null)
    {
        if (directoryName.Contains('-', StringComparison.Ordinal) ||
            !Version.TryParse(directoryName, out var version))
        {
            return false;
        }

        if (version.Major != requiredMajorVersion)
        {
            return false;
        }

        if (minimumVersion is not null && version < minimumVersion)
        {
            return false;
        }

        return true;
    }

    private static bool IsDotNetDesktopRuntimeInstalled(int requiredMajorVersion, Version? minimumVersion = null)
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64");
            if (key?.GetValue("InstallLocation") is string configured && !string.IsNullOrWhiteSpace(configured))
            {
                roots.Add(configured);
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            roots.Add(Path.Combine(programFiles, "dotnet"));
        }

        foreach (var root in roots)
        {
            var sharedFramework = Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App");
            try
            {
                if (AreDotNetFrameworksSupported(root, requiredMajorVersion, minimumVersion))
                {
                    return true;
                }
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
            {
            }
        }

        return false;
    }

    internal static bool AreDotNetFrameworksSupported(
        string root,
        int requiredMajorVersion,
        Version? minimumVersion = null)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return false;
        }

        static bool HasSupportedVersion(string path, int major, Version? minimum)
        {
            try
            {
                return Directory.Exists(path) && Directory.EnumerateDirectories(path)
                    .Select(Path.GetFileName)
                    .Any(name => name is not null && IsSupportedRuntimeDirectory(name, major, minimum));
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
            {
                return false;
            }
        }

        return HasSupportedVersion(Path.Combine(root, "shared", "Microsoft.NETCore.App"), requiredMajorVersion, minimumVersion) &&
            HasSupportedVersion(Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App"), requiredMajorVersion, minimumVersion);
    }

    private static bool IsVisualCppRuntimeInstalled(Version minimumVersion)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X64");
            if (Convert.ToInt32(key?.GetValue("Installed", 0)) != 1)
            {
                return false;
            }

            var versionText = Convert.ToString(key?.GetValue("Version"))?.TrimStart('v', 'V');
            return Version.TryParse(versionText, out var version) && version >= minimumVersion;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or FormatException)
        {
            return false;
        }
    }

    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{8AF9FCA9-D889-4ED7-B5A2-AC052B94016D}_is1";

    // A successful child process alone cannot establish that the caller's HKCU was upgraded.
    internal static string VerifyInstallation(string directory, string version, string registration = UninstallKey)
    {
        using var key = Registry.CurrentUser.OpenSubKey(registration);
        var host = Path.Combine(directory, "CrabDesk.exe");
        var settings = Path.Combine(directory, "settings", "CrabDesk.Settings.exe");
        if (!File.Exists(host) || !File.Exists(settings))
            throw new IOException($"安装文件不完整，请重试安装到 {directory}。");

        if (key?.GetValue("InstallLocation") is not string installed ||
            !Path.TrimEndingDirectorySeparator(installed).Equals(Path.TrimEndingDirectorySeparator(directory), StringComparison.OrdinalIgnoreCase) ||
            key.GetValue("DisplayVersion") as string != version ||
            !host.Equals(key.GetValue("DisplayIcon") as string, StringComparison.OrdinalIgnoreCase))
            throw new IOException("当前用户的卸载信息未更新。请用原安装账户在原目录重新安装。");
        return host;
    }

    internal static bool TryGetExistingInstallation(out string? installPath, out string? installedVersion)
    {
        installPath = null;
        installedVersion = null;

        var hives = new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine };
        var views = new[] { RegistryView.Registry64, RegistryView.Registry32 };

        foreach (var hive in hives)
        {
            foreach (var view in views)
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var key = baseKey.OpenSubKey(UninstallKey);
                    if (key != null)
                    {
                        var loc = key.GetValue("InstallLocation") as string;
                        var ver = key.GetValue("DisplayVersion") as string;
                        if (!string.IsNullOrWhiteSpace(loc) && Directory.Exists(loc))
                        {
                            installPath = loc;
                            installedVersion = ver ?? string.Empty;
                            return true;
                        }
                    }
                }
                catch
                {
                }
            }
        }

        // Fallback: check standard paths
        var candidates = new[]
        {
            @"D:\Program Files\CrabDesk",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "CrabDesk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "CrabDesk")
        };

        foreach (var dir in candidates)
        {
            var exe = Path.Combine(dir, "CrabDesk.exe");
            if (!File.Exists(exe)) exe = Path.Combine(dir, "CrabDesk.WinUI.exe");
            if (File.Exists(exe))
            {
                installPath = dir;
                try
                {
                    var fvi = FileVersionInfo.GetVersionInfo(exe);
                    installedVersion = fvi.ProductVersion ?? fvi.FileVersion ?? "20260901.01";
                }
                catch
                {
                    installedVersion = "20260901.01";
                }
                return true;
            }
        }

        return false;
    }
}
