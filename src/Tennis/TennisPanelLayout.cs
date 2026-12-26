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

    /// <summary>What Hit says for the two upper corners.</summary>
    internal const int Arrow = Places, More = Places + 1;

    private const float Letters = 24f; // Two lines of these fit.
    private const float Top = Height / 2f - Gap - (Header - Gap) / 2f, Aside = (Width - ArrowWidth) / 2f - Gap;

    internal static readonly TennisBoardLayout.Spot BackSpot = new(-Aside, Top, ArrowWidth, Header - Gap, 22f),
        MoreSpot = new(Aside, Top, ArrowWidth, Header - Gap, 22f);

    // The left one of two that belong together: less on the left, more on the right.
    private static readonly PanelButton[] FirstOfTwo =
    {
        PanelButton.Lower, PanelButton.BuzzEarlier, PanelButton.SoundEarlier, PanelButton.BatLess,
    };

    private readonly List<PanelButton> _cells = new(); // Two for each row, None for an empty one.
    private bool _hasNext;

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

    private static bool IsPair(PanelButton first, PanelButton second)
    {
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

    /// <summary>What a finger is on: a place from 0 to 5, Arrow, More, or -1.</summary>
    public int Hit(int page, float x, float y)
    {
        for (int place = 0; place < Places; place++)
        {
            if (At(page, place) != PanelButton.None && IsOn(SpotOf(page, place), x, y))
            {
                return place;
            }
        }
        return HasBack && IsOn(BackSpot, x, y) ? Arrow : HasMore && IsOn(MoreSpot, x, y) ? More : -1;
    }

    // A finger rarely hits the middle, and right beside a button nothing else is meant.
    private static bool IsOn(TennisBoardLayout.Spot spot, float x, float y) =>
        Mathf.Abs(x - spot.X) <= (spot.Width + Gap) / 2f && Mathf.Abs(y - spot.Y) <= (spot.Height + Gap) / 2f;

    // ---------- Where it stands ----------

    // Not constants, so they can be tried out while the game runs. Metres and degrees.
    private static float _along = 1.75f, _aside = 0.95f, _up = 0.05f, _lean = 40f, _playerAt = 2.14f;

    /// <summary>The place and the way of the panel in the axes of the table: beside you, facing you, like a lectern.</summary>
    /// <param name="turn">Degrees around the upright.</param>
    internal static void Stand(Side end, bool isOnTheLeft, out Vector3 place, out float lean, out float turn)
    {
        float way = end == Side.A ? -1f : 1f; // On which half of the table this end is.
        // Whoever stands at A looks towards B, and has the table's x on the right. At B it is the other way round.
        float side = isOnTheLeft == (end == Side.A) ? -1f : 1f;
        place = new Vector3(side * _aside, _up, way * _along);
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
    internal static void Bring(Vector3 eyes, float heading, out Vector3 place, out float lean, out float turn)
    {
        float way = heading * Mathf.Deg2Rad;
        place = eyes + new Vector3(Mathf.Sin(way) * _ahead, -_below, Mathf.Cos(way) * _ahead);
        lean = _slope;
        turn = heading;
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
