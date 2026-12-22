using System.Drawing;
using System.Runtime.InteropServices;
using CrabDesk.Core;
using Forms = System.Windows.Forms;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using Media = System.Windows.Media;
using Automation = System.Windows.Automation.AutomationProperties;

namespace CrabDesk.Runtime;

/// <summary>Edits a draft range. Only Save writes the two local calendar dates.</summary>
internal sealed class TodoDatesPopup : ControlCenterPopup
{
    private const string Hint = "日期可留空，点击保存后生效。";
    private readonly CrabDeskRuntime _runtime;
    private readonly DesktopWidget _widget;
    private readonly WidgetTodoItem _task;
    private readonly IntPtr _owner;
    private readonly MonitorLayout _monitor;
    private readonly Rectangle? _button;
    private readonly WpfControls.DatePicker _start, _end;
    private readonly WpfControls.TextBlock _status;
    private readonly Media.Brush _error;
    private bool _invalidText;

    internal static TodoDatesPopup Create(CrabDeskRuntime runtime, DesktopWidget widget, WidgetTodoItem task,
        MonitorLayout monitor, WidgetTodoDateAnchor? anchor)
    {
        var appearance = anchor?.Appearance ?? ResolveAppearance(runtime, widget);
        var background = BoxBorderStyle.TryParseColor(appearance.Background, out var color) ? color : Color.FromArgb(42, 45, 50);
        var dark = IsDark(background);
        var accent = BoxBorderStyle.TryParseColor(appearance.Accent, out color) ? color : Color.FromArgb(21, 80, 200);
        return new(runtime, widget, task, monitor, anchor, appearance, background, dark, accent);
    }

    private static bool IsDark(Color color) => color.R * .299 + color.G * .587 + color.B * .114 < 150;

    private TodoDatesPopup(CrabDeskRuntime runtime, DesktopWidget widget, WidgetTodoItem task, MonitorLayout monitor,
        WidgetTodoDateAnchor? anchor, WidgetSurfaceAppearance appearance, Color background, bool dark, Color accent)
        : base("日期范围", dark, accent, monitor.DpiScale, 360, 320, TablerRuntimeIcon.CalendarDays,
            detailCard: true, animationsEnabled: runtime.State.Settings.Appearance.AnimationEnabled, background: background)
    {
        _runtime = runtime;
        _widget = widget;
        _task = task;
        _owner = anchor?.OwnerHandle ?? IntPtr.Zero;
        _monitor = monitor;
        _button = anchor?.ButtonBounds;
        _error = Brush(dark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(178, 28, 40));
        Text = "待办日期 - CrabDesk";
        _status = TextLabel(Hint);
        var fields = new WpfControls.StackPanel();
        var caption = TextLabel(task.Text);
        caption.Foreground = SecondaryInk;
        caption.TextWrapping = Wpf.TextWrapping.Wrap;
        caption.LineHeight = 18;
        caption.MaxHeight = 36;
        caption.ToolTip = task.Text;
        fields.Children.Add(caption);
        var template = (WpfControls.ControlTemplate)Wpf.Markup.XamlReader.Parse(DateFieldTemplate);
        _start = AddDate(fields, template, "开始日期", "TodoStartDate", task.StartDate);
        _end = AddDate(fields, template, "截止日期", "TodoEndDate", task.EndDate);
        Body.Children.Add(ScrollContent(fields));

        _status.Foreground = SecondaryInk;
        _status.Margin = new Wpf.Thickness(0, 0, 0, 10);
        _status.TextWrapping = Wpf.TextWrapping.Wrap;
        Automation.SetLiveSetting(_status, System.Windows.Automation.AutomationLiveSetting.Polite);
        Footer.Children.Add(_status);
        var actions = new WpfControls.Grid();
        var clear = TextButton("清除日期");
        clear.HorizontalAlignment = Wpf.HorizontalAlignment.Left;
        clear.Click += (_, _) =>
        {
            _start.SelectedDate = _end.SelectedDate = null;
            _invalidText = false;
            Status("保存后移除日期限制。");
        };
        actions.Children.Add(clear);
        var buttons = new WpfControls.StackPanel { Orientation = WpfControls.Orientation.Horizontal, HorizontalAlignment = Wpf.HorizontalAlignment.Right };
        var cancel = TextButton("取消");
        cancel.MinWidth = 72;
        cancel.Background = RowInk;
        cancel.Click += (_, _) => Dismiss();
        var save = TextButton("保存");
        save.MinWidth = 72;
        save.Margin = new Wpf.Thickness(8, 0, 0, 0);
        save.Background = AccentInk;
        ((WpfControls.TextBlock)save.Content).Foreground = IsDark(accent) ? Media.Brushes.White : Media.Brushes.Black;
        Automation.SetAutomationId(save, "SaveTodoDates");
        save.Click += (_, _) => SaveDates();
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        actions.Children.Add(buttons);
        Footer.Children.Add(actions);
        ApplyPopupMaterial(new BoxAppearance
        {
            Background = appearance.Background,
            BackgroundOpacity = appearance.Acrylic ? appearance.Opacity : 1
        }, runtime.State.Settings.Appearance, appearance.Acrylic);
        Bounds = CalculateBounds(widget.Bounds, monitor, _button, monitor.DpiScale);
    }

    private WpfControls.DatePicker AddDate(WpfControls.Panel parent, WpfControls.ControlTemplate template,
        string title, string id, DateOnly? value)
    {
        var label = TextLabel(title + "（可选）");
        label.Margin = new Wpf.Thickness(0, 12, 0, 5);
        parent.Children.Add(label);
        var field = new WpfControls.DatePicker
        {
            Language = Wpf.Markup.XmlLanguage.GetLanguage("zh-CN"),
            SelectedDate = value?.ToDateTime(TimeOnly.MinValue),
            SelectedDateFormat = WpfControls.DatePickerFormat.Short,
            FontFamily = label.FontFamily, FontSize = 13, Height = 34,
            Foreground = ForegroundInk, Background = RowInk, BorderBrush = TrackInk,
            VerticalContentAlignment = Wpf.VerticalAlignment.Center,
            Template = template
        };
        Automation.SetName(field, title);
        Automation.SetAutomationId(field, id);
        field.ApplyTemplate();
        if (field.Template.FindName("PART_Button", field) is WpfControls.Button open)
        {
            open.Content = Glyph(TablerRuntimeIcon.CalendarDays);
            Automation.SetName(open, "选择" + title);
        }
        field.SelectedDateChanged += (_, _) => { _invalidText = false; Status(Hint); };
        field.DateValidationError += (_, args) =>
        {
            args.ThrowException = false;
            _invalidText = true;
            Status(title + "无效，已恢复原值。", true);
        };
        parent.Children.Add(field);
        return field;
    }

    internal void Present()
    {
        _runtime.Changed += RuntimeChanged;
        // Layout may have been saved before Windows changed the display scale.
        // Use the actual WPF child DPI once the HWND is on its target display.
        _ = Handle;
        var scale = Media.VisualTreeHelper.GetDpi(ContentView).DpiScaleX;
        if (Math.Abs(scale - _monitor.DpiScale) > .001)
            Bounds = CalculateBounds(_widget.Bounds, _monitor, _button, scale);
        if (_owner == IntPtr.Zero)
        {
            // Taskbar-hidden forms can share a WinForms owner with the topmost
            // widget center. Detach before changing this popup's z-order.
            SetWindowLongPtr(Handle, -8, IntPtr.Zero);
            Show();
        }
        else Show(new PopupOwner(_owner));
        Activate();
        SetPopupTopmost(Handle, _owner != IntPtr.Zero);
        _start.Focus();
    }

    protected override void OnEscape()
    {
        if (_start.IsDropDownOpen) _start.IsDropDownOpen = false;
        else if (_end.IsDropDownOpen) _end.IsDropDownOpen = false;
        else Dismiss();
    }

    private void Status(string text, bool error = false)
    {
        _status.Text = text;
        _status.Foreground = error ? _error : SecondaryInk;
    }

    private void SaveDates()
    {
        if (IsClosing) return;
        if (_invalidText)
        {
            // DatePicker has reverted invalid input on focus loss. Require a
            // second explicit save before accepting the restored value.
            _invalidText = false;
            Status("请检查恢复后的日期，再点击保存。", true);
            return;
        }
        DateOnly? start = _start.SelectedDate is { } first ? DateOnly.FromDateTime(first) : null;
        DateOnly? end = _end.SelectedDate is { } last ? DateOnly.FromDateTime(last) : null;
        if (start > end) { Status("截止日期不能早于开始日期。", true); return; }
        if (StillEditing()) _runtime.SetWidgetTaskDates(_widget, _task.Id, start, end);
        Dismiss();
    }

    private bool StillEditing() => !_runtime.IsPaused && _runtime.State.Widgets.Contains(_widget) &&
        _widget.Tasks.Contains(_task) && (_owner == IntPtr.Zero ||
            _widget.Placement == WidgetPlacement.Center && _runtime.IsWidgetCenterVisible);

    private void RuntimeChanged(object? sender, EventArgs args)
    {
        if (!StillEditing()) Dismiss();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _runtime.Changed -= RuntimeChanged;
            _start.IsDropDownOpen = _end.IsDropDownOpen = false;
        }
        base.Dispose(disposing);
    }

    internal static Rectangle CalculateBounds(LayoutRect widget, MonitorLayout monitor, Rectangle? button, double scale)
    {
        var area = monitor.PixelWorkArea;
        var width = Math.Max(1, Math.Min((int)Math.Round(360 * scale), (int)area.Width - 24));
        var height = Math.Max(1, Math.Min((int)Math.Round(320 * scale), (int)area.Height - 24));
        if (button is { } anchor) return PlaceByButton(anchor, area, width, height, (int)Math.Round(8 * scale));
        var x = monitor.PixelBounds.X + (widget.X + widget.Width) * scale + 12;
        if (x + width > area.X + area.Width) x = monitor.PixelBounds.X + widget.X * scale - width - 12;
        var y = monitor.PixelBounds.Y + widget.Y * scale;
        return new((int)Math.Clamp(x, area.X, area.X + Math.Max(0, area.Width - width)),
            (int)Math.Clamp(y, area.Y, area.Y + Math.Max(0, area.Height - height)), width, height);
    }

    internal static Rectangle PlaceByButton(Rectangle button, LayoutRect area, int width, int height, int gap)
    {
        var right = area.X + area.Width;
        var bottom = area.Y + area.Height;
        var x = button.Right - width;
        var y = button.Bottom + gap;
        if (y + height > bottom)
        {
            y = button.Top - height - gap;
            if (y < area.Y)
            {
                // Leave the date button clear when the card is too tall to fit above or below it.
                if (button.Right + gap + width <= right) x = button.Right + gap;
                else if (button.Left - gap - width >= area.X) x = button.Left - gap - width;
                y = button.Top;
            }
        }
        return new((int)Math.Clamp(x, area.X, Math.Max(area.X, right - width)),
            (int)Math.Clamp(y, area.Y, Math.Max(area.Y, bottom - height)), width, height);
    }

    private static WidgetSurfaceAppearance ResolveAppearance(CrabDeskRuntime runtime, DesktopWidget widget)
    {
        var inherited = runtime.State.Boxes.FirstOrDefault()?.Appearance ?? runtime.State.Settings.DefaultBoxAppearance;
        var settings = runtime.State.Settings.Appearance;
        var inCenter = widget.Placement == WidgetPlacement.Center;
        var centerTheme = runtime.IsWidgetCenterDarkTheme ? WidgetColorTheme.Dark : WidgetColorTheme.Light;
        return WidgetAppearance.Resolve(widget, inherited, WidgetAppearance.UsesAcrylic(widget, settings.UseAcrylicBoxes, settings.WidgetAcrylic),
            widgetAcrylic: settings.WidgetAcrylic, forceSolid: inCenter, colorTheme: inCenter ? centerTheme : null);
    }

    private sealed record PopupOwner(IntPtr Handle) : Forms.IWin32Window;

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    internal static void SetPopupTopmost(IntPtr window, bool topmost) =>
        _ = SetWindowPos(window, new IntPtr(topmost ? -1 : -2), 0, 0, 0, 0, 0x0213);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    private const string DateFieldTemplate = """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DatePicker">
          <Border x:Name="Frame" CornerRadius="6" BorderThickness="1" BorderBrush="{TemplateBinding BorderBrush}"
                  Background="{TemplateBinding Background}">
            <Grid>
              <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width="34"/></Grid.ColumnDefinitions>
              <DatePickerTextBox x:Name="PART_TextBox" Foreground="{TemplateBinding Foreground}"
                                 CaretBrush="{TemplateBinding Foreground}" FocusVisualStyle="{x:Null}">
                <DatePickerTextBox.Template>
                  <ControlTemplate TargetType="DatePickerTextBox">
                    <Grid Background="Transparent">
                      <ScrollViewer x:Name="PART_ContentHost" Margin="9,0,0,0" VerticalAlignment="Center"/>
                      <TextBlock x:Name="Hint" Text="选择日期" Opacity=".65" Margin="9,0,0,0"
                                 VerticalAlignment="Center" IsHitTestVisible="False" Visibility="Collapsed"/>
                    </Grid>
                    <ControlTemplate.Triggers>
                      <Trigger Property="Text" Value=""><Setter TargetName="Hint" Property="Visibility" Value="Visible"/></Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate>
                </DatePickerTextBox.Template>
              </DatePickerTextBox>
              <Button x:Name="PART_Button" Grid.Column="1" Background="Transparent" BorderThickness="0"
                      Cursor="Hand" Focusable="False"/>
              <Popup x:Name="PART_Popup" Placement="Bottom" StaysOpen="False" AllowsTransparency="True"/>
            </Grid>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocusWithin" Value="True">
              <Setter TargetName="Frame" Property="BorderBrush" Value="{DynamicResource MixerAccent}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """;
}
