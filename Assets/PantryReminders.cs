#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Notifications;
using UnityEngine;

internal sealed class PantryReminders : MonoBehaviour
{
    private const string StateKey = "pantry_reminders_v1";
    private const string PermissionAskedKey = "pantry_reminders_permission_asked";
    private const int FirstNotificationId = 90000;

#if UNITY_ANDROID
    private const int PlanningDays = 60;
#else
    private const int PlanningDays = 31;
#endif

    [Serializable]
    private sealed class Message
    {
        public string title;
        public string body;
    }

    [Serializable]
    private sealed class Catalog
    {
        public Message[] messages;
    }

    private PantryGameplay game;
    private PantryReminderPlan.State state;
    private Message[] messages;
    private long lastPlanMinute = -1;
    private bool ready;
    private bool paused;

    private IEnumerator Start()
    {
        game = GetComponent<PantryGameplay>();
        state = JsonUtility.FromJson<PantryReminderPlan.State>(PlayerPrefs.GetString(StateKey))
            ?? new PantryReminderPlan.State();
        var asset = Resources.Load<TextAsset>("PantryReminderMessages");
        messages = asset == null ? null : JsonUtility.FromJson<Catalog>(asset.text)?.messages;
        if (messages == null || messages.Length != PantryReminderPlan.MessageCount)
        {
            Debug.LogError("Pixel Pantry needs all 90 reminder messages.");
            yield break;
        }

        var options = NotificationCenterArgs.Default;
        options.AndroidChannelId = "pixel_pantry_reminders";
        options.AndroidChannelName = "Pixel Pantry";
        options.AndroidChannelDescription = "Pixel Pantry puzzle reminders";
        NotificationCenter.Initialize(options);
        if (!CanPostNotifications() && !PlayerPrefs.HasKey(PermissionAskedKey))
        {
            yield return NotificationCenter.RequestPermission();
            PlayerPrefs.SetInt(PermissionAskedKey, 1);
        }

        ready = true;
        RefreshPlan(DateTime.Now);

        var poll = new WaitForSecondsRealtime(1);
        while (true)
        {
            yield return poll;
            if (paused || !Application.isFocused)
                continue;

            var now = DateTime.Now;
            if (game.ReminderPlayActive)
                PantryReminderPlan.RecordPlay(state, now);
            if (lastPlanMinute != now.Ticks / TimeSpan.TicksPerMinute)
                RefreshPlan(now);
        }
    }

    private void OnApplicationPause(bool isPaused)
    {
        if (paused == isPaused)
            return;

        paused = isPaused;
        if (!ready)
            return;

        if (!paused)
            TimeZoneInfo.ClearCachedData();
        RefreshPlan(DateTime.Now);
    }

    private void OnApplicationQuit()
    {
        if (ready)
            RefreshPlan(DateTime.Now);
    }

    internal void ClearSchedule()
    {
        if (state == null)
            return;

        StopAllCoroutines();
        ready = false;
        foreach (long time in state.pending)
            NotificationCenter.CancelScheduledNotification(NotificationId(time));
    }

    private void RefreshPlan(DateTime now)
    {
        lastPlanMinute = now.Ticks / TimeSpan.TicksPerMinute;
        PantryReminderPlan.RemoveElapsed(state, now);
        var timeZone = TimeZoneInfo.Local;
        var plan = CanPostNotifications()
            ? PantryReminderPlan.Build(state, now, timeZone, PlanningDays)
            : new List<long>();
        bool zoneChanged = state.timeZone != timeZone.Id;

        // Positions in the pending queue correspond to positions in the message rotation.
        for (int i = 0; i < state.pending.Count; i++)
        {
            if (zoneChanged || i >= plan.Count || state.pending[i] != plan[i])
                NotificationCenter.CancelScheduledNotification(NotificationId(state.pending[i]));
        }

        for (int i = 0; i < plan.Count; i++)
        {
            if (!zoneChanged && i < state.pending.Count && state.pending[i] == plan[i])
                continue;

            var message = messages[(state.nextMessage + i) % messages.Length];
            var notification = new Notification
            {
                Identifier = NotificationId(plan[i]),
                Title = message.title,
                Text = message.body,
                ShowInForeground = true
            };
            NotificationCenter.ScheduleNotification(notification,
                new NotificationDateTimeSchedule(new DateTime(plan[i], DateTimeKind.Local)));
        }

        state.pending = plan;
        state.timeZone = timeZone.Id;
        PlayerPrefs.SetString(StateKey, JsonUtility.ToJson(state));
        PlayerPrefs.Save();
    }

    private static bool CanPostNotifications()
    {
#if UNITY_ANDROID
        return Unity.Notifications.Android.AndroidNotificationCenter.UserPermissionToPost
            == Unity.Notifications.Android.PermissionStatus.Allowed;
#else
        var authorization = Unity.Notifications.iOS.iOSNotificationCenter.GetNotificationSettings().AuthorizationStatus;
        return authorization == Unity.Notifications.iOS.AuthorizationStatus.Authorized ||
               authorization == Unity.Notifications.iOS.AuthorizationStatus.Provisional;
#endif
    }

    private static int NotificationId(long ticks) => FirstNotificationId + (int)(ticks / TimeSpan.TicksPerHour);
}
#endif
