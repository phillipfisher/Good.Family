using Android.App;
using Android.Content;
using Android.Content.PM;
using Good.Family.App.Services;

namespace Good.Family.App;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        BackupDestination.OnActivityResult(requestCode, resultCode, data);
    }

    public override void OnConfigurationChanged(Android.Content.Res.Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);

        // The activity survives a switch between light and dark, so the bar behind the status icons has to be recolored here.
        FindViewById(Resource.Id.navigationlayout_appbar)?.SetBackgroundColor(new Android.Graphics.Color(GetColor(Resource.Color.colorPrimary)));
    }
}
