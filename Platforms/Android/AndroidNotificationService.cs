using Android.App;
using Android.Content;
using AndroidX.Core.App;
using Microsoft.Maui.ApplicationModel;
using SvitloTray.Core;
using SvitloTray.Services;

namespace SvitloTray.Droid;

/// <summary>
/// Android has no tray: the current state is shown by the app itself, and the warnings
/// that are tray balloons on Windows become regular Android notifications.
/// </summary>
public sealed class AndroidNotificationService : ITrayService
{
    const string ChannelId = "power";

    int _nextId = 1;

#pragma warning disable CS0067 // there is no tray menu on Android
    public event Action? OpenRequested;
    public event Action? WidgetToggleRequested;
    public event Action? RefreshRequested;
    public event Action? OpenSiteRequested;
    public event Action? ExitRequested;
#pragma warning restore CS0067

    public void Initialize()
    {
        EnsureChannel();

        // Android 13+ asks the user before an app may post notifications.
        // Deferred so the activity is fully created when the dialog is shown.
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try { await Permissions.RequestAsync<Permissions.PostNotifications>(); }
            catch (Exception) { /* no activity or no permission: the app works without notifications */ }
        });
    }

    public void Update(TrayState state) { }

    public void SetWidgetVisible(bool visible) { }

    public void ShowNotification(string title, string text)
    {
        var context = Android.App.Application.Context;
        EnsureChannel(); // also renames the channel after a language switch

        var open = new Intent(context, typeof(MainActivity))
            .SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        var flags = PendingIntentFlags.UpdateCurrent;
        if (OperatingSystem.IsAndroidVersionAtLeast(23)) flags |= PendingIntentFlags.Immutable;
        var tap = PendingIntent.GetActivity(context, 0, open, flags);

        var builder = new NotificationCompat.Builder(context, ChannelId);
        builder.SetSmallIcon(Resource.Drawable.ic_notification);
        builder.SetColor(unchecked((int)0xFFD69614));
        builder.SetContentTitle(title);
        builder.SetContentText(text);
        builder.SetStyle(new NotificationCompat.BigTextStyle().BigText(text));
        builder.SetPriority(NotificationCompat.PriorityHigh);
        builder.SetCategory(NotificationCompat.CategoryReminder);
        builder.SetContentIntent(tap);
        builder.SetAutoCancel(true);

        try { NotificationManagerCompat.From(context)?.Notify(_nextId++, builder.Build()); }
        catch (Java.Lang.SecurityException) { /* notifications are not allowed */ }
    }

    static void EnsureChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;

        var manager = (NotificationManager?)Android.App.Application.Context.GetSystemService(Context.NotificationService);
        manager?.CreateNotificationChannel(
            new NotificationChannel(ChannelId, S.NotificationChannel, NotificationImportance.High));
    }

    public void Dispose() { }
}
