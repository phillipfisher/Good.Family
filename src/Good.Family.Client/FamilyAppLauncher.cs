namespace Good.Family.Client;

/// <summary>Opens the Good Family app when it is installed. Nothing here is required for ordinary play.</summary>
public interface IFamilyAppLauncher
{
    /// <summary>False when the app is not installed or cannot be opened.</summary>
    Task<bool> OpenAsync();
}

internal sealed class FamilyAppLauncher : IFamilyAppLauncher
{
    public async Task<bool> OpenAsync()
    {
        try
        {
#if ANDROID
            var context = Android.App.Application.Context;
            if (context.PackageManager?.GetLaunchIntentForPackage(FamilyPlatform.AndroidPackage) is not { } intent)
            {
                return false;
            }

            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            context.StartActivity(intent);
            return await Task.FromResult(true).ConfigureAwait(false);
#else
            return await Launcher.Default.OpenAsync(new Uri($"{FamilyPlatform.UrlScheme}://open")).ConfigureAwait(false);
#endif
        }
        catch (Exception)
        {
            return false;
        }
    }
}
