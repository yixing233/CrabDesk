using System.Collections.Concurrent;
using CrabDesk.Core.SettingsProtocol;
using CrabDesk.Host;
using CrabDesk.Runtime;
using Xunit;

namespace CrabDesk.Runtime.Tests;

public sealed class HostCommandTests
{
    [Theory]
    [InlineData("--exit-existing", "Exit")]
    [InlineData("--exit", "Exit")]
    [InlineData("--organize", "Organize")]
    [InlineData("--ai-organize", "AiOrganize")]
    [InlineData("--create-box", "CreateBox")]
    [InlineData("--refresh-desktop", "RefreshDesktop")]
    [InlineData("--undo-organization", "UndoOrganization")]
    [InlineData("--reconnect", "Reconnect")]
    [InlineData("--show-widgets", "Widgets")]
    [InlineData("--show-settings diagnostics", "About")]
    [InlineData("--show-settings desktop-icons", "Desktop-icons")]
    [InlineData("--show-settings file-shelf", "File-shelf")]
    [InlineData("--show-settings unknown", "Settings")]
    [InlineData("--legacy-settings --show-settings appearance", "Appearance")]
    public void ShellCommandsKeepTheirNamedEvents(string arguments, string expected)
    {
        var command = HostCommand.Parse(arguments.Split(' '));
        Assert.Equal(expected, command.Name);
        Assert.Contains(command, HostCommand.All);
    }

    [Fact]
    public void ExplicitPagesOverrideBackgroundAndLaunchToTray()
    {
        Assert.False(HostCommand.Activate.ShowOnStartup(true, false));
        Assert.False(HostCommand.Activate.ShowOnStartup(false, true));
        Assert.True(HostCommand.Activate.ShowOnStartup(false, false));
        Assert.True(HostCommand.Parse(["--ai-organize"]).ShowOnStartup(true, true));
        foreach (var page in SettingsCommandHandler.Routes)
        {
            var command = HostCommand.Parse(["--show-settings", page]);
            Assert.Equal(page, command.Page);
            Assert.True(command.ShowOnStartup(true, true));
        }
    }

    [Fact]
    public void SecondaryActivationDuringStartupIsDeliveredOnTheOwnerThread()
    {
        var prefix = @"Local\CrabDesk.Test." + Guid.NewGuid().ToString("N") + ".";
        var owner = Environment.CurrentManagedThreadId;
        using var pending = new BlockingCollection<Action>();
        using var primary = new InstanceCommands(HostCommand.Activate, prefix);
        Assert.True(primary.Primary);
        using (var early = new InstanceCommands(HostCommand.Settings("ai"), prefix))
            Assert.False(early.Primary);
        var delivered = new List<HostCommand>();
        primary.Listen(action => pending.TryAdd(action), command =>
        {
            Assert.Equal(owner, Environment.CurrentManagedThreadId);
            delivered.Add(command);
        });
        Assert.True(pending.TryTake(out var initial, 5000));
        initial();
        Assert.Equal("ai", Assert.Single(delivered).Page);
        foreach (var command in HostCommand.All)
        {
            using var secondary = new InstanceCommands(command, prefix);
            Assert.False(secondary.Primary);
            Assert.True(pending.TryTake(out var next, 5000));
            next();
            Assert.Equal(command, delivered.Last());
        }
        primary.Dispose();
        Assert.False(Mutex.TryOpenExisting(prefix + "SingleInstance", out _));
    }

    [Fact]
    public void ProductionAssembliesDoNotReferenceTheLegacyHost()
    {
        foreach (var assembly in new[] { typeof(HostCommand).Assembly, typeof(CrabDeskRuntime).Assembly })
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference =>
                reference.Name is "CrabDesk.WinUI" or "Microsoft.WinUI" or "Microsoft.UI.Xaml");
        }
    }
}
