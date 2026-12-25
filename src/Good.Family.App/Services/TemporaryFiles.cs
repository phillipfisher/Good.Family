namespace Good.Family.App.Services;

/// <summary>Removes copies that contain readable PINs or original photos as soon as they are no longer needed.</summary>
public static class TemporaryFiles
{
#if ANDROID
    // MAUI copies every picked file into this cache folder and never removes it. FileResult does not say where the copy is.
    private const string MauiCopies = "2203693cc04e0be7f4f024d5f9499e13";
#endif

    private static string ExportFolder => Path.Combine(FileSystem.Current.CacheDirectory, "backup");

    /// <summary>The folder a backup is written to before the parent chooses where to keep it.</summary>
    public static string NewExportFolder()
    {
        Delete(ExportFolder);
        return Directory.CreateDirectory(ExportFolder).FullName;
    }

    public static void ClearExports() => Delete(ExportFolder);

    /// <summary>
    /// Run at launch. iOS may still read an export after its share sheet closes, so it cannot be removed then,
    /// and versions up to 0.1.0 (1.2) left picked files behind.
    /// </summary>
    public static void ClearAll()
    {
        ClearExports();
#if ANDROID
        Delete(Path.Combine(FileSystem.Current.CacheDirectory, MauiCopies));
#endif
    }

    /// <summary>Android and iOS hand over a private copy of a picked file. Windows hands over the original, which is never touched.</summary>
    public static void Forget(FileResult picked)
    {
        ArgumentNullException.ThrowIfNull(picked);
#if ANDROID
        Delete(Path.Combine(FileSystem.Current.CacheDirectory, MauiCopies));
#elif IOS
        if (Path.IsPathRooted(picked.FullPath)
            && (IsInside(FileSystem.Current.CacheDirectory, picked.FullPath) || IsInside(Path.GetTempPath(), picked.FullPath)))
        {
            Try(() => File.Delete(picked.FullPath));
        }
#endif
    }

    private static void Delete(string folder) => Try(() =>
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
    });

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Cleaning up must not stop the app. The next launch tries again.
        }
    }

#if IOS
    private static bool IsInside(string folder, string path) =>
        Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar, StringComparison.Ordinal);
#endif
}
