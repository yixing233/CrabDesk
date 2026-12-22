using Microsoft.UI.Xaml;
using CrabDesk.Runtime;

namespace CrabDesk.WinUI.Services;

public interface IFilePickerService
{
    void RegisterWindow(Window window);
    Task<string?> PickFolderAsync();
    Task<string?> PickOpenFileAsync(params string[] extensions);
    Task<string?> PickSaveFileAsync(string suggestedName, string extension);
}

public sealed class FilePickerService : IFilePickerService
{
    private IntPtr _windowHandle;

    public void RegisterWindow(Window window) =>
        _windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(window);

    public Task<string?> PickFolderAsync() => SettingsPicker.PickFolderAsync(_windowHandle);

    public Task<string?> PickOpenFileAsync(params string[] extensions) => SettingsPicker.PickOpenFileAsync(_windowHandle, extensions);

    public Task<string?> PickSaveFileAsync(string suggestedName, string extension) =>
        SettingsPicker.PickSaveFileAsync(_windowHandle, suggestedName, extension);
}
