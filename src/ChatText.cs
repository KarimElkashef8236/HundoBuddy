using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>Turns chat lines into text for the game's message corner, and typed text into something to send. No Unity calls.</summary>
internal static class ChatText
{
    // About two rows in the message corner, which is what can be read in the 5 seconds it stays.
    private const int PieceLength = 90;

    // Nitrox itself stops showing a message after 255 characters.
    private const int MaxPieces = 4;

    /// <summary>One line of plain text: line breaks and other control characters become spaces.</summary>
    public static string Clean(string text)
    {
        char[] chars = (text ?? "").ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (char.IsControl(chars[i]))
            {
                chars[i] = ' ';
            }
        }
        return new string(chars).Trim();
    }

    /// <summary>"Name: message", cut between words into pieces short enough to read. The game shows them one after another.</summary>
    public static List<string> Pieces(string name, string message)
    {
        var pieces = new List<string>();
        string rest = Clean($"{name}: {message}");
        while (rest.Length > PieceLength && pieces.Count < MaxPieces - 1)
        {
            int end = CutAt(rest, PieceLength);
            pieces.Add(rest.Substring(0, end).TrimEnd());
            rest = rest.Substring(end).TrimStart();
        }
        if (rest.Length > PieceLength)
        {
            rest = rest.Substring(0, CutAt(rest, PieceLength - 1)).TrimEnd() + "…";
        }
        if (rest.Length > 0)
        {
            pieces.Add(rest);
        }
        return pieces;
    }

    private static int CutAt(string text, int most)
    {
        int space = text.LastIndexOf(' ', most);
        if (space > most / 2)
        {
            return space;
        }
        return char.IsHighSurrogate(text[most - 1]) ? most - 1 : most; // Never half an emoji.
    }

    /// <summary>
    /// The game's text fields treat things like &lt;size=500&gt; as formatting. This shows them as they were typed, so
    /// nobody can fill your view with one chat line.
    /// </summary>
    public static string Literal(string text)
    {
        const string End = "</noparse>";
        for (int i = text.IndexOf(End, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(End, StringComparison.OrdinalIgnoreCase))
        {
            text = text.Remove(i, End.Length);
        }
        return $"<noparse>{text}{End}";
    }

    /// <summary>Whether typed text is a server command, as in Nitrox's own chat window. rest is what to send.</summary>
    public static bool IsCommand(string text, out string rest)
    {
        bool command = text.StartsWith("/", StringComparison.Ordinal);
        rest = command ? text.Substring(1) : text;
        return command;
    }
}
