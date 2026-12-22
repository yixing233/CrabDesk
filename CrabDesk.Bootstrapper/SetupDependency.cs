namespace CrabDesk.Bootstrapper;

internal enum SetupDependencyKind
{
    VisualCppRuntime,
    DotNetDesktopRuntime,
    WebView2
}

internal sealed record SetupDependency(
    SetupDependencyKind Kind,
    string DisplayName,
    Uri DownloadUri,
    string Sha256,
    string FileName,
    string SilentArguments,
    Version? MinimumVersion = null,
    int RequiredMajorVersion = 0);

internal sealed record DependencyStatus(SetupDependency Dependency, bool IsInstalled);
