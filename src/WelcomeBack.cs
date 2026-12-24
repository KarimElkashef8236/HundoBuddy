using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// A few lines after you join again: how far you two have come, the best thing that happened the last time, and what
/// your friend did in the Cyclops without you. All of it comes out of the ship's log.
/// </summary>
internal static class WelcomeBack
{
    private const float FirstLineAfter = 8f, GiveUpAfter = 60f;

    private enum Stage { Nothing, Ready, Waiting, Done }

    private static ConfigEntry<bool> _enabled;
    private static Stage _stage;
    private static float _since = -1f;
    private static int _from, _to, _now;

    public static void Bind(ConfigFile config) =>
        _enabled = config.Bind("Cyclops", "WelcomeBack", true, "Says after loading where you two left off, from the ship's log.");

    /// <summary>You are back after a while. Counts only for the first ship of a session.</summary>
    /// <param name="from">When you began to play the last time, in seconds of the world.</param>
    /// <param name="to">When you stopped.</param>
    public static void Prepare(int from, int to)
    {
        if (_stage == Stage.Nothing && _since < 0f)
        {
            _stage = Stage.Ready;
            _from = from;
            _to = to;
        }
    }

    /// <summary>Called about once a second while there is a log.</summary>
    public static void Tick(float now, LogBook book, bool aboard, int seconds)
    {
        if (_since < 0f)
        {
            _since = now;
            _now = seconds;
        }
        if (_stage == Stage.Ready && now - _since >= FirstLineAfter)
        {
            _stage = _enabled.Value ? Stage.Waiting : Stage.Done;
            if (_enabled.Value && !book.IsEmpty)
            {
                GameMessages.Show(Greeting(book, PhotoWall.Day(), aboard));
                Say("Last time: ", book.Best(_from, _to), "There is a line about the last time in the ship's log.");
            }
        }
        // A friend's part of the log can take a moment to arrive.
        else if (_stage == Stage.Waiting
                 && (Say("While you were away: ", book.Best(_to + 1, _now - 1), "A friend was busy while you were away.")
                     || now - _since > GiveUpAfter))
        {
            _stage = Stage.Done;
        }
    }

    public static void Reset()
    {
        _stage = Stage.Nothing;
        _since = -1f;
    }

    private static bool Say(string when, LogBook.Entry entry, string logged)
    {
        if (entry != null)
        {
            GameMessages.Show(when + LogWords.Text(entry), logged);
        }
        return entry != null;
    }

    internal static string Greeting(LogBook book, int day, bool aboard)
    {
        string sailed = book.Metres >= 100 ? $"Day {day}, {LogWords.Distance(book.Metres)} sailed so far." : $"It is day {day}.";
        return (aboard ? "Welcome back aboard. " : "Welcome back. ") + sailed;
    }
}
