using System.Runtime.InteropServices.WindowsRuntime;
using CrabDesk.Native;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace CrabDesk.WinUI.Services;

/// <summary>
/// Converts locally resolved Shell icons into WinUI image sources. The shell
/// lookup and PNG encoding run off the UI thread. WinUI image construction is
/// then explicitly marshalled back to the application's dispatcher, rather
/// than relying on an ambient synchronization context during page creation.
/// </summary>
public sealed class DesktopItemIconSourceFactory
{
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ShellIconProvider _iconProvider;

    public DesktopItemIconSourceFactory(
        DispatcherQueue dispatcherQueue,
        ShellIconProvider iconProvider)
    {
        _dispatcherQueue = dispatcherQueue;
        _iconProvider = iconProvider;
    }

    public async Task<ImageSource?> LoadAsync(string parsingName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(parsingName))
        {
            return null;
        }

        var png = await Task.Run(
                () => CrabDesk.Runtime.SettingsIcons.LoadPng(_iconProvider, parsingName, cancellationToken),
                cancellationToken)
            .ConfigureAwait(false);
        if (png is null || png.Length == 0)
        {
            return null;
        }

        return await CreateImageSourceAsync(png, cancellationToken).ConfigureAwait(false);
    }

    private Task<ImageSource?> CreateImageSourceAsync(byte[] png, CancellationToken cancellationToken)
    {
        if (_dispatcherQueue.HasThreadAccess)
        {
            return CreateImageSourceCoreAsync(png, cancellationToken);
        }

        var completion = new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_dispatcherQueue.TryEnqueue(() => _ = CompleteImageSourceAsync(png, cancellationToken, completion)))
        {
            completion.TrySetException(new InvalidOperationException("WinUI dispatcher queue is unavailable."));
        }

        return completion.Task;
    }

    private static async Task CompleteImageSourceAsync(
        byte[] png,
        CancellationToken cancellationToken,
        TaskCompletionSource<ImageSource?> completion)
    {
        try
        {
            completion.TrySetResult(await CreateImageSourceCoreAsync(png, cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            completion.TrySetCanceled(cancellationToken);
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
        }
    }

    private static async Task<ImageSource?> CreateImageSourceCoreAsync(byte[] png, CancellationToken cancellationToken)
    {
        using var stream = new InMemoryRandomAccessStream();
        var output = stream.AsStreamForWrite();
        await output.WriteAsync(png, cancellationToken).ConfigureAwait(true);
        await output.FlushAsync(cancellationToken).ConfigureAwait(true);
        stream.Seek(0);
        var image = new BitmapImage();
        await image.SetSourceAsync(stream);
        return image;
    }
}
