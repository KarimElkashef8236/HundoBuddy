using System;
using System.Collections.Generic;
using System.Text;

namespace HundoBuddy;

/// <summary>What you read when you have said good night: how the evening was.</summary>
internal static class EveningWords
{
    internal const int MostLines = 5;

    internal const string Leave = "This is a good moment to leave. The server saves by itself, and once more when the last of you is gone.";

    /// <summary>"Tonight: 2 h 5 min, 3.4 km sailed, 2 fires put out." What there was none of is left out.</summary>
    internal static string Sums(int minutes, int metres, int fires)
    {
        var text = new StringBuilder("Tonight: ").Append(Time(minutes));
        if (metres >= 100)
        {
            text.Append(", ").Append(LogWords.Distance(metres)).Append(" sailed");
        }
        if (fires > 0)
        {
            text.Append(fires == 1 ? ", 1 fire put out" : $", {fires} fires put out");
        }
        return text.Append('.').ToString();
    }

    internal static string Time(int minutes) =>
        minutes < 2 ? "just a moment" : minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";

    /// <summary>The newest entries since you began to play, in the order in which they happened.</summary>
    internal static List<LogBook.Entry> Since(IReadOnlyList<LogBook.Entry> shown, int from)
    {
        var found = new List<LogBook.Entry>();
        for (int i = shown.Count - 1; i >= 0 && found.Count < MostLines; i--)
        {
            if (shown[i].Since >= from)
            {
                found.Insert(0, shown[i]);
            }
        }
        return found;
    }

    internal static string Page(string sums, List<LogBook.Entry> entries)
    {
        var text = new StringBuilder(sums).Append('\n');
        if (entries.Count == 0)
        {
            text.Append("\nA quiet evening. Those are good too.");
        }
        foreach (LogBook.Entry entry in entries)
        {
            text.Append("\n- ").Append(LogWords.Text(entry));
        }
        return text.ToString();
    }
}
