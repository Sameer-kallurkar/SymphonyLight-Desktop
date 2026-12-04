using System;

namespace SymphonyLight.App
{
    /// <summary>One schedule as reported by the light.</summary>
    public readonly record struct TimerSchedule(bool IsOn, bool Enabled, int WeekMask, int Hour, int Minute);

    /// <summary>
    /// Parses the light's reply to a timer query.
    /// Frame: BC 0D 06 01 &lt;onOff&gt; &lt;enabled&gt; &lt;weekMask&gt; &lt;hour&gt; &lt;min&gt; 55
    /// where onOff = 1 means the turn-on schedule and 0 the turn-off schedule.
    /// </summary>
    public static class TimerReply
    {
        public static bool TryParse(byte[]? data, out TimerSchedule schedule)
        {
            schedule = default;

            if (data == null || data.Length < 10) return false;
            if (data[0] != Cmd.Start || data[1] != Cmd.SetTimer) return false;
            if (data[2] != 0x06 || data[9] != Cmd.End) return false;
            if (data[3] != 0x01 || data[4] > 1 || data[5] > 1) return false;

            int hour = data[7];
            int minute = data[8];
            if (hour > 23 || minute > 59) return false;

            schedule = new TimerSchedule(
                IsOn: data[4] == 1,
                Enabled: data[5] == 1,
                WeekMask: data[6],
                Hour: hour,
                Minute: minute);

            return true;
        }
    }
}
