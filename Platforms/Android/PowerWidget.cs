using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Views;
using Android.Widget;
using Microsoft.Extensions.DependencyInjection;
using SvitloTray.Core;
using SvitloTray.Services;

namespace SvitloTray.Droid;

/// <summary>
/// Home screen widget: the power state, when it changes and how long is left.
/// Launchers call it every 30 minutes at most, so it schedules its own updates:
/// at the next minute (for the countdown), at the next change and at midnight.
/// These alarms do not wake the phone: a sleeping phone gets the update when the screen turns on.
/// </summary>
// A fixed Java name: placed widgets are bound to it, so it must not change between versions.
[BroadcastReceiver(Name = "ua.svitlo.tray.PowerWidgetProvider", Label = "@string/widget_name", Exported = false)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
// The scheduled update times are absolute: after the clock or the time zone changes they have to be recomputed.
[IntentFilter(new[] { Intent.ActionTimeChanged, Intent.ActionTimezoneChanged })]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/power_widget_info")]
public sealed class PowerWidgetProvider : AppWidgetProvider
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is not null && intent?.Action is Intent.ActionTimeChanged or Intent.ActionTimezoneChanged)
        {
            PowerWidget.ForgetSchedule();
            var manager = AppWidgetManager.GetInstance(context);
            var ids = manager?.GetAppWidgetIds(new ComponentName(context, Java.Lang.Class.FromType(typeof(PowerWidgetProvider))));
            if (ids is { Length: > 0 }) OnUpdate(context, manager, ids);
            return;
        }
        base.OnReceive(context, intent);
    }

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null || IPlatformApplication.Current?.Services is not { } services) return;

        // If the app is not running, this starts it in the background: the cached schedule is shown
        // right away, the site is checked, and the warnings before a change keep coming.
        services.GetRequiredService<AppController>().Start();
        var svc = services.GetRequiredService<ScheduleService>();
        PowerWidget.UpdateAll(context, svc, force: true);

        // Keep the process alive while the schedule loads (a broadcast gets about 10 seconds);
        // the result reaches the widget through AndroidTrayService.Update.
        if (svc.IsRefreshing && GoAsync() is { } pending) _ = WaitForRefreshAsync(svc, pending);
    }

    static async Task WaitForRefreshAsync(ScheduleService svc, PendingResult pending)
    {
        try
        {
            for (int i = 0; i < 16 && svc.IsRefreshing; i++) await Task.Delay(500);
        }
        finally
        {
            pending.Finish();
        }
    }

    public override void OnDisabled(Context? context)
    {
        // The last widget was removed.
        if (context is not null) PowerWidget.CancelUpdates(context);
        base.OnDisabled(context);
    }
}

public static class PowerWidget
{
    static string? _lastContent;
    static long _scheduledAt;

    /// <summary>Redraw the widgets if what they show has changed, and schedule the next update.</summary>
    public static void UpdateAll(Context context, ScheduleService svc, bool force = false)
    {
        var manager = AppWidgetManager.GetInstance(context);
        var ids = manager?.GetAppWidgetIds(new ComponentName(context, Java.Lang.Class.FromType(typeof(PowerWidgetProvider))));
        if (manager is null || ids is null || ids.Length == 0) return;

        var now = TimeZones.NowKyiv();
        var alarms = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        // Without exact alarms the update can come up to 10 minutes late, so the countdown is not shown then.
        bool exact = alarms is not null && CanScheduleExact(alarms);

        // The forecast is computed here rather than taken from the service: its last tick may be up to 20 s old.
        var forecast = ScheduleCalculator.GetForecast(svc.Timeline, now);
        var (status, title, next, left) = Describe(svc, forecast, now, showLeft: exact);

        var content = $"{status}|{title}|{next}|{left}|{string.Join(',', ids)}";
        if (force || content != _lastContent)
        {
            manager.UpdateAppWidget(ids, Build(context, status, title, next, left));
            _lastContent = content;
        }

        if (alarms is not null) ScheduleNextUpdate(context, alarms, ids, forecast, now, exact, showsCountdown: left is not null);
    }

    /// <summary>The next update has to be scheduled again even if its time looks the same.</summary>
    public static void ForgetSchedule() => _scheduledAt = 0;

    public static void CancelUpdates(Context context)
    {
        var alarms = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        alarms?.Cancel(UpdateIntent(context, Array.Empty<int>()));
        _scheduledAt = 0;
        _lastContent = null;
    }

    static (PowerStatus? Status, string Title, string Next, string? Left) Describe(
        ScheduleService svc, Forecast forecast, DateTimeOffset now, bool showLeft)
    {
        if (forecast.Current is not { } current)
        {
            var reason = svc.IsRefreshing ? S.TrayLoading
                : svc.LastError ?? (svc.Snapshot is null ? S.ScheduleNotLoaded : S.NoScheduleNow);
            return (null, S.StatusUnknownTitle, reason, null);
        }

        if (forecast.Next is { } change)
        {
            return (current, Fmt.StatusTitle(current),
                $"{Fmt.ChangeVerb(change.To)} {Fmt.At(change.At, now)}",
                showLeft ? S.In(Fmt.Duration(change.At - now)) : null);
        }

        var next = forecast.KnownUntil is { } until ? S.NoChangesUntil(Fmt.Clock(until, now)) : S.NoChangesExpected;
        return (current, Fmt.StatusTitle(current), next, null);
    }

    static RemoteViews Build(Context context, PowerStatus? status, string title, string next, string? left)
    {
        var views = new RemoteViews(context.PackageName, Resource.Layout.power_widget);
        views.SetInt(Resource.Id.widget_root, "setBackgroundResource", status switch
        {
            PowerStatus.On => Resource.Drawable.widget_bg_on,
            PowerStatus.Off => Resource.Drawable.widget_bg_off,
            PowerStatus.Maybe => Resource.Drawable.widget_bg_maybe,
            _ => Resource.Drawable.widget_bg_unknown,
        });
        views.SetTextViewText(Resource.Id.widget_status, title);
        views.SetTextViewText(Resource.Id.widget_next, next);
        views.SetTextViewText(Resource.Id.widget_left, left ?? "");
        views.SetViewVisibility(Resource.Id.widget_left, left is null ? ViewStates.Gone : ViewStates.Visible);
        views.SetOnClickPendingIntent(Resource.Id.widget_root, AndroidTrayService.OpenAppIntent(context));
        return views;
    }

    static void ScheduleNextUpdate(Context context, AlarmManager alarms, int[] ids, Forecast forecast,
        DateTimeOffset now, bool exact, bool showsCountdown)
    {
        // Midnight: "tomorrow at 08:00" becomes "at 08:00".
        var at = new DateTimeOffset(now.Date.AddDays(1), now.Offset);
        if ((forecast.Next?.At ?? forecast.KnownUntil) is { } change && change < at) at = change;
        if (showsCountdown)
        {
            var nextMinute = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Offset).AddMinutes(1);
            if (nextMinute < at) at = nextMinute;
        }
        if (at <= now) at = now.AddMinutes(1);

        long ms = at.AddSeconds(1).ToUnixTimeMilliseconds();
        if (ms == _scheduledAt) return;
        _scheduledAt = ms;

        // RTC, not RTC_WAKEUP: the alarm does not wake a sleeping phone.
        var intent = UpdateIntent(context, ids);
        if (exact) alarms.SetExact(AlarmType.Rtc, ms, intent);
        else alarms.SetWindow(AlarmType.Rtc, ms, (long)TimeSpan.FromMinutes(10).TotalMilliseconds, intent);
    }

    static bool CanScheduleExact(AlarmManager alarms)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) return alarms.CanScheduleExactAlarms();
        return true;
    }

    static PendingIntent UpdateIntent(Context context, int[] ids)
    {
        var intent = new Intent(context, typeof(PowerWidgetProvider))
            .SetAction(AppWidgetManager.ActionAppwidgetUpdate)
            .PutExtra(AppWidgetManager.ExtraAppwidgetIds, ids);
        var flags = PendingIntentFlags.UpdateCurrent;
        if (OperatingSystem.IsAndroidVersionAtLeast(23)) flags |= PendingIntentFlags.Immutable;
        return PendingIntent.GetBroadcast(context, 0, intent, flags)!;
    }
}
