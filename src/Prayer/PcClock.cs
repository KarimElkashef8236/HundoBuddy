using System;
using System.Runtime.InteropServices;
using System.Text;

namespace HundoBuddy.Prayers;

/// <summary>
/// The clock in the corner of your PC's screen: your time zone, with summer and winter time as Windows has them, written
/// the way you have set it. Windows is asked each time. What .NET knows about the time zone it finds out only once, so it
/// would be wrong after a journey, or when the time zone was changed while the game runs.
/// </summary>
internal static class PcClock
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Moment
    {
        public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Millisecond;
    }

    private const uint NoSeconds = 2;

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool SystemTimeToTzSpecificLocalTimeEx(IntPtr zone, ref Moment utc, out Moment local);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern int GetTimeFormatEx(string locale, uint flags, ref Moment time, string format, StringBuilder text, int size);

    /// <summary>Can be exchanged, to try out other days.</summary>
    internal static Func<DateTime> Utc = () => DateTime.UtcNow;

    public static DateTimeOffset Now => At(new DateTimeOffset(DateTime.SpecifyKind(Utc(), DateTimeKind.Utc)));

    public static DateTime Today => Now.Date;

    /// <summary>The same moment, on this PC's clock.</summary>
    public static DateTimeOffset At(DateTimeOffset time)
    {
        DateTime utc = time.UtcDateTime;
        try
        {
            Moment from = Pack(utc);
            if (SystemTimeToTzSpecificLocalTimeEx(IntPtr.Zero, ref from, out Moment to))
            {
                var local = new DateTime(to.Year, to.Month, to.Day, to.Hour, to.Minute, to.Second, to.Millisecond);
                // Windows leaves out what is smaller than a millisecond.
                TimeSpan ahead = TimeSpan.FromMinutes(Math.Round((local - utc).TotalMinutes));
                return new DateTimeOffset(DateTime.SpecifyKind(utc + ahead, DateTimeKind.Unspecified), ahead);
            }
        }
        catch (EntryPointNotFoundException)
        {
            // Not every Windows is one: Proton may not have it.
        }
        return new DateTimeOffset(utc.ToLocalTime());
    }

    /// <summary>"5:08 PM" or "17:08", as in the corner of the screen.</summary>
    public static string Text(DateTimeOffset time)
    {
        DateTime local = At(time).DateTime;
        try
        {
            Moment moment = Pack(local);
            var text = new StringBuilder(80);
            if (GetTimeFormatEx(null, NoSeconds, ref moment, null, text, text.Capacity) > 0 && Readable(text.ToString()) is string readable)
            {
                return readable;
            }
        }
        catch (EntryPointNotFoundException)
        {
        }
        return $"{local.Hour:00}:{local.Minute:00}";
    }

    /// <summary>Null when the game's letters may not have what is in it.</summary>
    internal static string Readable(string text)
    {
        text = text.Replace('\u202f', ' ').Replace('\u00a0', ' ').Trim();
        foreach (char letter in text)
        {
            if (letter < ' ' || letter > '~')
            {
                return null;
            }
        }
        return text.Length > 0 ? text : null;
    }

    private static Moment Pack(DateTime time) => new()
    {
        Year = (ushort)time.Year, Month = (ushort)time.Month, Day = (ushort)time.Day, DayOfWeek = (ushort)time.DayOfWeek,
        Hour = (ushort)time.Hour, Minute = (ushort)time.Minute, Second = (ushort)time.Second, Millisecond = (ushort)time.Millisecond,
    };
}
