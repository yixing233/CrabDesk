using System.ComponentModel;
using System.Diagnostics;
using CrabDesk.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace CrabDesk.Runtime;

internal sealed partial class FileShelfWindow
{
    private Point? _filePress;
    private FileShelfRow? _deferredSelection;

    private void SyncRows()
    {
        var items = Widget.FileShelfItems;
        // Most runtime notifications leave the list untouched. Only reconcile when its order or identity changes.
        if (items.Count == _rows.Count && _rows.Select(row => row.Item).SequenceEqual(items, ReferenceEqualityComparer.Instance))
        {
            foreach (var entry in _rows) RefreshRow(entry);
            return;
        }
        var ids = items.Select(item => item.Id).ToHashSet();
        for (var index = _rows.Count - 1; index >= 0; index--)
            if (!ids.Contains(_rows[index].Item.Id)) _rows.RemoveAt(index);
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var row = _rows.FirstOrDefault(entry => entry.Item.Id == item.Id);
            if (row is not null && !ReferenceEquals(row.Item, item))
            {
                _rows.Remove(row);
                row = null;
            }
            if (row is null)
            {
                row = new FileShelfRow(item); _rows.Insert(index, row);
                _ = LoadIconAsync(row, _lifetime.Token);
            }
            else
            {
                var oldIndex = _rows.IndexOf(row); if (oldIndex != index) _rows.Move(oldIndex, index);
                RefreshRow(row);
            }
        }
    }

    private void RefreshRow(FileShelfRow row)
    {
        if (row.WasMissing && row.Item.IsAvailable != false) _ = LoadIconAsync(row, _lifetime.Token);
        row.Refresh();
    }

    private async Task LoadIconAsync(FileShelfRow row, CancellationToken cancellation)
    {
        try
        {
            var path = _runtime.GetFileShelfPath(Widget, row.Item);
            if (row.Item.IsAvailable == false) return;
            await _iconGate.WaitAsync(cancellation);
            try
            {
                var icon = await Task.Run(() =>
                {
                    var cached = _runtime.IconProvider.GetIcon(path, 48);
                    if (cached is null) return null;
                    using var copy = new System.Drawing.Bitmap(cached);
                    using var stream = new MemoryStream();
                    copy.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                    stream.Position = 0;
                    var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    frame.Freeze();
                    return frame;
                }, cancellation);
                if (!_closed && !cancellation.IsCancellationRequested && _rows.Contains(row)) row.Icon = icon;
            }
            finally { _iconGate.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* The local file glyph remains available when Shell cannot provide an icon. */ }
    }

    private static FileShelfRow? RowAt(object source)
    {
        for (var element = source as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
            if (element is FrameworkElement { DataContext: FileShelfRow row }) return row;
        return null;
    }

    private async Task PickFilesAsync()
    {
        if (Widget.FileShelfBusy || _interactionDepth > 0) return;
        _interactionDepth++;
        try
        {
            await _runtime.PickFileShelfFilesAsync(Widget, this);
        }
        catch (Exception exception) { Report("无法添加文件：" + exception.Message); }
        finally { _interactionDepth--; _outsideSince = 0; }
    }

    private async Task OpenAsync(WidgetFileShelfItem item, bool folder)
    {
        _interactionDepth++;
        try
        {
            var path = _runtime.GetFileShelfPath(Widget, item);
            if (!await Task.Run(() => File.Exists(path)))
            {
                item.IsAvailable = false; Report("文件不存在或无法访问"); _runtime.WidgetChanged(Widget); return;
            }
            await Task.Run(() => Process.Start(folder
                ? new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }
                : new ProcessStartInfo(path) { UseShellExecute = true }));
        }
        catch (Exception exception) { Report("无法打开文件：" + exception.Message); }
        finally { _interactionDepth--; _outsideSince = 0; }
    }

    private void AttachFileActions()
    {
        var menu = new ContextMenu();
        MenuItem Add(string title, Action action)
        {
            var entry = new MenuItem { Header = title };
            entry.Click += (_, _) => action();
            menu.Items.Add(entry);
            return entry;
        }
        FileShelfRow? target = null;
        Add("打开文件", () => { if (target is not null) _ = OpenAsync(target.Item, false); });
        Add("打开所在目录", () => { if (target is not null) _ = OpenAsync(target.Item, true); });
        Add("复制选中文件路径", CopyPaths);
        menu.Items.Add(new Separator());
        var remove = Add("移除选中条目…", () => _ = RemoveSelectedAsync());
        menu.Opened += (_, _) => _menuOpen = true;
        menu.Closed += (_, _) => { _menuOpen = false; _outsideSince = 0; };
        View.Files.ContextMenu = menu;
        View.Files.ContextMenuOpening += (_, args) =>
        {
            target = args.CursorLeft < 0 ? View.Files.SelectedItem as FileShelfRow : RowAt(args.OriginalSource);
            if (target is null) { args.Handled = true; return; }
            if (!View.Files.SelectedItems.Contains(target)) View.Files.SelectedItem = target;
            remove.IsEnabled = !Widget.FileShelfBusy;
        };
        View.Files.PreviewMouseLeftButtonDown += (_, args) =>
        {
            _filePress = null;
            _deferredSelection = null;
            if (RowAt(args.OriginalSource) is not { } row) return;
            if (args.ClickCount == 2)
            {
                args.Handled = true;
                _ = OpenAsync(row.Item, false);
                return;
            }
            _filePress = args.GetPosition(View.Files);
            // Preserve an extended selection until mouse-up distinguishes a click from a drag.
            if (Keyboard.Modifiers == System.Windows.Input.ModifierKeys.None && View.Files.SelectedItems.Count > 1 && View.Files.SelectedItems.Contains(row))
            {
                _deferredSelection = row;
                args.Handled = true;
                View.Files.CaptureMouse();
            }
        };
        View.Files.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (_deferredSelection is { } row)
            {
                View.Files.SelectedItems.Clear();
                View.Files.SelectedItem = row;
            }
            EndFilePress();
        };
        View.Files.PreviewMouseMove += (_, args) =>
        {
            if (_filePress is not { } start || _outgoingDrag) return;
            if (args.LeftButton != MouseButtonState.Pressed) { EndFilePress(); return; }
            var delta = args.GetPosition(View.Files) - start;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            EndFilePress();
            if (SelectedDragData() is not { } data) return;
            args.Handled = true;
            _outgoingDrag = true;
            try { DoDragDrop(data, Forms.DragDropEffects.Copy); }
            catch (Exception error) { Report("无法拖出文件：" + error.Message); }
            finally { _outgoingDrag = false; _outsideSince = 0; }
        };
    }

    private void EndFilePress()
    {
        _filePress = null;
        _deferredSelection = null;
        if (View.Files.IsMouseCaptured) View.Files.ReleaseMouseCapture();
    }

    internal Forms.DataObject? SelectedDragData()
    {
        if (_closed || Widget.FileShelfBusy) return null;
        var selected = View.Files.SelectedItems.Cast<FileShelfRow>().Select(row => row.Item.Id);
        var paths = CrabDeskRuntime.FileShelfPaths(Widget, selected, item => _runtime.GetFileShelfPath(Widget, item));
        return paths.Length == 0 ? null : WidgetSurfaceController.CreateFileShelfDragData(Widget.Id, paths);
    }

    private void CopyPaths()
    {
        try
        {
            var paths = View.Files.SelectedItems.Cast<FileShelfRow>().Select(row => _runtime.GetFileShelfPath(Widget, row.Item));
            Clipboard.SetText(string.Join(Environment.NewLine, paths));
        }
        catch (Exception exception) { Report("无法复制路径：" + exception.Message); }
    }

    private async Task RemoveSelectedAsync()
    {
        if (Widget.FileShelfBusy || _interactionDepth > 0 || View.Files.SelectedItems.Count == 0) return;
        var items = View.Files.SelectedItems.Cast<FileShelfRow>().Select(row => row.Item).ToArray();
        var copies = items.Count(item => item.Mode == WidgetFileShelfMode.Copy);
        _interactionDepth++;
        try
        {
            var message = $"将移除 {items.Length} 个文件条目。" + (copies > 0 ? $"同时清理中转站管理的 {copies} 份副本。" : "") + "原文件保留。";
            if (await _runtime.ConfirmDesktopAsync(this, new(Handle, "移除中转站文件？", message, "移除")) && !_closed)
                await _runtime.RemoveFileShelfItemsAsync(Widget, items.Select(item => item.Id).ToArray());
        }
        catch (Exception exception) { Report("无法移除文件：" + exception.Message); }
        finally { _interactionDepth--; _outsideSince = 0; }
    }

    private void NativeDropHover(bool accepted)
    {
        if (_closed) return;
        _incomingDrag = accepted; _outsideSince = 0;
        View.DropHint.Visibility = accepted ? Visibility.Visible : Visibility.Collapsed;
        if (!accepted) return;
        Expand();
        View.DropText.Text = Widget.FileShelfMode == WidgetFileShelfMode.Copy ? "松开以复制到中转站" : "松开以引用原文件";
    }

    private void NativeDropFiles(string[] paths)
    {
        if (_closed) return;
        _interactionDepth++;
        // Let OLE return to the source first, including desktop sources on this UI thread.
        View.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (!_closed) await _runtime.AddFileShelfFilesAsync(Widget, paths);
            }
            catch (Exception exception) { Report("无法接收文件：" + exception.Message); }
            finally
            {
                _interactionDepth--; _incomingDrag = false; _outsideSince = 0;
                if (!_closed) View.DropHint.Visibility = Visibility.Collapsed;
            }
        });
    }
}

internal sealed class FileShelfRow(WidgetFileShelfItem item) : INotifyPropertyChanged
{
    public WidgetFileShelfItem Item { get; } = item;
    public string Name { get; private set; } = item.Name;
    public string Detail { get; private set; } = WidgetFileShelfPresentation.ItemDetail(item);
    public double Opacity => Item.IsAvailable == false ? .55 : 1;
    private ImageSource? _icon;
    public ImageSource? Icon { get => _icon; set { _icon = value; Changed(nameof(Icon)); Changed(nameof(FallbackVisibility)); } }
    public Visibility FallbackVisibility => Icon is null ? Visibility.Visible : Visibility.Collapsed;
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string property) => PropertyChanged?.Invoke(this, new(property));
    public bool WasMissing { get; private set; } = item.IsAvailable == false;
    public void Refresh()
    {
        if (Name != Item.Name) { Name = Item.Name; Changed(nameof(Name)); }
        var detail = WidgetFileShelfPresentation.ItemDetail(Item);
        if (Detail != detail) { Detail = detail; Changed(nameof(Detail)); }
        if (WasMissing == (Item.IsAvailable == false)) return;
        WasMissing = Item.IsAvailable == false;
        Changed(nameof(Opacity));
    }
}
