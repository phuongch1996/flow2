using System;
using System.Collections.Generic;

internal static class PantryReminderPlan
{
    internal const int MessageCount = 90;
    private static readonly int[] DefaultHours = { 9, 12, 15, 20 };

    [Serializable]
    internal sealed class PlayDay
    {
        public long date;
        public int[] seconds = new int[24];
    }

    [Serializable]
    internal sealed class State
    {
        public List<PlayDay> playDays = new List<PlayDay>();
        public List<long> pending = new List<long>();
        public int nextMessage;
        public long lockedDate;
        public string timeZone;
    }

    internal static void RecordPlay(State state, DateTime now)
    {
        long date = now.Date.Ticks;
        var day = state.playDays.Find(entry => entry.date == date);
        if (day == null)
        {
            day = new PlayDay { date = date };
            state.playDays.Add(day);
        }
        day.seconds[now.Hour]++;
    }

    internal static void RemoveElapsed(State state, DateTime now)
    {
        int elapsed = 0;
        while (elapsed < state.pending.Count && state.pending[elapsed] <= now.Ticks)
        {
            if (state.pending[elapsed] >= now.Date.Ticks)
                state.lockedDate = now.Date.Ticks;
            elapsed++;
        }

        state.nextMessage = (state.nextMessage + elapsed) % MessageCount;
        state.pending.RemoveRange(0, elapsed);
        state.playDays.RemoveAll(day => day.date < now.Date.AddDays(-1).Ticks);
    }

    internal static List<long> Build(State state, DateTime now, TimeZoneInfo timeZone, int days)
    {
        var plan = new List<long>(days * 2);
        for (int offset = 0; offset < days; offset++)
        {
            var date = now.Date.AddDays(offset);
            // Keep the rest of today's original schedule once a slot has elapsed.
            if (offset == 0 && state.lockedDate == date.Ticks)
            {
                foreach (long time in state.pending)
                {
                    if (time >= date.Ticks && time < date.AddDays(1).Ticks)
                        plan.Add(time);
                }
                continue;
            }

            var yesterday = state.playDays.Find(day => day.date == date.AddDays(-1).Ticks);
            var hours = ChooseHours(yesterday?.seconds);
            AddFutureTime(date.AddHours(hours.First), now, timeZone, plan);
            AddFutureTime(date.AddHours(hours.Second), now, timeZone, plan);
        }
        return plan;
    }

    internal static (int First, int Second) ChooseHours(int[] playSeconds)
    {
        if (playSeconds == null)
            return (9, 20);

        var preferredHours = (int[])DefaultHours.Clone();
        var periodSeconds = new int[DefaultHours.Length];
        for (int hour = 0; hour < 24; hour++)
        {
            int period = PeriodOf(hour);
            periodSeconds[period] += playSeconds[hour];
            if (playSeconds[hour] > playSeconds[preferredHours[period]])
                preferredHours[period] = hour;
        }

        int first = MostPlayedPeriod(periodSeconds, -1);
        if (first < 0)
            return (9, 20);

        int second = MostPlayedPeriod(periodSeconds, first);
        if (second < 0)
            second = (first + 2) % DefaultHours.Length;

        int a = preferredHours[first];
        int b = preferredHours[second];
        return a < b ? (a, b) : (b, a);
    }

    private static int PeriodOf(int hour)
    {
        if (hour >= 5 && hour < 11) return 0;
        if (hour >= 11 && hour < 14) return 1;
        if (hour >= 14 && hour < 18) return 2;
        return 3;
    }

    private static int MostPlayedPeriod(int[] totals, int excluded)
    {
        int best = -1;
        for (int period = 0; period < totals.Length; period++)
        {
            if (period != excluded && totals[period] > 0 &&
                (best < 0 || totals[period] > totals[best]))
                best = period;
        }
        return best;
    }

    private static void AddFutureTime(DateTime time, DateTime now, TimeZoneInfo timeZone, List<long> plan)
    {
        time = DateTime.SpecifyKind(time, DateTimeKind.Unspecified);
        // Move a slot in the missing daylight-saving hour to the next local hour.
        while (timeZone.IsInvalidTime(time))
            time = time.AddHours(1);
        if (time > now)
            plan.Add(time.Ticks);
    }
}
