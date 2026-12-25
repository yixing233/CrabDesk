using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using CrabDesk.Core;
using Microsoft.VisualBasic.FileIO;
using Clipboard = System.Windows.Forms.Clipboard;
using DataFormats = System.Windows.Forms.DataFormats;
using DataObject = System.Windows.Forms.DataObject;
using ClipboardDataObject = System.Windows.Forms.IDataObject;

namespace CrabDesk.Native;

public sealed class FileOperationService : IFileOperationService
{
    public void Open(DesktopItemRef item)
    {
        if (item.Kind is DesktopItemKind.Folder or DesktopItemKind.Shell)
            OpenWithShell(item.ParsingName);
        else
            OpenFile(item.ParsingName);
    }

    public static void OpenFile(string path, bool selectInFolder = false)
    {
        if (selectInFolder)
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
                { UseShellExecute = true })?.Dispose();
            return;
        }
        if (UseExplorerForLaunch(path) && TryLaunchFromExplorer(path)) return;
        OpenWithShell(path);
    }

    private static void OpenWithShell(string path) =>
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    internal static bool UseExplorerForLaunch(string path)
    {
        if (!Path.IsPathFullyQualified(path)) return false;
        var extension = Path.GetExtension(path);
        return extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".url", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryLaunchFromExplorer(string path)
    {
        object? application;
        try
        {
            application = DesktopIconPositionService.GetExplorerApplication();
        }
        catch (Exception exception) when (exception is COMException or InvalidComObjectException or UnauthorizedAccessException)
        {
            // Explorer may be restarting. Use the normal ShellExecute fallback.
            return false;
        }
        if (application == null) return false;
        try
        {
            // Pass the original link, including its own arguments and working
            // directory. Never retry after dispatch: it may already have opened.
            ((dynamic)application).ShellExecute(path);
            return true;
        }
        finally
        {
            Marshal.ReleaseComObject(application);
        }
    }

    public void OpenLocation(DesktopItemRef item)
    {
        if (item.FileSystemPath is null)
        {
            Open(item);
            return;
        }

        OpenFile(item.FileSystemPath, selectInFolder: true);
    }

    public void ShowProperties(DesktopItemRef item)
    {
        var info = new ShellExecuteInfo
        {
            Size = Marshal.SizeOf<ShellExecuteInfo>(),
            Verb = "properties",
            File = item.ParsingName,
            Show = 1,
            Mask = 0x0000000C
        };
        ShellExecuteEx(ref info);
    }

    public Task<string> RenameAsync(DesktopItemRef item, string newName, CancellationToken cancellationToken = default)
    {
        if (item.FileSystemPath is null)
        {
            throw new InvalidOperationException("系统项目不能重命名。");
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            newName = newName.Trim();
            if (string.IsNullOrWhiteSpace(newName) || newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new ArgumentException("名称为空或包含无效字符。", nameof(newName));
            }
            var directory = Path.GetDirectoryName(item.FileSystemPath)!;
            var (_, extension) = item.Kind is DesktopItemKind.File or DesktopItemKind.Shortcut
                ? DesktopItemName.SplitFileName(item.FileSystemPath)
                : (string.Empty, string.Empty);
            if (!string.IsNullOrEmpty(extension) && newName.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                newName = newName[..^extension.Length];
            }
            var destination = Path.Combine(directory, newName + extension);
            if (string.Equals(item.FileSystemPath, destination, StringComparison.OrdinalIgnoreCase))
            {
                return destination;
            }
            if (File.Exists(destination) || Directory.Exists(destination))
            {
                throw new IOException($"“{Path.GetFileName(destination)}”已经存在。");
            }
            if (item.Kind == DesktopItemKind.Folder)
            {
                Directory.Move(item.FileSystemPath, destination);
            }
            else
            {
                File.Move(item.FileSystemPath, destination);
            }
            return destination;
        }, cancellationToken);
    }

    public Task<FileDeleteBatchResult> DeleteAsync(
        IEnumerable<DesktopItemRef> items,
        CancellationToken cancellationToken = default)
    {
        var paths = items
            .Where(item => item.FileSystemPath is not null)
            .Select(item => item.FileSystemPath!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return Task.Run(() =>
        {
            var results = new List<FileDeleteItemResult>(paths.Length);
            foreach (var path in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    // A locked or missing item must not abandon the rest of the
                    // selection, so each path is attempted independently and
                    // reports its own failure.
                    if (Directory.Exists(path))
                    {
                        FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    }
                    else if (File.Exists(path))
                    {
                        FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    }
                    else
                    {
                        // Already gone: a concurrent external delete removed it
                        // between the selection and this pass. Reporting it as
                        // removed keeps a stale cell from lingering on screen.
                    }
                    results.Add(new FileDeleteItemResult(path, null));
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    results.Add(new FileDeleteItemResult(path, exception.Message));
                }
            }
            return new FileDeleteBatchResult(results);
        }, cancellationToken);
    }

    public Task<FileImportBatchResult> ImportAsync(
        IEnumerable<string> sourcePaths,
        string destinationDirectory,
        bool move,
        CancellationToken cancellationToken = default)
    {
        var sources = sourcePaths.ToArray();
        return Task.Run(() =>
        {
            var results = new List<FileImportItemResult>(sources.Length);
            foreach (var source in sources)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? destination = null;
                try
                {
                    var normalizedSource = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
                    if (Directory.Exists(normalizedSource))
                    {
                        ValidateDirectoryDestination(normalizedSource, destinationDirectory);
                    }
                    Directory.CreateDirectory(destinationDirectory);
                    destination = GetUniqueDestination(destinationDirectory, Path.GetFileName(normalizedSource));
                    if (Directory.Exists(normalizedSource))
                    {
                        if (move)
                        {
                            MoveDirectory(normalizedSource, destination, cancellationToken);
                        }
                        else
                        {
                            CopyDirectory(normalizedSource, destination, cancellationToken);
                        }
                    }
                    else if (move)
                    {
                        MoveFile(normalizedSource, destination);
                    }
                    else
                    {
                        File.Copy(normalizedSource, destination);
                    }
                    results.Add(new FileImportItemResult(source, destination, null));
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    if (destination is not null)
                    {
                        RemoveIncompleteDestination(destination);
                    }
                    throw;
                }
                catch (SourceRemovalFailedException exception)
                {
                    results.Add(new FileImportItemResult(source, null, exception.Message));
                }
                catch (Exception exception)
                {
                    if (destination is not null)
                    {
                        RemoveIncompleteDestination(destination);
                    }
                    results.Add(new FileImportItemResult(source, null, exception.Message));
                }
            }
            return new FileImportBatchResult(results);
        }, cancellationToken);
    }

    public void SetClipboardFiles(IEnumerable<DesktopItemRef> items, bool move)
    {
        var paths = items
            .Select(item => item.FileSystemPath)
            .OfType<string>()
            .Where(path => File.Exists(path) || Directory.Exists(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (paths.Length == 0)
        {
            return;
        }
        Clipboard.SetDataObject(FileClipboardCodec.Create(paths, move), true);
    }

    public FileClipboardContent GetClipboardFiles() =>
        FileClipboardCodec.Read(Clipboard.GetDataObject());

    /// <summary>
    /// Reads the clipboard file list without occupying the calling thread. The
    /// data object belongs to the process that filled the clipboard, so the
    /// read waits for that process to answer; on the paste path the caller is
    /// the thread that paints the desktop and cannot afford that wait.
    /// </summary>
    public Task<FileClipboardContent> GetClipboardFilesAsync(
        CancellationToken cancellationToken = default) =>
        RunOnClipboardApartmentAsync(GetClipboardFiles, cancellationToken);

    /// <summary>
    /// Reports whether the clipboard offers files without opening it. Reading
    /// the data object marshals it out of the process that owns the clipboard
    /// and blocks for as long as that process takes to answer; the offered
    /// format list is kept by the window manager and costs a single call.
    /// </summary>
    public bool HasClipboardFiles() =>
        NativeMethods.IsClipboardFormatAvailable(NativeMethods.CfHdrop);

    public void ClearClipboardFiles()
    {
        if (HasClipboardFiles())
        {
            Clipboard.Clear();
        }
    }

    /// <summary>
    /// Clears the clipboard without occupying the calling thread. Taking
    /// ownership away from another process waits for it exactly as a read does.
    /// </summary>
    public Task ClearClipboardFilesAsync(CancellationToken cancellationToken = default) =>
        RunOnClipboardApartmentAsync<object?>(
            () =>
            {
                ClearClipboardFiles();
                return null;
            },
            cancellationToken);

    /// <summary>
    /// Runs one clipboard operation on its own short-lived apartment thread.
    /// OLE clipboard access requires a single-threaded apartment, which thread
    /// pool threads do not provide, and a thread of its own means a slow
    /// clipboard owner delays this operation alone.
    /// </summary>
    private static Task<TResult> RunOnClipboardApartmentAsync<TResult>(
        Func<TResult> operation,
        CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<TResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                completion.TrySetResult(operation());
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        })
        {
            IsBackground = true,
            Name = "CrabDesk clipboard access"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return cancellationToken.CanBeCanceled
            ? completion.Task.WaitAsync(cancellationToken)
            : completion.Task;
    }

    private static string GetUniqueDestination(string directory, string name)
    {
        var candidate = Path.Combine(directory, name);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
        {
            return candidate;
        }

        // Collisions are resolved with an "_2" style suffix so a paste or drop
        // of an existing name produces a predictable new file instead of the
        // shell's "source and destination are the same" conflict dialog.
        var (stem, extension) = DesktopItemName.SplitFileName(name);
        for (var index = 2; ; index++)
        {
            candidate = Path.Combine(directory, $"{stem}_{index}{extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    private static void RemoveIncompleteDestination(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Keep the original import error as the actionable failure. A
            // later retry will choose a new collision-free destination.
        }
    }

    private static void CopyDirectory(string source, string destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }
        foreach (var child in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(child, Path.Combine(destination, Path.GetFileName(child)), cancellationToken);
        }
    }

    private static void ValidateDirectoryDestination(string source, string destinationDirectory)
    {
        var sourcePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        var targetPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationDirectory));
        var sourcePrefix = Path.EndsInDirectorySeparator(sourcePath)
            ? sourcePath
            : sourcePath + Path.DirectorySeparatorChar;

        if (string.Equals(sourcePath, targetPath, StringComparison.OrdinalIgnoreCase) ||
            targetPath.StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("不能将文件夹复制或移动到其自身或子文件夹中。");
        }
    }

    private sealed class SourceRemovalFailedException : IOException
    {
        public SourceRemovalFailedException(string destination, Exception innerException)
            : base($"文件已复制到“{destination}”，但删除源文件失败。目标副本已保留。{innerException.Message}", innerException)
        {
        }
    }

    private static void DeleteSourceAfterCopy(Action deleteSource, string destination)
    {
        try
        {
            deleteSource();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            throw new SourceRemovalFailedException(destination, exception);
        }
    }

    private static void MoveDirectory(string source, string destination, CancellationToken cancellationToken)
    {
        if (SameVolume(source, destination))
        {
            Directory.Move(source, destination);
            return;
        }
        CopyDirectory(source, destination, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        DeleteSourceAfterCopy(() => Directory.Delete(source, true), destination);
    }

    private static void MoveFile(string source, string destination)
    {
        if (SameVolume(source, destination))
        {
            File.Move(source, destination);
            return;
        }
        File.Copy(source, destination);
        DeleteSourceAfterCopy(() => File.Delete(source), destination);
    }

    private static bool SameVolume(string first, string second) =>
        string.Equals(
            Path.GetPathRoot(Path.GetFullPath(first)),
            Path.GetPathRoot(Path.GetFullPath(second)),
            StringComparison.OrdinalIgnoreCase);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellExecuteEx(ref ShellExecuteInfo executeInfo);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellExecuteInfo
    {
        internal int Size;
        internal uint Mask;
        internal IntPtr Hwnd;
        [MarshalAs(UnmanagedType.LPWStr)] internal string Verb;
        [MarshalAs(UnmanagedType.LPWStr)] internal string File;
        [MarshalAs(UnmanagedType.LPWStr)] internal string? Parameters;
        [MarshalAs(UnmanagedType.LPWStr)] internal string? Directory;
        internal int Show;
        internal IntPtr Instance;
        internal IntPtr IdList;
        [MarshalAs(UnmanagedType.LPWStr)] internal string? Class;
        internal IntPtr ClassKey;
        internal uint HotKey;
        internal IntPtr IconOrMonitor;
        internal IntPtr Process;
    }
}

public static class FileClipboardCodec
{
    private const string PreferredDropEffect = "Preferred DropEffect";
    private const int DropEffectCopy = 1;
    private const int DropEffectMove = 2;

    public static DataObject Create(IEnumerable<string> paths, bool move)
    {
        var normalized = paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, normalized);
        WritePreferredDropEffect(data, move);
        return data;
    }

    /// <summary>
    /// Tells the shell which operation to default to for this payload. Explorer
    /// consults it for drags as well as pastes; without it a FileDrop dragged
    /// across volumes defaults to Copy even when the source advertises Move.
    /// </summary>
    public static void WritePreferredDropEffect(DataObject data, bool move)
    {
        ArgumentNullException.ThrowIfNull(data);
        var effect = BitConverter.GetBytes(move ? DropEffectMove : DropEffectCopy);
        data.SetData(PreferredDropEffect, new MemoryStream(effect, writable: false));
    }

    public static FileClipboardContent Read(ClipboardDataObject? data)
    {
        if (data?.GetDataPresent(DataFormats.FileDrop) != true ||
            data.GetData(DataFormats.FileDrop) is not string[] paths)
        {
            return new FileClipboardContent([], false);
        }
        var move = false;
        if (data.GetDataPresent(PreferredDropEffect) && data.GetData(PreferredDropEffect) is Stream stream)
        {
            try
            {
                if (stream.CanSeek)
                {
                    stream.Position = 0;
                }
                Span<byte> buffer = stackalloc byte[4];
                if (stream.Read(buffer) == buffer.Length)
                {
                    move = (BitConverter.ToInt32(buffer) & DropEffectMove) != 0;
                }
            }
            catch (IOException)
            {
            }
        }
        return new FileClipboardContent(
            paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            move);
    }
}
