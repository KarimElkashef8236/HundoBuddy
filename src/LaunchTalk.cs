using System;
using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>
/// Who has said yes to taking off, and what a press of the launch button means just now. Pure code.
///
/// Whoever presses first asks. When everyone is in the cockpit and has agreed, it counts down and takes off. Nobody is
/// left behind, or taken along unasked, unless the one who asks presses a second time on purpose: for somebody who
/// isn't there right after being told so, and for somebody who sits there and doesn't answer once their time is up.
/// </summary>
internal sealed class LaunchTalk
{
    public enum Answer { Launch, Ask, Agree, Wait, Nothing }

    public enum News { None, Counts, Goes, Stops, NoAnswer }

    internal const float NotBefore = 0.7f;            // A finger that slips twice isn't an answer.
    internal const float AskFor = 20f, SureFor = 10f; // Seconds to answer in, and then to press again in.
    internal const float CountFor = 3f;

    private readonly HashSet<ushort> _agreed = new();
    private float _askedAt, _countsFrom, _theyAskedAt;
    private bool _toldNoAnswer;

    /// <summary>You asked, and it isn't settled yet.</summary>
    public bool Asks { get; private set; }

    /// <summary>Three, two, one.</summary>
    public bool Counts { get; private set; }

    /// <summary>The friend who asked you, or 0.</summary>
    public ushort AskedBy { get; private set; }

    public bool SaidYes { get; private set; }

    public bool HasAgreed(ushort friend) => _agreed.Contains(friend);

    /// <summary>You press the launch button.</summary>
    /// <param name="missing">How many friends aren't in the cockpit.</param>
    /// <param name="silent">How many are, could answer, and haven't.</param>
    public Answer Press(float now, int missing, int silent)
    {
        if (AskedBy != 0)
        {
            return SaidYes ? Answer.Wait : Answer.Agree;
        }
        if (Counts)
        {
            return Answer.Wait;
        }
        if (!Asks)
        {
            if (missing == 0 && silent == 0)
            {
                return Answer.Launch;
            }
            Ask(now);
            return Answer.Ask;
        }
        float since = now - _askedAt;
        if (since < NotBefore)
        {
            return Answer.Nothing;
        }
        if (silent > 0 && since < AskFor)
        {
            return Answer.Wait;
        }
        if (silent == 0 && missing > 0 && since > SureFor)
        {
            Ask(now); // The warning was a while ago, so once more.
            return Answer.Ask;
        }
        StopAsking();
        return Answer.Launch;
    }

    private void Ask(float now)
    {
        StopAsking();
        Asks = true;
        _askedAt = now;
    }

    private void StopAsking()
    {
        Asks = Counts = _toldNoAnswer = false;
        _agreed.Clear();
    }

    /// <summary>
    /// A friend asks. When both of you pressed at the same moment, that is a yes from both. And who asks again has
    /// forgotten every yes, so an earlier one is told once more.
    /// </summary>
    /// <returns>True when they should be told that you agree.</returns>
    public bool TheyAsk(float now, ushort friend, ushort me)
    {
        if (Asks && me < friend)
        {
            _agreed.Add(friend); // Only one of you may count down, so the lower number does.
            return false;
        }
        SaidYes = Asks || (AskedBy == friend && SaidYes);
        StopAsking();
        AskedBy = friend;
        _theyAskedAt = now;
        return SaidYes;
    }

    public void SayYes() => SaidYes = AskedBy != 0;

    public void TheyAgree(ushort friend)
    {
        if (Asks)
        {
            _agreed.Add(friend);
        }
    }

    /// <summary>The friend who asked counts down now, so there is still something going on.</summary>
    public void TheyCount(float now) => _theyAskedAt = now;

    public void TheyStop()
    {
        AskedBy = 0;
        SaidYes = false;
    }

    /// <summary>Every frame. missing and silent as in Press.</summary>
    public News Step(float now, int missing, int silent)
    {
        if (AskedBy != 0 && now - _theyAskedAt > AskFor + SureFor)
        {
            TheyStop();
        }
        if (!Asks)
        {
            return News.None;
        }
        bool all = missing == 0 && silent == 0 && _agreed.Count > 0;
        if (Counts)
        {
            if (!all)
            {
                StopAsking();
                return News.Stops;
            }
            if (now - _countsFrom < CountFor)
            {
                return News.None;
            }
            StopAsking();
            return News.Goes;
        }
        if (all)
        {
            Counts = true;
            _countsFrom = now;
            return News.Counts;
        }
        float since = now - _askedAt;
        if (since > AskFor + SureFor)
        {
            StopAsking();
        }
        else if (since >= AskFor && silent > 0 && !_toldNoAnswer)
        {
            _toldNoAnswer = true;
            return News.NoAnswer;
        }
        return News.None;
    }

    public void Clear()
    {
        StopAsking();
        TheyStop();
    }

    // ---------- Words ----------

    /// <summary>"Ann (in the Cyclops), Ben (140 m away)"</summary>
    internal static string List(IReadOnlyList<string> names, IReadOnlyList<string> places)
    {
        string text = "";
        for (int i = 0; i < names.Count; i++)
        {
            text += (i == 0 ? "" : ", ") + names[i] + (places[i].Length == 0 ? "" : $" ({places[i]})");
        }
        return text;
    }

    /// <summary>Where somebody is who isn't in the cockpit.</summary>
    /// <param name="vehicle">What they drive, or null.</param>
    /// <param name="away">Metres from the cockpit, along the ground.</param>
    /// <param name="below">Metres below it.</param>
    internal static string Where(bool inCyclops, bool inBase, string vehicle, float away, float below)
    {
        if (vehicle != null)
        {
            return "in the " + vehicle;
        }
        if (inCyclops || inBase)
        {
            return inCyclops ? "in the Cyclops" : "in a base";
        }
        if (away < 25f && below > -10f && below < 60f)
        {
            return below < 5f ? "just outside the cockpit" : "lower in the rocket";
        }
        double metres = Math.Sqrt(away * away + below * below);
        return $"{(int)Math.Round(metres / 10.0) * 10} m away";
    }
}

/// <summary>A thumbs up: a fist with the thumb out of it, on top. It has to stay for a moment. Pure sums.</summary>
internal sealed class ThumbsUp
{
    internal const float HoldFor = 0.7f;
    private const float Closed = 0.65f, ThumbOut = 0.3f, Upright = 0.75f;

    private float _since = float.NaN;

    /// <param name="up">How far the thumb's side of the hand points up: 1 is straight up.</param>
    internal static bool Is(float[] curls, float up) =>
        curls[0] < ThumbOut && curls[2] > Closed && curls[3] > Closed && up > Upright;

    /// <summary>How much of the time it has been held, from 0 to 1.</summary>
    public float Step(float now, bool shown)
    {
        if (!shown)
        {
            _since = float.NaN;
            return 0f;
        }
        if (float.IsNaN(_since))
        {
            _since = now;
        }
        return Math.Min(1f, (now - _since) / HoldFor);
    }
}
