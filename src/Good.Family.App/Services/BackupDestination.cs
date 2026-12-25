namespace Good.Family.App.Services;

/// <summary>Lets a parent choose where the backup file goes. No location is chosen for them.</summary>
public static class BackupDestination
{
#if ANDROID
    private const int RequestCode = 7301;
    private static TaskCompletionSource<Android.Net.Uri?>? _pending;

    public static async Task<bool> SaveAsync(string path, CancellationToken cancellationToken = default)
    {
        var intent = new Android.Content.Intent(Android.Content.Intent.ActionCreateDocument)
            .AddCategory(Android.Content.Intent.CategoryOpenable)!
            .SetType("application/octet-stream")!
            .PutExtra(Android.Content.Intent.ExtraTitle, Path.GetFileName(path));
        _pending?.TrySetResult(null);
        _pending = new TaskCompletionSource<Android.Net.Uri?>();
        Platform.CurrentActivity!.StartActivityForResult(intent, RequestCode);
        if (await _pending.Task is not { } uri)
        {
            return false;
        }

        await using var source = File.OpenRead(path);
        await using var target = Android.App.Application.Context.ContentResolver!.OpenOutputStream(uri, "wt")
            ?? throw new IOException("The chosen location could not be opened.");
        await source.CopyToAsync(target, cancellationToken);
        return true;
    }

    internal static void OnActivityResult(int requestCode, Android.App.Result result, Android.Content.Intent? data)
    {
        if (requestCode == RequestCode)
        {
            _pending?.TrySetResult(result == Android.App.Result.Ok ? data?.Data : null);
        }
    }
#elif WINDOWS
    public static async Task<bool> SaveAsync(string path, CancellationToken cancellationToken = default)
    {
        var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = Path.GetFileNameWithoutExtension(path) };
        picker.FileTypeChoices.Add(AppResources.BackupFileType, [Good.Family.Core.BackupFile.Extension]);
        var window = (Microsoft.UI.Xaml.Window)Application.Current!.Windows[0].Handler!.PlatformView!;
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
        if (await picker.PickSaveFileAsync() is not { } file)
        {
            return false;
        }

        await using var source = File.OpenRead(path);
        await using var target = await file.OpenStreamForWriteAsync();
        target.SetLength(0);
        await source.CopyToAsync(target, cancellationToken);
        return true;
    }
#else
    public static async Task<bool> SaveAsync(string path, CancellationToken cancellationToken = default)
    {
        // The iOS share sheet includes Save to Files. It does not report whether the parent completed it.
        cancellationToken.ThrowIfCancellationRequested();
        await Share.Default.RequestAsync(new ShareFileRequest(AppResources.BackupFileType, new ShareFile(path)));
        return true;
    }
#endif
}
