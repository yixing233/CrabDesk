using System.Diagnostics;
using System.Runtime.ExceptionServices;
using CrabDesk.Host;
using CrabDesk.Runtime;
using CrabDesk.WinUI.Tests;
using Forms = System.Windows.Forms;
using Xunit;

namespace CrabDesk.Runtime.Tests;

[CollectionDefinition("Host settings", DisableParallelization = true)]
public sealed class HostSettingsCollection { }

[Collection("Host settings")]
public sealed class HostSettingsTests
{
    private sealed class InteractiveFactAttribute : FactAttribute
    {
        public InteractiveFactAttribute()
        {
            if (!Environment.UserInteractive || !File.Exists(SettingsWindowLauncher.Executable))
                Skip = "Requires an interactive session and the Tauri executable.";
        }
    }

    [InteractiveFact]
    public void NativePumpRoutesSecondaryCommandsAndSurvivesSettingsClose()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var fixture = new SettingsWorkspaceTests();
                using var pump = new Forms.Control();
                _ = pump.Handle;
                using var context = new Forms.ApplicationContext();
                using var host = new DesktopHost(pump, context);
                var prefix = @"Local\CrabDesk.Test." + Guid.NewGuid().ToString("N") + ".";
                using var commands = new InstanceCommands(HostCommand.Activate, prefix);
                string? failedPage = null;
                using var bridge = host.ConnectSettings(fixture.Runtime, (page, _) => failedPage = page);
                var launcher = bridge.Launcher;
                commands.Listen(host.Dispatch, command => launcher.Open(command.Page));
                async Task WaitFor(Func<bool> ready)
                {
                    var timer = Stopwatch.StartNew();
                    while (!ready())
                    {
                        Assert.Null(failedPage);
                        if (timer.Elapsed.TotalSeconds > 14) throw new TimeoutException(launcher.PresentedPage);
                        await Task.Delay(20);
                    }
                }

                host.Dispatch(async () =>
                {
                    try
                    {
                        launcher.Open("general");
                        await WaitFor(() => launcher.PresentedPage == "general");
                        var handle = launcher.WindowHandle;
                        Assert.NotEqual(IntPtr.Zero, handle);
                        Assert.NotEqual(0u, fixture.Runtime.SettingsProcessId);
                        Assert.False(WidgetCenterForm.ShouldDismissForActivation(true, false, false,
                            fixture.Runtime.SettingsProcessId, (uint)Environment.ProcessId, fixture.Runtime.SettingsProcessId));
                        foreach (var page in new[] { "backup", "ai" })
                        {
                            using var secondary = new InstanceCommands(HostCommand.Settings(page), prefix);
                            await WaitFor(() => launcher.PresentedPage == page);
                            Assert.Equal(handle, launcher.WindowHandle);
                        }
                        Assert.True(PostMessage(handle, 0x0010, 0, 0));
                        await WaitFor(() => launcher.PresentedPage is null);
                        Assert.Equal(0u, fixture.Runtime.SettingsProcessId);
                        using var activation = new InstanceCommands(HostCommand.Activate, prefix);
                        await WaitFor(() => launcher.PresentedPage == "general");
                        Assert.Null(failedPage);
                    }
                    catch (Exception error) { failure = error; }
                    finally { context.ExitThread(); }
                });
                Forms.Application.Run(context);
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(80)));
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr handle, uint message, nint wParam, nint lParam);
}
