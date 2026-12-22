using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using CrabDesk.Runtime;
using Forms = System.Windows.Forms;
using ElementHost = System.Windows.Forms.Integration.ElementHost;
using Button = System.Windows.Controls.Button;
using Rectangle = System.Drawing.Rectangle;
using Xunit;

namespace CrabDesk.WinUI.Tests;

[CollectionDefinition("Desktop confirmations", DisableParallelization = true)]
public sealed class DesktopConfirmationCollection { }

[Collection("Desktop confirmations")]
public sealed class DesktopConfirmWindowTests
{
    [Theory]
    [InlineData(0, 0, 120, 1005, 560, 550, 260)]
    [InlineData(-2560, -180, 144, -1610, 354, 660, 312)]
    [InlineData(0, 0, 0, 1060, 586, 440, 208)]
    public void DialogIsCentredOnTheOwnerWorkAreaAtTheOwnerDpi(int left, int top, int dpi,
        int x, int y, int width, int height)
    {
        var bounds = DesktopConfirmationDialog.CalculateBounds(new(left, top, 2560, 1380), dpi);
        Assert.Equal(new Rectangle(x, y, width, height), bounds);
    }

    [Fact]
    public void HostBuildsOnlyTheRuntimeConfirmation()
    {
        Assert.DoesNotContain(typeof(CrabDeskRuntime).Assembly.GetReferencedAssemblies(),
            reference => reference.Name is "CrabDesk.WinUI" or "Microsoft.WinUI" or "Microsoft.UI.Xaml");
    }

    [Fact]
    public void ReusedWindowResetsFocusAndContentAndCancelsOnEnterEscapeOrClose() => OnSta(() =>
    {
        using var owner = new Forms.Form { ShowInTaskbar = false };
        owner.Show();
        using var dialog = DesktopConfirmationDialog.Prewarm(false);
        var handle = dialog.Handle;
        Assert.False(dialog.Visible);
        var first = dialog.PresentAsync(owner, new(owner.Handle, "First", "Body", "Remove"));
        Pump();
        var content = Content(dialog);
        var cancel = ActionButton(content, "取消");
        Assert.True(cancel.IsKeyboardFocused);
        Assert.True(owner.Enabled);
        Assert.Equal(DesktopConfirmationDialog.CalculateBounds(Forms.Screen.FromHandle(owner.Handle).WorkingArea,
            owner.DeviceDpi), dialog.Bounds);
        Press(cancel, Key.Enter);
        Assert.False(Result(first));
        Assert.False(dialog.Visible);
        Assert.Null(dialog.Owner);

        var next = dialog.PresentAsync(owner, new(owner.Handle, "Next", "New body", "Delete"));
        Pump();
        Assert.Equal(handle, dialog.Handle);
        Assert.True(cancel.IsKeyboardFocused);
        Assert.Equal("Next", dialog.Text);
        Assert.Contains(content.Children.OfType<ScrollViewer>(), view => ((TextBlock)view.Content).Text == "New body");
        var primary = ActionButton(content, "Delete");
        primary.Focus();
        Press(primary, Key.Escape);
        Assert.False(Result(next));

        var close = dialog.PresentAsync(owner, new(owner.Handle, "Close", "Body", "OK"));
        Pump();
        dialog.Close();
        Assert.False(Result(close));
        Assert.False(dialog.IsDisposed);
        Assert.False(dialog.Visible);
        var accept = dialog.PresentAsync(owner, new(owner.Handle, "Last", "Body", "Accept"));
        Pump();
        Assert.True(cancel.IsKeyboardFocused);
        ActionButton(content, "Accept").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(Result(accept));
        Assert.False(dialog.Visible);
    });

    [Fact]
    public void ReplacementOwnerLossAndShutdownResolvePendingRequestsAsCancelled() => OnSta(() =>
    {
        using var owner = new Forms.Form { ShowInTaskbar = false };
        using var other = new Forms.Form { ShowInTaskbar = false };
        owner.Show();
        other.Show();
        var runtime = (CrabDeskRuntime)RuntimeHelpers.GetUninitializedObject(typeof(CrabDeskRuntime));
        DesktopConfirmationDialog Cached() => (DesktopConfirmationDialog)typeof(CrabDeskRuntime)
            .GetField("_desktopConfirmation", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(runtime)!;
        runtime.PrewarmDesktopConfirmation();
        using var dialog = Cached();
        var first = runtime.ConfirmDesktopAsync(owner, new(owner.Handle, "First", "", "Remove"));
        var stale = runtime.ConfirmDesktopAsync(other, new(IntPtr.Zero, "Stale", "", "Remove"));
        Assert.False(Result(stale));
        Assert.False(first.IsCompleted);
        var second = runtime.ConfirmDesktopAsync(other, new(other.Handle, "Second", "", "Delete"));
        Assert.Same(dialog, Cached());
        Assert.False(Result(first));
        Assert.False(second.IsCompleted);
        other.Dispose();
        Assert.False(Result(second));
        Assert.False(dialog.Visible);
        // WinForms disposes owned windows together with their owner. The next
        // request must recreate the cached window on the surviving surface.
        Assert.True(dialog.IsDisposed);
        typeof(CrabDeskRuntime).GetProperty(nameof(CrabDeskRuntime.IsDarkTheme))!.SetValue(runtime, true);
        var last = runtime.ConfirmDesktopAsync(owner, new(owner.Handle, "Shutdown", "", "Delete"));
        using var replacement = Cached();
        Assert.NotSame(dialog, replacement);
        Assert.True(replacement.DarkTheme);
        Assert.True(replacement.Visible);
        replacement.Dispose();
        Assert.False(Result(last));
        Assert.False(replacement.IsHandleCreated);
    });

    private static bool Result(Task<bool> task)
    {
        Assert.True(task.IsCompletedSuccessfully);
        return task.GetAwaiter().GetResult();
    }

    private static Grid Content(DesktopConfirmationDialog dialog)
    {
        var root = (Grid)((ElementHost)dialog.Controls[0]).Child;
        return root.Children.OfType<Grid>().Single();
    }

    private static Button ActionButton(Grid content, string text) =>
        content.Children.OfType<Grid>().SelectMany(grid => grid.Children.OfType<Button>())
            .Single(button => Equals(button.Content, text));

    private static void Press(Button button, Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(button), Environment.TickCount, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        button.RaiseEvent(args);
        Assert.True(args.Handled);
    }

    private static void Pump()
    {
        Forms.Application.DoEvents();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception failure) { error = failure; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
