using System.Drawing;
using System.Drawing.Imaging;
using CrabDesk.Native;

namespace CrabDesk.Runtime;

internal static class SettingsIcons
{
    private const int IconPixelSize = 48;

    internal static byte[]? LoadPng(ShellIconProvider provider, string parsingName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var icon = provider.GetIcon(parsingName, IconPixelSize) ??
                ShellIconProvider.GetGenericFileIcon();
            if (icon is null)
            {
                return null;
            }

            // The runtime cache owns the source bitmap and can evict it while
            // other desktop components are resolving icons. Encode a private
            // copy so the workbench never reads a disposed cache entry.
            using var copy = new Bitmap(icon);
            using var output = new MemoryStream();
            copy.Save(output, ImageFormat.Png);
            cancellationToken.ThrowIfCancellationRequested();
            return output.ToArray();
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Shell extensions can fail while Explorer is rebuilding. A
            // missing workbench icon must never interrupt classification.
            return null;
        }
    }
}
