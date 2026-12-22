using Windows.Storage.Pickers;

namespace CrabDesk.Runtime;

internal static class SettingsPicker
{
    internal static async Task<string?> PickFolderAsync(IntPtr owner)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.Desktop };
        picker.FileTypeFilter.Add("*");
        if (owner == IntPtr.Zero) throw new InvalidOperationException("请先打开设置窗口。");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, owner);
        return (await picker.PickSingleFolderAsync())?.Path;
    }

    internal static async Task<string?> PickOpenFileAsync(IntPtr owner, params string[] extensions)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        if (extensions is not null && extensions.Length > 0)
        {
            foreach (var ext in extensions)
            {
                picker.FileTypeFilter.Add(NormalizeExtension(ext));
            }
        }
        else
        {
            picker.FileTypeFilter.Add("*");
        }
        Initialize(picker, owner);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    internal static async Task<string?> PickSaveFileAsync(IntPtr owner, string suggestedName, string extension)
    {
        var normalized = NormalizeExtension(extension);
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = suggestedName
        };
        picker.FileTypeChoices.Add("CrabDesk JSON", [normalized]);
        Initialize(picker, owner);
        return (await picker.PickSaveFileAsync())?.Path;
    }

    private static void Initialize(object picker, IntPtr owner)
    {
        if (owner == IntPtr.Zero)
        {
            throw new InvalidOperationException("The picker window has not been registered.");
        }
        WinRT.Interop.InitializeWithWindow.Initialize(picker, owner);
    }

    private static string NormalizeExtension(string value) =>
        value.StartsWith('.') ? value : "." + value;
}
