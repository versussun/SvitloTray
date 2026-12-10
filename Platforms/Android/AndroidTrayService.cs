using Android.App;
using Android.Content;
using AndroidX.Core.App;
using SvitloTray.Core;
using SvitloTray.Services;

namespace SvitloTray.Droid;

/// <summary>
/// Android stand-in for the tray: the home screen widget shows the current state
/// (<see cref="PowerWidget"/>), and the warnings that are tray balloons on Windows
/// become regular Android notifications.
/// </summary>
public sealed class AndroidTrayService : ITrayService
{
    const string ChannelId = "power";

    readonly ScheduleService _svc;
    int _nextId = 1;

    public AndroidTrayService(ScheduleService svc) => _svc = svc;

#pragma warning disable CS0067 // there is no tray menu on Android
    public event Action? OpenRequested;
    public event Action? WidgetToggleRequested;
    public event Action? RefreshRequested;
    public event Action? OpenSiteRequested;
    public event Action? ExitRequested;
#pragma warning restore CS0067

    // The notification permission is asked by MainActivity: the app can also be started by the widget, without a window.
    public void Initialize() => EnsureChannel();

    /// <summary>Called on every state change and countdown tick, and after a language switch.</summary>
    public void Update(TrayState state) => PowerWidget.UpdateAll(Android.App.Application.Context, _svc);

    public void SetWidgetVisible(bool visible) { }

    public void ShowNotification(string title, string text)
    {
        var context = Android.App.Application.Context;
        EnsureChannel(); // also renames the channel after a language switch

        var builder = new NotificationCompat.Builder(context, ChannelId);
        builder.SetSmallIcon(Resource.Drawable.ic_notification);
        builder.SetColor(unchecked((int)0xFFD69614));
        builder.SetContentTitle(title);
        builder.SetContentText(text);
        builder.SetStyle(new NotificationCompat.BigTextStyle().BigText(text));
        builder.SetPriority(NotificationCompat.PriorityHigh);
        builder.SetCategory(NotificationCompat.CategoryReminder);
        builder.SetContentIntent(OpenAppIntent(context));
        builder.SetAutoCancel(true);

        try { NotificationManagerCompat.From(context)?.Notify(_nextId++, builder.Build()); }
        catch (Java.Lang.SecurityException) { /* notifications are not allowed */ }
    }

    /// <summary>Opens the app (brings the existing window to the front if there is one).</summary>
    public static PendingIntent OpenAppIntent(Context context)
    {
        var open = new Intent(context, typeof(MainActivity))
            .SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        var flags = PendingIntentFlags.UpdateCurrent;
        if (OperatingSystem.IsAndroidVersionAtLeast(23)) flags |= PendingIntentFlags.Immutable;
        return PendingIntent.GetActivity(context, 0, open, flags)!;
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
