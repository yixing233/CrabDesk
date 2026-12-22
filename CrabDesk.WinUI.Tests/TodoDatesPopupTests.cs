using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CrabDesk.Core;
using CrabDesk.Native;
using CrabDesk.Runtime;
using Xunit;
using Automation = System.Windows.Automation.AutomationProperties;
using Forms = System.Windows.Forms;

namespace CrabDesk.WinUI.Tests;

[CollectionDefinition("Todo dates", DisableParallelization = true)]
public sealed class TodoDatesCollection { }

[Collection("Todo dates")]
public sealed class TodoDatesPopupTests
{
    [Fact]
    public void SettingsEntrySavesOnlyValidDatesAndPreservesTaskIdentity() => OnSta((runtime, widget, task) =>
    {
        widget.BackgroundMaterial = WidgetBackgroundMaterial.Solid;
        widget.ColorTheme = WidgetColorTheme.Light;
        var changes = 0;
        runtime.Changed += (_, _) => changes++;
        using var popup = Open(runtime, widget, task);
        var handle = popup.Handle;
        Assert.True(DesktopInputProxy.IsEditor(handle));
        var start = DateField(popup, "TodoStartDate");
        var end = DateField(popup, "TodoEndDate");
        Assert.True(start.IsKeyboardFocusWithin);
        Assert.Equal(new DateTime(2028, 2, 29), start.SelectedDate);
        Assert.Null(end.SelectedDate);
        end.SelectedDate = new DateTime(2028, 2, 28);
        Click(popup, "保存");
        Assert.True(popup.Visible);
        Assert.Contains(Descendants<TextBlock>(popup.ContentView), t => t.Text == "截止日期不能早于开始日期。");
        Assert.Null(task.EndDate);
        Assert.Equal(0, changes);
        start.SelectedDate = null;
        Click(popup, "保存");
        Assert.Equal(1, changes);
        Assert.Null(task.StartDate);
        Assert.Equal(new DateOnly(2028, 2, 28), task.EndDate);
        Assert.True(popup.IsDisposed);
        Assert.False(DesktopInputProxy.IsEditor(handle));

        using var reopened = Open(runtime, widget, task);
        Assert.Null(DateField(reopened, "TodoStartDate").SelectedDate);
        Assert.Equal(new DateTime(2028, 2, 28), DateField(reopened, "TodoEndDate").SelectedDate);
        Click(reopened, "清除日期");
        Assert.NotNull(task.EndDate);
        Click(reopened, "取消");
        Assert.NotNull(task.EndDate);
        using var clear = Open(runtime, widget, task);
        Click(clear, "清除日期");
        Click(clear, "保存");
        Assert.False(task.HasDateRange);
        Assert.Equal(2, changes);
        Assert.Same(task, Assert.Single(widget.Tasks));
        Assert.True(task.IsCompleted);
        Assert.Equal("跨月待办", task.Text);
    });

    [Fact]
    public void InvalidTypedDateAndLosingActivationNeverCommitTheDraft() => OnSta((runtime, widget, task) =>
    {
        using var other = new Forms.Form { ShowInTaskbar = false };
        other.Show();
        using var popup = Open(runtime, widget, task);
        var start = DateField(popup, "TodoStartDate");
        var input = Assert.IsType<DatePickerTextBox>(start.Template.FindName("PART_TextBox", start));
        input.Focus();
        input.Text = "2028/2/31";
        Click(popup, "保存");
        Assert.True(popup.Visible);
        Assert.Equal(new DateOnly(2028, 2, 29), task.StartDate);
        Assert.Equal(new DateTime(2028, 2, 29), start.SelectedDate);
        DateField(popup, "TodoEndDate").SelectedDate = new DateTime(2028, 3, 5);
        other.Activate();
        Pump();
        Assert.True(popup.IsDisposed);
        Assert.Null(task.EndDate);
    });

    [Fact]
    public void EscapeClosesCalendarBeforeEditorAndDoesNotCommitDraft() => OnSta((runtime, widget, task) =>
    {
        using var popup = Open(runtime, widget, task);
        var start = DateField(popup, "TodoStartDate");
        start.SelectedDate = new DateTime(2028, 3, 1);
        var open = Assert.IsType<Button>(start.Template.FindName("PART_Button", start));
        open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump();
        var calendar = Assert.IsType<Popup>(start.Template.FindName("PART_Popup", start));
        Assert.True(start.IsDropDownOpen);
        Assert.True(calendar.IsOpen);
        Assert.True(Assert.IsType<Calendar>(calendar.Child).IsVisible);
        Escape(start);
        Assert.False(start.IsDropDownOpen);
        Assert.True(popup.Visible);
        Escape(start);
        Assert.True(popup.IsDisposed);
        Assert.Equal(new DateOnly(2028, 2, 29), task.StartDate);
    });

    [Fact]
    public void CenterOwnershipAndTopmostAreLimitedToTheCurrentRequest() => OnSta((runtime, widget, task) =>
    {
        using var owner = new Forms.Form { ShowInTaskbar = false };
        owner.Show();
        // Establish the native z-order after the test runner's first Show.
        Assert.True(SetWindowPos(owner.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013));
        Assert.True(IsTopmost(owner), "The test center did not start topmost.");
        widget.Placement = WidgetPlacement.Center;
        typeof(CrabDeskRuntime).GetField("_widgetCenterVisible", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(runtime, true);
        var anchor = new WidgetTodoDateAnchor(new(520, 155, 24, 24), runtime.Monitors[0],
            new("#FF1C1C1E", "#FF8FB6FF", null, 1, false), owner.Handle);
        using var center = Open(runtime, widget, task, anchor);
        Assert.Equal(owner.Handle, GetWindow(center.Handle, 4));
        var scale = VisualTreeHelper.GetDpi(center.ContentView).DpiScaleX;
        Assert.Equal(Math.Max(0, anchor.ButtonBounds.Right - center.Width), center.Left);
        Assert.Equal(anchor.ButtonBounds.Bottom + (int)Math.Round(8 * scale), center.Top);
        Assert.Equal(28, center.BackColor.R);
        Assert.True(IsTopmost(center));
        Assert.True(IsTopmost(owner), "Opening the owned date popup demoted the center.");
        runtime.HideWidgetCenter();
        Assert.True(center.IsDisposed);
        Assert.True(IsTopmost(owner), "Closing the owned date popup demoted the center.");
        widget.Placement = WidgetPlacement.Desktop;
        using var desktop = Open(runtime, widget, task, anchor with { OwnerHandle = IntPtr.Zero });
        Assert.False(IsTopmost(desktop));
        Assert.Equal(IntPtr.Zero, GetWindow(desktop.Handle, 4));
        Assert.True(IsTopmost(owner), "Opening the unowned desktop popup demoted the center.");
        using var replacement = Open(runtime, widget, task);
        Assert.True(desktop.IsDisposed);
        DateField(replacement, "TodoEndDate").SelectedDate = new DateTime(2028, 3, 2);
        runtime.RemoveWidgetTask(widget, task.Id);
        Assert.True(replacement.IsDisposed);
        Assert.Null(task.EndDate);
    });

    [Fact]
    public void NegativeOriginAndScaledCoordinatesRespectWorkArea()
    {
        var monitor = new MonitorLayout
        {
            Id = "left", DeviceName = "left", DpiScale = 1.5,
            Bounds = new(-1000, 0, 1000, 800), WorkArea = new(-1000, 0, 1000, 760),
            PixelBounds = new(-1500, 0, 1500, 1200), PixelWorkArea = new(-1500, 0, 1500, 1140)
        };
        var widget = new LayoutRect(750, 700, 200, 100);
        Assert.Equal(new System.Drawing.Rectangle(-927, 660, 540, 480),
            TodoDatesPopup.CalculateBounds(widget, monitor, null, monitor.DpiScale));
        Assert.Equal(new System.Drawing.Rectangle(-1500, 136, 540, 480),
            TodoDatesPopup.CalculateBounds(widget, monitor, new(-1450, 100, 24, 24), monitor.DpiScale));
        Assert.DoesNotContain(typeof(CrabDeskRuntime).Assembly.GetReferencedAssemblies(),
            reference => reference.Name is "CrabDesk.WinUI" or "Microsoft.WinUI" or "Microsoft.UI.Xaml");
    }

    private static TodoDatesPopup Open(CrabDeskRuntime runtime, DesktopWidget widget, WidgetTodoItem task,
        WidgetTodoDateAnchor? anchor = null)
    {
        if (anchor is null)
        {
            var workspace = new SettingsWorkspace(runtime, () => throw new NotSupportedException());
            var command = workspace.HandleAsync(new()
            {
                Method = "widgets.update",
                Params = JsonSerializer.SerializeToElement(new { id = widget.Id, patch = new { task = new { dates = new { id = task.Id } } } })
            });
            Assert.True(command.IsCompletedSuccessfully);
            Assert.Null(command.GetAwaiter().GetResult().Error);
        }
        else runtime.EditWidgetTaskDates(widget, task.Id, anchor);
        Pump();
        var popup = Assert.Single(Forms.Application.OpenForms.OfType<TodoDatesPopup>());
        Assert.True(popup.Visible);
        Assert.InRange(popup.ContentView.ActualWidth, 359, 361);
        Assert.InRange(popup.ContentView.ActualHeight, 319, 321);
        var end = DateField(popup, "TodoEndDate");
        var bottom = end.TranslatePoint(new Point(0, end.ActualHeight), popup.ContentView).Y;
        var save = Descendants<Button>(popup.ContentView).Single(b => Automation.GetAutomationId(b) == "SaveTodoDates");
        Assert.True(bottom < save.TranslatePoint(new Point(), popup.ContentView).Y);
        Assert.True(end.IsVisible);
        return popup;
    }

    private static DatePicker DateField(TodoDatesPopup popup, string id) =>
        Descendants<DatePicker>(popup.ContentView).Single(control => Automation.GetAutomationId(control) == id);

    private static void Click(TodoDatesPopup popup, string name)
    {
        var button = Descendants<Button>(popup.ContentView).Single(control => Automation.GetName(control) == name);
        button.Focus();
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump();
    }

    private static void Escape(DatePicker field)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(field), Environment.TickCount, Key.Escape)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        field.RaiseEvent(args);
        Assert.True(args.Handled);
        Pump();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var item in Descendants<T>(child)) yield return item;
        }
    }

    private static void Pump()
    {
        Forms.Application.DoEvents();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void OnSta(Action<CrabDeskRuntime, DesktopWidget, WidgetTodoItem> action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            using var fixture = new WidgetCenterRuntimeTests.Fixture();
            var runtime = fixture.Runtime;
            try
            {
                runtime.State.Settings.Appearance.AnimationEnabled = false;
                runtime.WidgetTodoDatesRequested += runtime.ShowTodoDates;
                var task = new WidgetTodoItem { Text = "跨月待办", StartDate = new(2028, 2, 29), IsCompleted = true };
                var widget = new DesktopWidget { Kind = DesktopWidgetKind.Todo, Tasks = [task], Bounds = new(50, 100, 200, 200) };
                runtime.State.Widgets.Add(widget);
                action(runtime, widget, task);
            }
            catch (Exception failure) { error = failure; }
            finally
            {
                runtime.DismissDesktopWidgetInput();
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    private static bool IsTopmost(Forms.Form form) => (GetWindowLongPtr(form.Handle, -20).ToInt64() & 8) != 0;

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
}
