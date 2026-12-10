using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using AndroidX.Core.View;

namespace SvitloTray.Droid;

// The app picks its own interface language, so a system language change (Locale) does not need
// the activity to be recreated, just like rotation. A light/dark theme switch (UiMode) does recreate it:
// the page uses the native theme's colors, which are applied only when the views are created.
[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density |
                           ConfigChanges.Locale | ConfigChanges.LayoutDirection)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        UpdateSystemBarIcons();
    }

    /// <summary>
    /// The page is drawn behind the status and navigation bars (edge-to-edge, enforced on Android 15+),
    /// so their icons must be dark on the light theme and light on the dark one.
    /// </summary>
    void UpdateSystemBarIcons()
    {
        if (Window is not { } window ||
            WindowCompat.GetInsetsController(window, window.DecorView) is not { } bars) return;

        bool night = (Resources?.Configuration?.UiMode & UiMode.NightMask) == UiMode.NightYes;
        bars.AppearanceLightStatusBars = !night;
        bars.AppearanceLightNavigationBars = !night;
    }
}
