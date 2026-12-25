using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using CrabDesk.Core;
using CrabDesk.Native;
using CrabDesk.Runtime;
using Forms = System.Windows.Forms;
using Fixture = CrabDesk.WinUI.Tests.FileShelfRuntimeTests.Fixture;
using Xunit;

namespace CrabDesk.WinUI.Tests;

[CollectionDefinition("Floating shelves", DisableParallelization = true)]
public sealed class FloatingShelvesCollection { }

[Collection("Floating shelves")]
public sealed class FileShelfWindowTests
{
    [Fact]
    public void HostCoalescesChangesAndDistinguishesUserCloseReplacementAndShutdown() => OnSta(f =>
    {
        var queue = new Queue<Action>();
        using var shelves = new FloatingFileShelves(f.Runtime, queue.Enqueue);
        Assert.Empty(shelves.Windows);
        f.Runtime.SetFileShelfFloating(f.Widget, true, true);
        f.Runtime.SetFileShelfFloating(f.Widget, true, false);
        Assert.Single(queue);
        queue.Dequeue()();
        var window = Assert.Single(shelves.Windows);
        Assert.True(window.View.Pin.IsChecked);
        window.Close();
        Assert.False(f.Widget.FileShelfFloating.Enabled);
        Assert.Empty(shelves.Windows);

        f.Runtime.SetFileShelfFloating(f.Widget, true, true);
        queue.Dequeue()();
        var reopened = Assert.Single(shelves.Windows);
        var replacement = new DesktopWidget { Id = f.Widget.Id, Kind = DesktopWidgetKind.FileShelf };
        f.Runtime.State.Widgets.Clear();
        f.Runtime.State.Widgets.Add(replacement);
        f.Runtime.SetFileShelfFloating(replacement, true, false);
        queue.Dequeue()();
        Assert.True(reopened.IsDisposed);
        var last = Assert.Single(shelves.Windows);
        Assert.Same(replacement, last.Widget);
        f.Runtime.SetFileShelfFloating(replacement, true, true);
        shelves.Dispose();
        queue.Dequeue()();
        Assert.True(last.IsDisposed);
        Assert.True(replacement.FileShelfFloating.Enabled);
        Assert.Empty(shelves.Windows);
    });

    [Fact]
    public void DockedShelfRestoresDipsAndCollapsesWithoutResizingTheFileList() => OnSta(f =>
    {
        var area = Forms.Screen.PrimaryScreen!.WorkingArea;
        var scale = 1.5;
        typeof(MonitorLayout).GetProperty(nameof(MonitorLayout.PixelWorkArea))!.SetValue(f.Monitor,
            new LayoutRect(area.X, area.Y, area.Width, area.Height));
        typeof(MonitorLayout).GetProperty(nameof(MonitorLayout.DpiScale))!.SetValue(f.Monitor, scale);
        f.Widget.FileShelfFloating.Bounds = new(18, 20, 300, 240);
        f.Widget.FileShelfFloating.DockEdge = FileShelfDockEdge.Left;
        using var window = Show(f);
        Assert.Equal(area.Left, window.Left);
        Assert.Equal(area.Top + 30, window.Top);
        Assert.Equal(450, window.Width);
        Assert.Equal(360, window.Height);
        var full = window.Bounds;
        var panelWidth = window.View.Panel.Width;
        Assert.True(window.TopMost);
        Assert.False(window.ShowInTaskbar);
        Assert.Equal(Visibility.Visible, window.View.Empty.Visibility);
        Assert.NotNull(window.View.Resources["ShelfIcon"]);
        Assert.Equal(Visibility.Collapsed, window.View.TabIndicator.Visibility);
        Assert.Same(window.View.Add, FocusManager.GetFocusedElement(window.View));
        FocusManager.SetFocusedElement(window.View, window.View.Copy);
        Press(window.View, Key.Escape);
        Assert.True(window.IsCollapsed);
        Assert.Same(window.View.Tab, FocusManager.GetFocusedElement(window.View));
        Assert.Equal(Visibility.Visible, window.View.Tab.Visibility);
        Assert.Equal(full, window.Bounds);
        Assert.Equal(panelWidth, window.View.Panel.Width);
        var now = Stopwatch.GetTimestamp();
        window.UpdateHover(area.Right, area.Bottom, now);
        window.UpdateHover(area.Right, area.Bottom, now + 3 * Stopwatch.Frequency);
        Assert.True(window.View.TabIcon.RenderTransform.Value.OffsetX > 0);
        window.UpdateHover(area.Left + 1, full.Top + full.Height / 2, now + 4 * Stopwatch.Frequency);
        window.UpdateHover(area.Left + 1, full.Top + full.Height / 2, now + 5 * Stopwatch.Frequency);
        Assert.False(window.IsCollapsed);
        Assert.Same(window.View.Copy, FocusManager.GetFocusedElement(window.View));
        Assert.Equal(full, window.Bounds);
        window.UpdateHover(area.Right, area.Bottom, now + 6 * Stopwatch.Frequency);
        window.UpdateHover(area.Right, area.Bottom, now + 7 * Stopwatch.Frequency);
        Assert.True(window.IsCollapsed);
        f.Runtime.SetFileShelfFloating(f.Widget, true, false);
        window.RefreshShelf();
        Assert.False(window.IsCollapsed);
        window.Collapse();
        Assert.False(window.IsCollapsed);
        f.Runtime.ResetFileShelfFloatingPosition(f.Widget);
        window.RefreshShelf();
        Assert.Equal(570, window.Width);
        Assert.Null(f.Widget.FileShelfFloating.Bounds);
    });

    [Fact]
    public void NativeDropExpandsTabRejectsSelfBusyAndMoveAndDefersImport() => OnSta(f =>
    {
        var file = f.Write("transfer.txt", "original");
        f.Widget.FileShelfFloating.DockEdge = FileShelfDockEdge.Right;
        using var window = Show(f);
        window.Collapse();
        var target = window.DropTarget;
        var own = WidgetSurfaceController.CreateFileShelfDragData(f.Widget.Id, [file]);
        var external = new Forms.DataObject(Forms.DataFormats.FileDrop, new[] { file });
        uint effect = 1;
        target.DragEnter(own, 0, default, ref effect);
        Assert.Equal(0u, effect);
        effect = 2;
        target.DragEnter(external, 0, default, ref effect);
        Assert.Equal(0u, effect);
        f.Widget.FileShelfBusy = true;
        effect = 3;
        target.DragEnter(external, 0, default, ref effect);
        Assert.Equal(0u, effect);
        Assert.True(window.IsCollapsed);
        f.Widget.FileShelfBusy = false;
        effect = 3;
        target.DragEnter(external, 0, default, ref effect);
        Assert.Equal(1u, effect);
        Assert.False(window.IsCollapsed);
        Assert.Equal(Visibility.Visible, window.View.DropHint.Visibility);
        Assert.Contains("引用", window.View.DropText.Text);
        target.DragLeave();
        Assert.Equal(Visibility.Collapsed, window.View.DropHint.Visibility);
        target.DragEnter(external, 0, default, ref effect);
        target.Drop(external, 0, default, ref effect);
        Assert.Equal(1u, effect);
        Assert.Empty(f.Widget.FileShelfItems);
        WaitUntil(() => !f.Widget.FileShelfBusy && f.Widget.FileShelfItems.Count == 1);
        Assert.Equal(file, f.Runtime.GetFileShelfPath(f.Widget, Assert.Single(f.Widget.FileShelfItems)));
        window.Close();
        effect = 1;
        target.DragEnter(external, 0, default, ref effect);
        Assert.Equal(0u, effect);
    });

    [Fact]
    public void MultiSelectionUsesEffectivePathsAndDeleteRequiresConfirmation() => OnSta(f =>
    {
        var file = f.Write("document.txt", "original");
        f.Runtime.SetFileShelfFloating(f.Widget, true, false);
        var dispatcher = Dispatcher.CurrentDispatcher;
        using var shelves = new FloatingFileShelves(f.Runtime, action => dispatcher.BeginInvoke(action));
        var window = Assert.Single(shelves.Windows);
        void Import()
        {
            var external = new Forms.DataObject(Forms.DataFormats.FileDrop, new[] { file });
            uint effect = 1;
            var count = window.View.Files.Items.Count;
            window.DropTarget.DragEnter(external, 0, default, ref effect);
            window.DropTarget.Drop(external, 0, default, ref effect);
            Assert.Equal(1u, effect);
            WaitUntil(() => window.View.Files.Items.Count == count + 1 && !f.Widget.FileShelfBusy);
        }
        Import();
        window.View.Copy.IsChecked = true;
        Assert.Equal(WidgetFileShelfMode.Copy, f.Widget.FileShelfMode);
        Import();
        var copy = f.Runtime.GetFileShelfPath(f.Widget, f.Widget.FileShelfItems.Single(i => i.Mode == WidgetFileShelfMode.Copy));
        Assert.NotEqual(file, copy);
        Assert.Equal("original", File.ReadAllText(copy));
        window.View.Files.SelectAll();
        var data = Assert.IsType<Forms.DataObject>(window.SelectedDragData());
        Assert.Equal(f.Widget.Id.ToString("D"), data.GetData(WidgetSurfaceController.FileShelfDragFormat));
        Assert.Equal(new[] { file, copy }, data.GetFileDropList().Cast<string>());
        var confirmed = false;
        DesktopConfirmationRequest? request = null;
        f.Runtime.DesktopConfirmationHandler = value => { request = value; return Task.FromResult(confirmed); };
        Press(window.View.Files, Key.Delete);
        Assert.Equal(window.Handle, request?.OwnerHandle);
        Assert.Contains("1 份副本", request!.Message);
        Assert.Equal(2, f.Widget.FileShelfItems.Count);
        Assert.Equal(Visibility.Visible, window.View.TabIndicator.Visibility);
        Assert.True(File.Exists(copy));
        confirmed = true;
        Press(window.View.Files, Key.Delete);
        WaitUntil(() => !f.Widget.FileShelfBusy && window.View.Files.Items.Count == 0);
        Assert.False(File.Exists(copy));
        Assert.Equal(Visibility.Collapsed, window.View.TabIndicator.Visibility);
        Assert.Equal("original", File.ReadAllText(file));
        Assert.Equal(Visibility.Visible, window.View.Empty.Visibility);
    });

    private static FileShelfWindow Show(Fixture fixture)
    {
        fixture.Widget.FileShelfFloating.Enabled = true;
        var window = new FileShelfWindow(fixture.Runtime, fixture.Widget);
        try { window.Present(); Pump(); return window; }
        catch { window.Dispose(); throw; }
    }

    private static void Press(FrameworkElement view, Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(view), Environment.TickCount, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        view.RaiseEvent(args);
        Assert.True(args.Handled);
    }

    private static void WaitUntil(Func<bool> done)
    {
        var started = Stopwatch.StartNew();
        while (!done() && started.Elapsed < TimeSpan.FromSeconds(5))
        {
            Pump();
            Thread.Sleep(5);
        }
        Assert.True(done());
    }

    private static void Pump()
    {
        Forms.Application.DoEvents();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void OnSta(Action<Fixture> test)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var fixture = new Fixture();
                typeof(CrabDeskRuntime).GetField("_iconProvider", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .SetValue(fixture.Runtime, new ShellIconProvider());
                fixture.Runtime.State.Settings.Appearance.AnimationEnabled = false;
                test(fixture);
            }
            catch (Exception failure) { error = failure; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
