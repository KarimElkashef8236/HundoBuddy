using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// Where the buttons are on the panel, in millimetres from its middle, and where the panel stands. Plain numbers.
///
/// Every button is as big as it can be: you press them with a glove you don't feel. The way back and the way to more
/// buttons are always in the two upper corners, and "Leave" is always at the lower right, so nobody has to look for the
/// way out or presses it instead of something new. Rows that aren't needed belong to the title, which may be a question.
/// </summary>
internal sealed class TennisPanelLayout
{
    internal const float Width = 340f, Height = 260f, Header = 44f, Gap = 8f, ArrowWidth = 70f;
    internal const int Rows = 3, Places = 2 * Rows;
    internal const float ButtonWidth = (Width - 3f * Gap) / 2f, ButtonHeight = (Height - Header - (Rows + 1) * Gap) / Rows;

    /// <summary>What Hit says for the two upper corners, and for the first of the buttons below the panel.</summary>
    internal const int Arrow = Places, More = Places + 1, BelowFirst = Places + 2;

    /// <summary>The strips below the panel, and how many buttons each of them can have.</summary>
    internal const int Strips = 2, OnStrip = 3, AllPlaces = BelowFirst + Strips * OnStrip;

    private const float Letters = 24f; // Two lines of these fit.
    private const float Top = Height / 2f - Gap - (Header - Gap) / 2f, Aside = (Width - ArrowWidth) / 2f - Gap;

    internal static readonly TennisBoardLayout.Spot BackSpot = new(-Aside, Top, ArrowWidth, Header - Gap, 22f),
        MoreSpot = new(Aside, Top, ArrowWidth, Header - Gap, 22f);

    // Below the panel, on strips of their own: what is there on every page and has nothing to do with it. So far from the
    // others that nobody who reaches for "Leave" gets them.
    private const float StripGap = 14f, StripHigh = 40f;

    /// <summary>Millimetres from one strip to the next. Their frames nearly touch.</summary>
    internal const float StripStep = 60f;

    /// <summary>The sheet of the first strip, or of the second one, which is nearer to you.</summary>
    internal static TennisBoardLayout.Spot Strip(int strip) =>
        new(0f, -Height / 2f - StripGap - StripHigh / 2f - strip * StripStep, Width, StripHigh, Letters);

    /// <summary>Millimetres from a point to the nearest place on the panel and its strips, both from the middle of the panel.</summary>
    internal static float Away(Vector3 at)
    {
        float low = Strip(Strips - 1).Y - StripHigh / 2f;
        float x = Mathf.Max(0f, Mathf.Abs(at.x) - Width / 2f), y = Mathf.Max(0f, at.y > 0f ? at.y - Height / 2f : low - at.y);
        return new Vector3(x, y, at.z).magnitude;
    }

    // The left one of two that belong together: less on the left, more on the right.
    private static readonly PanelButton[] FirstOfTwo =
    {
        PanelButton.Lower, PanelButton.BuzzEarlier, PanelButton.SoundEarlier, PanelButton.BatLess,
    };

    private readonly List<PanelButton> _cells = new(); // Two for each row, None for an empty one.
    private bool _hasNext;

    /// <summary>How many buttons are on each of the strips below the panel.</summary>
    public int[] Below { get; } = new int[Strips];

    /// <summary>A guest's own pairs. The tennis's are always known.</summary>
    public Func<PanelButton, PanelButton, bool> Pairs { get; set; }

    public int Pages { get; private set; } = 1;

    public bool HasBack { get; private set; }

    public bool HasMore => _hasNext || Pages > 1;

    /// <summary>Puts buttons into rows. A pair always gets a row of its own, and the next single button fills a hole.</summary>
    public void Set(PanelButton[] buttons)
    {
        _cells.Clear();
        HasBack = _hasNext = false;
        bool hasLeave = false;
        int hole = -1;
        for (int i = 0; i < buttons.Length; i++)
        {
            PanelButton button = buttons[i];
            if (button == PanelButton.Back)
            {
                HasBack = true;
            }
            else if (button == PanelButton.NextPage)
            {
                _hasNext = true;
            }
            else if (button == PanelButton.Leave)
            {
                hasLeave = true;
            }
            else if (i + 1 < buttons.Length && IsPair(button, buttons[i + 1]))
            {
                _cells.Add(button);
                _cells.Add(buttons[++i]);
            }
            else if (button != PanelButton.None)
            {
                Fill(button, ref hole);
            }
        }
        if (hasLeave)
        {
            if (hole < 0 || hole != _cells.Count - 1)
            {
                _cells.Add(PanelButton.None);
                _cells.Add(PanelButton.None);
            }
            _cells[_cells.Count - 1] = PanelButton.Leave;
        }
        Pages = Mathf.Max(1, (_cells.Count / 2 + Rows - 1) / Rows);
    }

    private void Fill(PanelButton button, ref int hole)
    {
        if (hole >= 0)
        {
            _cells[hole] = button;
            hole = -1;
            return;
        }
        _cells.Add(button);
        hole = _cells.Count;
        _cells.Add(PanelButton.None);
    }

    private bool IsPair(PanelButton first, PanelButton second)
    {
        if (Pairs != null && Pairs(first, second))
        {
            return true;
        }
        foreach (PanelButton one in FirstOfTwo)
        {
            if (first == one)
            {
                return second == one + 1;
            }
        }
        return false;
    }

    /// <summary>What the button in the upper right corner does: another page of ours, or the caller's next one.</summary>
    /// <returns>The page to show now, or -1 when the caller has to do it.</returns>
    public int After(int page) => page + 1 < Pages ? page + 1 : _hasNext ? -1 : 0;

    /// <summary>The button in a place on a page.</summary>
    /// <param name="place">0 to 5, row by row from the left.</param>
    public PanelButton At(int page, int place)
    {
        int cell = page * Places + place;
        return cell < _cells.Count ? _cells[cell] : PanelButton.None;
    }

    private int RowsOn(int page) => Mathf.Clamp(_cells.Count / 2 - page * Rows, 0, Rows);

    /// <summary>Where the button in a place is. One that is alone in its row gets all of it, but not "Leave".</summary>
    public TennisBoardLayout.Spot SpotOf(int page, int place)
    {
        int row = place / 2 + Rows - RowsOn(page); // The lowest ones are the nearest to the hand.
        float y = Height / 2f - Header - Gap - ButtonHeight / 2f - row * (ButtonHeight + Gap);
        bool isAlone = place % 2 == 0 && At(page, place + 1) == PanelButton.None;
        return isAlone ? new TennisBoardLayout.Spot(0f, y, Width - 2f * Gap, ButtonHeight, Letters)
            : new TennisBoardLayout.Spot((place % 2 == 0 ? -1f : 1f) * (ButtonWidth + Gap) / 2f, y, ButtonWidth, ButtonHeight, Letters);
    }

    /// <summary>The title gets what the buttons leave free: whole rows if there are any, or the place between the corners.</summary>
    public TennisBoardLayout.Spot TitleSpot(int page)
    {
        float free = (Rows - RowsOn(page)) * (ButtonHeight + Gap), high = Header - Gap;
        bool hasCorners = HasBack || HasMore;
        if (free > 0f)
        {
            high = hasCorners ? free - Gap : high + free;
            return new TennisBoardLayout.Spot(0f, Height / 2f - (hasCorners ? Header + Gap : Gap) - high / 2f, Width - 2f * Gap, high, Letters);
        }
        float left = -Width / 2f + Gap + (HasBack ? ArrowWidth + Gap : 0f), right = Width / 2f - Gap - (HasMore ? ArrowWidth + Gap : 0f);
        return new TennisBoardLayout.Spot((left + right) / 2f, Top, right - left, high, Letters);
    }

    /// <summary>One of the buttons on the strips. They share the whole width, however many there are.</summary>
    public TennisBoardLayout.Spot BelowSpot(int place)
    {
        int strip = (place - BelowFirst) / OnStrip, at = (place - BelowFirst) % OnStrip, all = Mathf.Max(1, Below[strip]);
        float width = (Width - all * Gap) / all;
        return new TennisBoardLayout.Spot((at - (all - 1) / 2f) * (width + Gap), Strip(strip).Y, width, StripHigh - Gap, Letters);
    }

    /// <summary>What a finger is on: a place from 0 to 5, Arrow, More, one from BelowFirst on, or -1.</summary>
    public int Hit(int page, float x, float y)
    {
        for (int place = 0; place < Places; place++)
        {
            if (At(page, place) != PanelButton.None && IsOn(SpotOf(page, place), x, y))
            {
                return place;
            }
        }
        for (int place = BelowFirst; place < AllPlaces; place++)
        {
            if ((place - BelowFirst) % OnStrip < Below[(place - BelowFirst) / OnStrip] && IsOn(BelowSpot(place), x, y))
            {
                return place;
            }
        }
        return HasBack && IsOn(BackSpot, x, y) ? Arrow : HasMore && IsOn(MoreSpot, x, y) ? More : -1;
    }

    // A finger rarely hits the middle, and right beside a button nothing else is meant.
    internal static bool IsOn(TennisBoardLayout.Spot spot, float x, float y, float around = Gap / 2f) =>
        Mathf.Abs(x - spot.X) <= spot.Width / 2f + around && Mathf.Abs(y - spot.Y) <= spot.Height / 2f + around;

    // ---------- Where it stands ----------

    // Not constants, so they can be tried out while the game runs. Metres and degrees.
    private static float _along = 1.75f, _aside = 0.95f, _up = 0.05f, _lean = 40f, _playerAt = 2.14f;

    /// <summary>How far it leans back where it stands beside a table.</summary>
    internal static float Leaning => _lean;

    /// <summary>The place and the way of the panel in the axes of the table: beside you, facing you, like a lectern.</summary>
    /// <param name="turn">Degrees around the upright.</param>
    /// <param name="higher">Metres. It goes with your eyes, so that your arm finds it in the same place.</param>
    internal static void Stand(Side end, bool isOnTheLeft, out Vector3 place, out float lean, out float turn, float higher = 0f)
    {
        float way = end == Side.A ? -1f : 1f; // On which half of the table this end is.
        // Whoever stands at A looks towards B, and has the table's x on the right. At B it is the other way round.
        float side = isOnTheLeft == (end == Side.A) ? -1f : 1f;
        place = new Vector3(side * _aside, _up + Mathf.Clamp(higher, -0.30f, 0.25f), way * _along);
        lean = _lean;
        turn = Mathf.Atan2(place.x, place.z - way * _playerAt) * Mathf.Rad2Deg;
    }

    // Before you: as far as a bent arm reaches, and so low that you look over it.
    private static float _ahead = 0.40f, _below = 0.48f, _slope = 50f, _reach = 0.85f;

    /// <summary>
    /// Right before somebody who is too far from the table, or who turns to where he wants to play. Beside the table he
    /// could only read there what would help him: the nearest place from which it says so is nearly 1.5 m away.
    /// </summary>
    /// <param name="eyes">In the axes of the table, as the heading.</param>
    /// <param name="aside">A guest's: so many degrees to the right of the way he looks, and facing him from there.</param>
    /// <param name="lowest">A guest's: its middle is never lower than this.</param>
    internal static void Bring(Vector3 eyes, float heading, out Vector3 place, out float lean, out float turn,
        float aside = 0f, float lowest = float.MinValue)
    {
        turn = heading + aside;
        float way = turn * Mathf.Deg2Rad;
        place = eyes + new Vector3(Mathf.Sin(way) * _ahead, -_below, Mathf.Cos(way) * _ahead);
        place.y = Mathf.Max(place.y, lowest);
        lean = _slope;
    }

    /// <summary>
    /// Whether a panel is too far away to press it, or behind him. As long as it isn't, it stays put, also when he leans
    /// over it: a finger is on its way.
    /// </summary>
    internal static bool IsOutOfReach(Vector3 eyes, float heading, Vector3 panel)
    {
        Vector3 there = panel - eyes;
        float way = heading * Mathf.Deg2Rad;
        return there.sqrMagnitude > _reach * _reach || there.x * Mathf.Sin(way) + there.z * Mathf.Cos(way) < 0f;
    }
}

/// <summary>
/// A page that comes by itself, such as a friend's question, comes in while a finger may be on its way to a button of the
/// page before. Where "Start" was there is "Leave" then, sooner than anybody can read it. So such a page takes no touch in
/// its first moment, and is seen to come. A page that somebody calls up with a button takes the next touch at once.
/// </summary>
internal sealed class PanelPatience
{
    internal const float Lasts = 0.5f;     // Seconds: to see that it is another page, and to stop a finger.
    internal const float FromPress = 0.4f; // What changes this soon after a press, and first, is what was pressed for.
    internal const float FaintAt = 0.35f;

    private float _pressedAt = float.NegativeInfinity, _changedAt = float.NegativeInfinity;

    public void Pressed(float now) => _pressedAt = now;

    public void Changed(float now)
    {
        if (now - _pressedAt > FromPress)
        {
            _changedAt = now;
        }
        _pressedAt = float.NegativeInfinity;
    }

    public bool Takes(float now) => !(now - _changedAt < Lasts);

    /// <summary>
    /// Whether the title asks something and these buttons answer it. Any other title may run along, like the count at the
    /// ball machine or a line that says what a press has done, and a finger on its way to a button still means that button.
    /// </summary>
    public static bool IsQuestion(PanelButton[] buttons) => Array.Exists(buttons,
        button => button is PanelButton.Yes or PanelButton.NotYet or PanelButton.MyPoint or PanelButton.FriendsPoint);

    /// <summary>How well it is seen: from <see cref="FaintAt"/> to 1 while it comes.</summary>
    public float Clear(float now) => Takes(now) ? 1f : FaintAt + (1f - FaintAt) * Math.Max(0f, now - _changedAt) / Lasts;
}

/// <summary>
/// A button that goes on by itself while the finger stays on it: the height of the table, where 20 cm would be seven
/// presses otherwise. You and the panel move with each step, so for a moment nobody knows where the finger is.
/// </summary>
internal sealed class HeldPress
{
    private static float _first = 0.7f, _next = 0.5f; // Seconds. Each step is a blink, and one has to see something between two of them.
    private const float Gap = 0.15f;                  // Seconds that the finger may seem to be away.

    /// <summary>How far in front of the button, or beside it, a finger still holds it. Metres.</summary>
    internal const float Slack = 0.03f;

    private float _nextAt, _seenAt;

    /// <summary>Which place is held, or -1.</summary>
    public int Place { get; private set; } = -1;

    public void Start(int place, float now)
    {
        Place = place;
        _nextAt = now + _first;
        _seenAt = now;
    }

    public void Stop() => Place = -1;

    /// <param name="isOn">The finger is on it, or as near as <see cref="Slack"/>.</param>
    /// <returns>True when it counts as pressed again.</returns>
    public bool Step(float now, bool isOn)
    {
        if (Place < 0)
        {
            return false;
        }
        if (isOn)
        {
            _seenAt = now;
        }
        else if (now - _seenAt > Gap)
        {
            Stop();
            return false;
        }
        if (!isOn || now < _nextAt)
        {
            return false;
        }
        _nextAt = now + _next;
        return true;
    }
}
