using System;
using System.Collections.Generic;
using UnityEngine;
using Spot = HundoBuddy.HelmPadLayout.Spot;

namespace HundoBuddy;

/// <summary>One place where a terminal can hang, in the ship's axes: the bow is at -z.</summary>
internal readonly struct TerminalPlace
{
    /// <summary>The middle of its screen.</summary>
    public readonly Vector3 Middle;

    /// <summary>The way you look when you stand in front of it, so from the screen to the wall. One metre long.</summary>
    public readonly Vector3 Into;

    /// <summary>Metres from the screen to the wall that one sees, where its feet stand.</summary>
    public readonly float Gap;

    public TerminalPlace(Vector3 middle, Vector3 into, float gap)
    {
        Middle = middle;
        Into = into.normalized;
        Gap = gap;
    }

    /// <summary>To the right of whoever reads it, and up along the screen.</summary>
    public Vector3 Right => Vector3.Cross(new Vector3(0f, 1f, 0f), Into).normalized;
    public Vector3 Up => Vector3.Cross(Into, Right);

    public Quaternion Turn => Quaternion.LookRotation(Into, Vector3.up);

    /// <summary>From the terminal's own axes (right, up, into the wall) to the ship's.</summary>
    public Vector3 InShip(Vector3 at) => Middle + Right * at.x + Up * at.y + Into * at.z;

    /// <summary>And back.</summary>
    public Vector3 FromHere(Vector3 inShip)
    {
        Vector3 off = inShip - Middle;
        return new Vector3(Vector3.Dot(off, Right), Vector3.Dot(off, Up), Vector3.Dot(off, Into));
    }
}

/// <summary>
/// The terminals of the ship's stores without the game around them: where they hang, which one is awake, where everything
/// is on their screen, and what it says. What moves things is StoreNet.
/// </summary>
internal static class TerminalRules
{
    // ---------- Where they hang ----------

    /// <summary>
    /// For each of the three its places, the best one first. The other ones are for when somebody has built something there.
    ///
    /// The wall you walk against isn't the one you see. Laser and crosshair stop at the first of the two, so every screen
    /// hangs a few centimetres in front of that one, and stands on feet that reach the other.
    /// </summary>
    internal static readonly TerminalPlace[][] Places =
    {
        // The lower deck, across the corridor from the lockers, between the dive hatch and the ladder. The wall leans back.
        new TerminalPlace[]
        {
            new(new(-1.24f, -4.65f, -17f), new(-1f, -Lean, 0f), 0.351f),
            new(new(-1.24f, -4.65f, -15.5f), new(-1f, -Lean, 0f), 0.351f),
            new(new(-1.24f, -4.65f, -14.2f), new(-1f, -Lean, 0f), 0.351f),
        },
        // The bridge, on the wall behind the pilot: what you see first when you come up the ladder. Or the back of that wall.
        new TerminalPlace[]
        {
            new(new(-1.93f, 0.55f, -15.85f), new(0f, 0f, 1f), 0.226f),
            new(new(-1.655f, 0.55f, -15.38f), new(0f, 0f, -1f), 0.165f),
            new(new(2f, 0.55f, -15.38f), new(0f, 0f, -1f), 0.162f),
        },
        // The room behind the bridge, beside the doorway to the middle room.
        new TerminalPlace[]
        {
            new(new(-1.93f, 0.55f, -11.32f), new(0f, 0f, 1f), 0.158f),
            new(new(1.72f, 0.55f, -11.32f), new(0f, 0f, 1f), 0.158f),
        },
    };

    private const float Lean = 0.15f;

    /// <summary>The room a terminal takes, from the middle of its screen. The alcove makes it go on to the right and the back.</summary>
    internal static readonly Vector3 Half = new(0.585f, 0.41f, 0.091f), HalfMiddle = new(0.13f, -0.027f, 0.062f);

    /// <summary>
    /// The place a terminal takes now, or -1. One that is in use stays where it is for as long as it can, also when a better
    /// place is free again.
    /// </summary>
    internal static int ChoosePlace(int count, int now, bool isInUse, Func<int, bool> isFree)
    {
        if (isInUse && now >= 0 && isFree(now))
        {
            return now;
        }
        for (int i = 0; i < count; i++)
        {
            if (isFree(i))
            {
                return i;
            }
        }
        return -1;
    }

    // ---------- Which one is awake ----------

    // Metres from your eyes to the middle of a screen. The pointer of the game reaches 2.
    internal static float WakesAt = 2.6f, SleepsAt = 3.2f, ChangesBy = 0.4f;

    /// <summary>The terminal whose screen is on, or -1. Between two of them it doesn't go back and forth.</summary>
    /// <param name="live">The one that is on now, or -1.</param>
    /// <param name="away">How far each is. float.MaxValue for one that you only see from behind, or that doesn't hang.</param>
    internal static int Live(int live, float[] away)
    {
        int nearest = 0;
        for (int i = 1; i < away.Length; i++)
        {
            nearest = away[i] < away[nearest] ? i : nearest;
        }
        bool stays = live >= 0 && away[live] < SleepsAt;
        if (away[nearest] >= WakesAt)
        {
            return stays ? live : -1;
        }
        return stays && away[live] < away[nearest] + ChangesBy ? live : nearest;
    }

    /// <summary>
    /// Whether a terminal can be in sight, so that it has to be drawn. From another deck you only see one through the
    /// opening at the ladder, when you stand right at it.
    /// </summary>
    internal static bool IsInSight(Vector3 eyes, Vector3 middle)
    {
        Vector3 off = middle - eyes;
        float flat = Mathf.Sqrt(off.x * off.x + off.z * off.z);
        return flat < DrawnTo && (Mathf.Abs(off.y) < 4f || flat < 4f);
    }

    private const float DrawnTo = 14f; // Metres. The two rooms and the corridor are shorter.

    /// <summary>
    /// The light around the big button: white when it is ready, blue and breathing while things are moved, and before that a
    /// warning when the lockers are nearly full.
    /// </summary>
    internal static Color Ring(float fill, bool isMoving, float now) =>
        isMoving ? new Color(0.25f, 0.65f, 1f) * (0.7f + 0.3f * Mathf.Sin(now * 6f))
        : fill >= StockRules.NearlyFull ? Warning(fill) : new Color(0.85f, 0.95f, 1f);

    /// <summary>The colour of a warning that the lockers are nearly full, or full.</summary>
    internal static Color Warning(float fill) => fill >= 1f ? Red : Amber;

    internal static readonly Color Amber = new(1f, 0.69f, 0.24f), Red = new(1f, 0.36f, 0.3f);

    // ---------- The screen, in units of 0.4 mm from its middle ----------

    internal const float Width = 2100f, Height = 1700f;
    internal const int Across = 3, PerPage = 12;

    /// <summary>The kinds of StoreKind that have a tab, and after them what is in your bag.</summary>
    internal const int BagTab = 8, Tabs = 9;

    // The rim of the housing lies over the outer 3 mm of the screen, and a finger needs a little more.
    internal const float Margin = 25f, Gap = 20f;

    // No letters on it are smaller than this.
    internal const float Smallest = 64f;

    internal static readonly Spot Title = new(675f, 532.5f, 680f, 195f), Detail = new(675f, 260f, 680f, 330f),
        Foot = new(-360f, -730f, 780f, 190f),
        TakeOne = new(495f, -30f, 340f, 210f), TakeFive = new(855f, -30f, 340f, 210f),
        PutBack = new(495f, -260f, 340f, 210f), Keep = new(855f, -260f, 340f, 210f),
        Where = new(495f, -490f, 340f, 210f), Undo = new(855f, -490f, 340f, 210f),
        Parts = new(675f, -720f, 700f, 210f),
        Before = new(-900f, -730f, 250f, 190f), Next = new(180f, -730f, 250f, 190f),
        Nothing = new(-360f, 8f, 1200f, 500f); // Where it says that there are no tiles.

    internal static Spot Tab(int i) => new(-920f + i * 230f, 737.5f, 210f, 175f);

    internal static Spot Tile(int i) => new(-810f + i % Across * 450f, 482f - i / Across * 316f, 430f, 296f);

    // On a tile. The icon is smaller over a name of three lines. The names have more room than their letters take, because
    // a line that doesn't fit by a hair would be cut off.
    internal static readonly Spot Icon = new(-135f, 72f, 136f, 136f), SmallIcon = new(-160f, 102f, 84f, 84f),
        Count = new(70f, 91f, 270f, 108f), Name = new(0f, -72f, 410f, 164f), LongName = new(0f, -46f, 410f, 226f);

    /// <summary>What else can be pressed on the housing: the opening of the alcove, and the big button. In the same units.</summary>
    internal static readonly Spot Mouth = new(1437.5f, 25f, 550f, 650f), PutAll = new(1437.5f, -850f, 500f, 275f);

    /// <summary>The front of the big button stands out of the screen so far, and goes in so far. Metres.</summary>
    internal const float ButtonOut = 0.028f, ButtonIn = 0.008f;

    /// <summary>How far a fingertip has the big button in.</summary>
    /// <param name="through">Metres the finger is past the button's front.</param>
    internal static float Pushed(float through) => through > 0.06f ? 0f : Mathf.Clamp(through, 0f, ButtonIn);

    internal static string TabName(int tab) => tab == BagTab ? "Bag" : ((StoreKind)tab).ToString();

    // ---------- What it says ----------

    /// <summary>In a corner of a tile. None is a word, because a 0 is easily read as part of a number.</summary>
    internal static string CountText(int count, bool isFew) => count <= 0 ? "none" : isFew ? $"<size=64>only </size>{count}" : count.ToString();

    /// <summary>How many there are of what you chose, and where.</summary>
    /// <param name="row">Null when none was ever seen in the lockers.</param>
    /// <param name="nearest">Where the nearest ones are, while the lockers light up. Null otherwise.</param>
    /// <param name="most">What is written on the locker with the most of it. Null when nothing.</param>
    internal static string About(StockRow row, int inBag, bool isKept, string nearest, string most)
    {
        int count = row?.Count ?? 0;
        bool isInOne = count > 0 && row.Lockers == 1;
        string text = count == 0 ? "None in the lockers" : !isInOne ? $"{count} in {row.Lockers} lockers"
            : string.IsNullOrEmpty(most) ? $"{count} in one locker" : $"{count} in {most}";
        if (nearest != null)
        {
            return $"{text}\n{(isInOne ? "There" : "Nearest")}: {nearest}";
        }
        if (row?.Elsewhere > 0)
        {
            text += $"\n{row.Elsewhere} in vehicle, machine"; // They are only shown.
        }
        if (inBag > 0)
        {
            text += $"\n{inBag} in your bag{(isKept ? ", kept" : "")}";
        }
        return isInOne || string.IsNullOrEmpty(most) ? text : $"{text}\nMost: {most}";
    }

    /// <summary>What is there in all, while you have chosen nothing. This comes first, in large letters.</summary>
    internal static string InAll(int things) => things == 0 ? "The lockers are empty" : things == 1 ? "1 thing" : $"{things} things";

    /// <param name="lockers">In how many something lies.</param>
    internal static string Overview(int lockers, IReadOnlyList<StockRow> few)
    {
        string text = lockers == 0 ? "" : lockers == 1 ? "in one locker\n" : $"in {lockers} lockers\n";
        string named = "";
        int more = 0;
        foreach (Need need in StockRules.Needs) // The most wanted ones come first.
        {
            if (!IsAmong(need, few))
            {
                continue;
            }
            if (named.Length > MostFew)
            {
                more++;
            }
            else
            {
                named += named.Length > 0 ? ", " + need.Name : need.Name;
            }
        }
        return named.Length == 0 ? text : $"{text}Few: {named}{(more > 0 ? $" and {more} more" : "")}";
    }

    private const int MostFew = 25; // Letters, before it only counts the rest.

    private static bool IsAmong(Need need, IReadOnlyList<StockRow> few)
    {
        for (int i = 0; i < few.Count; i++)
        {
            if (Array.IndexOf(need.Types, few[i].Type) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The nearest locker with what you look for.</summary>
    /// <param name="up">How much higher than you it is, in metres.</param>
    /// <param name="label">What a player wrote on it, ready to be shown. Null or empty when nothing.</param>
    internal static string Nearest(float metres, float up, string label)
    {
        string where = up > 2f ? ", one deck up" : up < -2f ? ", one deck down" : "";
        return $"{(string.IsNullOrEmpty(label) ? "" : label + ", ")}{Math.Max(1, (int)Math.Round(metres))} m{where}";
    }

    internal static string PartsText(int pinned, int missing) =>
        pinned == 0 || missing == 0 ? "Get parts" : $"Get parts\n({missing} missing)";

    /// <summary>While something is being moved. Null for what is over before one could read it.</summary>
    internal static string Progress(StoreOrder order) => order.Wanted < 4 || order.IsDone ? null : order.Kind switch
    {
        OrderKind.Put or OrderKind.PutAll => $"Putting away {order.Moved} of {order.Wanted}",
        OrderKind.Undo => $"Bringing back {order.Moved} of {order.Wanted}",
        _ => $"Taking {order.Moved} of {order.Wanted}",
    };

    // ---------- What stands in the alcove ----------

    /// <summary>So far each of the two shutters slides, in metres.</summary>
    internal const float ShutterWay = 0.132f;

    /// <summary>What may turn on the plate without touching anything, in metres: across, and high.</summary>
    internal const float Wide = 0.13f, High = 0.17f;

    /// <summary>How large something is shown, never larger than it is. A long thing stands on its end.</summary>
    /// <param name="up">Which of its own axes points up then.</param>
    internal static float Fit(Vector3 size, out Vector3 up)
    {
        up = new Vector3(0f, 1f, 0f);
        float asItIs = Fit(size.x, size.z, size.y);
        Vector3 longest = HandReach.LongWay(size);
        if (longest.y < 0.5f)
        {
            float onEnd = longest.x > 0.5f ? Fit(size.y, size.z, size.x) : Fit(size.x, size.y, size.z);
            if (onEnd > asItIs * 1.3f)
            {
                up = longest;
                return onEnd;
            }
        }
        return asItIs;
    }

    private static float Fit(float wide, float deep, float high)
    {
        float round = Mathf.Sqrt(wide * wide + deep * deep);
        return Mathf.Min(1f, round > 0f ? Wide / round : 1f, high > 0f ? High / high : 1f);
    }

    /// <summary>Whether a palm is in the alcove, or close enough that its fingers are. In the terminal's own axes.</summary>
    /// <param name="front">How far in front of the screen that begins, in metres.</param>
    /// <param name="was">It was a moment ago. It has to go a little further to be out again.</param>
    internal static bool IsInAlcove(Vector3 palm, float front, bool was)
    {
        float more = was ? 0.03f : 0f;
        return palm.x > 0.465f - more && palm.x < 0.685f + more && palm.y > -0.12f - more && palm.y < 0.14f + more
            && palm.z > -front - more && palm.z < 0.16f;
    }

    /// <summary>What is in the middle of the alcove, for how far a hand is from it.</summary>
    internal static readonly Vector3 InAlcove = new(0.575f, -0.02f, 0.05f);
}

/// <summary>
/// Which things are on the page, in which order. Nothing changes its place while you look at it: something new comes last,
/// and what runs out stays. They are only sorted anew when you come back or press a tab.
/// </summary>
internal sealed class PageOrder
{
    private readonly List<StockRow> _rows = new();
    private readonly HashSet<TechType> _known = new();
    private int _tab;

    public IReadOnlyList<StockRow> Rows => _rows;

    /// <param name="all">Sorted, as StoreNet has them.</param>
    public void Open(int tab, IReadOnlyList<StockRow> all)
    {
        _tab = tab;
        _rows.Clear();
        _known.Clear();
        foreach (StockRow row in all)
        {
            // What ran out goes now, but for what one always needs.
            if (row.Count > 0 || row.Elsewhere > 0 || (row.IsFew && StockRules.NeedOf(row.Type)?.Shown == row.Type))
            {
                Add(row);
            }
        }
    }

    /// <summary>Something went in or out somewhere.</summary>
    public void Follow(IReadOnlyList<StockRow> all)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            StockRow now = Of(_rows[i].Type, all);
            if (now != null)
            {
                _rows[i] = now;
            }
            else
            {
                _rows[i].Count = 0; // The last one has left your bag.
            }
        }
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Count > 0)
            {
                Add(all[i]);
            }
        }
    }

    private static StockRow Of(TechType type, IReadOnlyList<StockRow> all)
    {
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Type == type)
            {
                return all[i];
            }
        }
        return null;
    }

    private void Add(StockRow row)
    {
        if ((_tab == TerminalRules.BagTab || StockRules.IsIn(row, (StoreKind)_tab)) && _known.Add(row.Type))
        {
            _rows.Add(row);
        }
    }
}
