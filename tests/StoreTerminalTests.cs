using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy;
using HundoBuddy.Art;
using HundoBuddyTests.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.StoreNetTests;
using Spot = HundoBuddy.HelmPadLayout.Spot;

namespace HundoBuddyTests;

/// <summary>The three terminals of the lockers: where they hang, what is where on them, what they say, and hands in the alcove.</summary>
internal static class StoreTerminalTests
{
    private const float Unit = 0.0004f; // Metres.

    public static void Run()
    {
        Places();
        Choosing();
        Awake();
        Lights();
        Layout();
        Words();
        Finding();
        Order();
        Door();
        Hands();
        AnyHands();
        Sizes();
        InTheAlcove();
        ByHand();
        Desk();
        Wiring();
    }

    // ---------- Where they hang ----------

    /// <summary>
    /// The walls you walk against, as measured in the game: neither the laser nor the crosshair gets behind them. The one of
    /// the lower deck leans, the others are upright.
    /// </summary>
    private static float LowerWall(float y) => -1.297f - (y + 4.65f) * 0.156f;

    private static readonly float[][] Walls = { null, new[] { -15.824f, -15.415f, -15.415f }, new[] { -11.294f, -11.294f } };

    private static void Places()
    {
        Check("terminals: there are three, each with a spare place", TerminalRules.Places.Length == 3 && TerminalRules.Places.All(places => places.Length >= 2));
        for (int i = 0; i < TerminalRules.Places.Length; i++)
        {
            for (int j = 0; j < TerminalRules.Places[i].Length; j++)
            {
                TerminalPlace place = TerminalRules.Places[i][j];
                // Its upper and its lower edge are what comes nearest to a wall that leans.
                float[] gaps = new[] { -0.33f, 0f, 0.33f }.Select(up => place.InShip(new Vector3(0f, up, 0f)))
                    .Select(at => i == 0 ? at.x - LowerWall(at.y) : (Walls[i][j] - at.z) * place.Into.z).ToArray();
                Check($"terminals: {i + 1}, place {j + 1} hangs just in front of the wall one walks against", gaps.All(gap => gap is > 0.02f and < 0.12f),
                    string.Join(" ", gaps.Select(gap => gap.ToString("F3"))));
                Check($"terminals: {i + 1}, place {j + 1} has the wall that one sees behind it", place.Gap is > 0.152f and < 0.36f, place.Gap.ToString("F3"));

                // Right and up as whoever reads it sees them. On the other side the alcove would be in the wall.
                Vector3 back = place.FromHere(place.InShip(new Vector3(0.3f, -0.2f, 0.1f)));
                Check($"terminals: {i + 1}, place {j + 1} has right angles", (back - new Vector3(0.3f, -0.2f, 0.1f)).magnitude < 1e-5f && place.Up.y > 0.98f
                    && Mathf.Abs(place.Right.y) < 1e-5f && (Vector3.Cross(place.Up, place.Into) - place.Right).magnitude < 1e-5f);
            }
        }
        Check("terminals: the alcove of the one on the lower deck is towards the stern", TerminalRules.Places[0][0].Right.z > 0.99f);
        Check("terminals: that on the bridge has it to starboard, when you come up the ladder", TerminalRules.Places[1][0].Right.x > 0.99f && TerminalRules.Places[1][1].Right.x < -0.99f);

        // Whether two of them could ever be in each other's way. In the ship's axes that is easy, for they all hang straight.
        TerminalPlace[] all = TerminalRules.Places.SelectMany(places => places).ToArray();
        string touch = string.Join(" ", from a in Enumerable.Range(0, all.Length) from b in Enumerable.Range(a + 1, all.Length - a - 1)
                                        where Overlap(Box(all[a]), Box(all[b])) select $"{a}+{b}");
        Check("terminals: no two places touch", touch.Length == 0, touch);
    }

    private static (Vector3 Low, Vector3 High) Box(TerminalPlace place)
    {
        Vector3 low = Vector3.one * 1000f, high = -low;
        foreach (float x in new[] { -1f, 1f })
        {
            foreach (float y in new[] { -1f, 1f })
            {
                foreach (float z in new[] { -1f, 1f })
                {
                    Vector3 half = TerminalRules.Half, at = place.InShip(TerminalRules.HalfMiddle + new Vector3(half.x * x, half.y * y, half.z * z));
                    low = new Vector3(Mathf.Min(low.x, at.x), Mathf.Min(low.y, at.y), Mathf.Min(low.z, at.z));
                    high = new Vector3(Mathf.Max(high.x, at.x), Mathf.Max(high.y, at.y), Mathf.Max(high.z, at.z));
                }
            }
        }
        return (low, high);
    }

    private static bool Overlap((Vector3 Low, Vector3 High) a, (Vector3 Low, Vector3 High) b) =>
        a.Low.x < b.High.x && b.Low.x < a.High.x && a.Low.y < b.High.y && b.Low.y < a.High.y && a.Low.z < b.High.z && b.Low.z < a.High.z;

    private static void Choosing()
    {
        int Choose(string free, int now, bool isInUse) => TerminalRules.ChoosePlace(free.Length, now, isInUse, i => free[i] == '1');
        Check("terminals: the best place first", Choose("111", -1, false) == 0);
        Check("terminals: something built there sends it to the next one", Choose("011", 0, true) == 1 && Choose("001", 0, true) == 2);
        Check("terminals: it doesn't jump back while it can stay", Choose("111", 1, true) == 1 && Choose("101", 2, true) == 2);
        Check("terminals: but goes back when it has to leave the spare one", Choose("101", 1, true) == 0);
        Check("terminals: nowhere when everything is taken", Choose("000", 0, true) == -1 && Choose("00", -1, false) == -1);
        Check("terminals: and comes back once there is room again", Choose("010", -1, false) == 1);
    }

    private static void Awake()
    {
        const float No = float.MaxValue;
        Check("terminals: none is on while you are far away", TerminalRules.Live(-1, new[] { 5f, 9f, No }) == -1);
        Check("terminals: the nearest one goes on", TerminalRules.Live(-1, new[] { 5f, 1.4f, 2.5f }) == 1);
        Check("terminals: it stays on a little longer than it takes to wake it", TerminalRules.Live(1, new[] { No, 2.9f, No }) == 1 && TerminalRules.Live(-1, new[] { No, 2.9f, No }) == -1
            && TerminalRules.Live(1, new[] { No, 3.3f, No }) == -1);
        Check("terminals: another one has to be clearly nearer", TerminalRules.Live(0, new[] { 1.5f, 1.3f, No }) == 0 && TerminalRules.Live(0, new[] { 1.8f, 1.3f, No }) == 1);
        Check("terminals: one that went away isn't on", TerminalRules.Live(0, new[] { No, No, No }) == -1 && TerminalRules.Live(0, new[] { No, 1f, No }) == 1);

        // Standing in the middle between two of them and swaying.
        int live = -1, changes = 0;
        for (int i = 0; i < 1000; i++)
        {
            float sway = 0.15f * (float)Math.Sin(i * 0.3);
            int next = TerminalRules.Live(live, new[] { 2f + sway, 2f - sway, No });
            changes += next != live ? 1 : 0;
            live = next;
        }
        Check("terminals: between two of them the page doesn't go back and forth", changes == 1, $"{changes} changes");

        // From where one can touch it the page has to be there, and the game's pointer reaches 2 m.
        Check("terminals: it is on before one can touch it or point at it", TerminalRules.WakesAt > 2.2f && TerminalRules.SleepsAt > TerminalRules.WakesAt + 0.3f);

        TerminalPlace low = TerminalRules.Places[0][0], high = TerminalRules.Places[1][0];
        Check("terminals: the one below isn't drawn while you walk about above", !TerminalRules.IsInSight(new Vector3(0f, 0.7f, -8f), low.Middle)
            && TerminalRules.IsInSight(new Vector3(0f, -4.5f, -8f), low.Middle) && TerminalRules.IsInSight(new Vector3(0f, 0.7f, -8f), high.Middle));
        Check("terminals: but it is when you look down right above it", TerminalRules.IsInSight(new Vector3(0f, 0.9f, -16f), low.Middle));
        Check("terminals: nor is any from the engine room", !TerminalRules.IsInSight(new Vector3(0f, 0.7f, 6f), high.Middle));
    }

    private static void Lights()
    {
        Color ready = TerminalRules.Ring(0.5f, false, 3f), near = TerminalRules.Ring(0.92f, false, 3f), full = TerminalRules.Ring(1f, false, 3f);
        Check("terminals: the button's light is white, amber when it gets tight, and red when all is full", ready.r > 0.8f && ready.b > 0.95f && near.r > 0.95f && near.b < 0.5f
            && near.g > 0.6f && full.r > 0.95f && full.g < 0.5f);
        float[] blue = Enumerable.Range(0, 200).Select(i => TerminalRules.Ring(1f, true, i * 0.02f).b).ToArray();
        Check("terminals: and breathes in blue while things are moved", blue.Min() is > 0.3f and < 0.5f && blue.Max() > 0.95f && TerminalRules.Ring(1f, true, 0f).r < 0.3f);
        Check("terminals: the button goes in as far as the finger does, and stops", TerminalRules.Pushed(-0.01f) == 0f && TerminalRules.Pushed(0.004f) == 0.004f
            && TerminalRules.Pushed(0.03f) == TerminalRules.ButtonIn && TerminalRules.Pushed(0.09f) == 0f);
    }

    // ---------- The page ----------

    private static IEnumerable<(string Name, Spot Spot)> Targets()
    {
        for (int i = 0; i < TerminalRules.Tabs; i++)
        {
            yield return ("tab " + TerminalRules.TabName(i), TerminalRules.Tab(i));
        }
        for (int i = 0; i < TerminalRules.PerPage; i++)
        {
            yield return ("tile " + i, TerminalRules.Tile(i));
        }
        yield return ("take 1", TerminalRules.TakeOne);
        yield return ("take 5", TerminalRules.TakeFive);
        yield return ("put back", TerminalRules.PutBack);
        yield return ("keep", TerminalRules.Keep);
        yield return ("where", TerminalRules.Where);
        yield return ("undo", TerminalRules.Undo);
        yield return ("parts", TerminalRules.Parts);
        yield return ("before", TerminalRules.Before);
        yield return ("next", TerminalRules.Next);
    }

    private static void Layout()
    {
        var targets = Targets().ToList();
        string small = string.Join(", ", targets.Where(t => t.Spot.Height * Unit < 0.0699f || t.Spot.Width * Unit < 0.0699f).Select(t => t.Name));
        Check("terminals: every button is at least 7 cm high and wide", small.Length == 0, small);

        var all = targets.Concat(new[] { ("title", TerminalRules.Title), ("detail", TerminalRules.Detail), ("foot", TerminalRules.Foot) }).ToList();
        string close = string.Join(", ", from a in Enumerable.Range(0, all.Count) from b in Enumerable.Range(a + 1, all.Count - a - 1)
                                         where all[a].Item1 != "title" && Apart(all[a].Item2, all[b].Item2) < TerminalRules.Gap - 0.01f select $"{all[a].Item1}+{all[b].Item1}");
        Check("terminals: there are 8 mm between any two of them", close.Length == 0 && TerminalRules.Gap * Unit >= 0.008f - 1e-6f, close);
        string outside = string.Join(", ", all.Where(t => Math.Abs(t.Item2.X) + t.Item2.Width / 2f > TerminalRules.Width / 2f - TerminalRules.Margin + 0.01f
            || Math.Abs(t.Item2.Y) + t.Item2.Height / 2f > TerminalRules.Height / 2f - TerminalRules.Margin + 0.01f).Select(t => t.Item1));
        Check("terminals: all of it is clear of the rim", outside.Length == 0, outside);

        // On a tile: the letters stay on it and off the picture.
        var tile = new Spot(0f, 0f, TerminalRules.Tile(0).Width, TerminalRules.Tile(0).Height);
        foreach ((string kind, Spot icon, Spot name) in new[] { ("short", TerminalRules.Icon, TerminalRules.Name), ("long", TerminalRules.SmallIcon, TerminalRules.LongName) })
        {
            Check($"terminals: a tile with a {kind} name has room for everything", IsInside(icon, tile) && IsInside(TerminalRules.Count, tile)
                && IsInside(Letters(name, kind == "long" ? 3 : 2), tile) && Apart(icon, Letters(name, kind == "long" ? 3 : 2)) >= 0f && Apart(icon, TerminalRules.Count) >= 0f);
        }
        Check("terminals: a name has room for two lines, and a long one for three but not for four", TerminalRules.Name.Height > High(2) + 10f && TerminalRules.LongName.Height > High(3) + 10f
            && TerminalRules.LongName.Height < High(4) - 20f);
        Check("terminals: every kind with a tab has its word", Enumerable.Range(0, TerminalRules.Tabs).Select(TerminalRules.TabName)
            .SequenceEqual(new[] { "All", "Raw", "Parts", "Food", "Power", "Tools", "Life", "Build", "Bag" }));

        // The key and the mouth are where the model has them.
        ModelFile file = ModelFile.Read(ModelStock.Load(StoreTerminal.Model));
        ModelFile.Node node = file.Nodes.Single(one => one.Name == "Button");
        ModelFile.Shape key = file.Shapes[node.Shape];
        Spot put = TerminalRules.PutAll, mouth = TerminalRules.Mouth;
        Vector3 low = node.Place + key.Low, high = low + key.Size;
        Check("terminals: the big button is pressed where one sees it", Mathf.Abs((put.X - put.Width / 2f) * Unit - low.x) < 0.003f && Mathf.Abs((put.X + put.Width / 2f) * Unit - high.x) < 0.003f
            && Mathf.Abs((put.Y - put.Height / 2f) * Unit - low.y) < 0.003f && Mathf.Abs((put.Y + put.Height / 2f) * Unit - high.y) < 0.003f
            && Mathf.Abs(node.Place.z + TerminalRules.ButtonOut) < 1e-4f, $"{low} {high}");
        Check("terminals: the mouth of the alcove is too", Mathf.Abs((mouth.X - mouth.Width / 2f) * Unit - 0.465f) < 1e-4f && Mathf.Abs((mouth.X + mouth.Width / 2f) * Unit - 0.685f) < 1e-4f
            && Mathf.Abs((mouth.Y - mouth.Height / 2f) * Unit + 0.120f) < 1e-4f && Mathf.Abs((mouth.Y + mouth.Height / 2f) * Unit - 0.140f) < 1e-4f && Apart(mouth, put) > 100f);
        ModelFile.Node up = file.Nodes.Single(one => one.Name == "ShutterUp");
        Check("terminals: the shutters slide until they are out of the mouth", up.Place.y + file.Shapes[up.Shape].Low.y + TerminalRules.ShutterWay > 0.140f);
    }

    /// <summary>So high are some lines of the game's letters, from the top of the first to the foot of the last one.</summary>
    private static float High(int lines) => TerminalRules.Smallest * (1.185f + (lines - 1) * 1.065f);

    /// <summary>Where the letters themselves are, for their upper and lower eighth of a line is empty.</summary>
    private static Spot Letters(Spot name, int lines) => new(name.X, name.Y, name.Width, High(lines) - TerminalRules.Smallest * 0.25f);

    /// <summary>The free space between two targets, or below 0 where they overlap.</summary>
    private static float Apart(Spot a, Spot b) =>
        Math.Max(Math.Abs(a.X - b.X) - (a.Width + b.Width) / 2f, Math.Abs(a.Y - b.Y) - (a.Height + b.Height) / 2f);

    private static bool IsInside(Spot part, Spot whole) => Math.Abs(part.X - whole.X) + part.Width / 2f <= whole.Width / 2f && Math.Abs(part.Y - whole.Y) + part.Height / 2f <= whole.Height / 2f;

    private static StockRow Row(TechType type, int count, int lockers = 1, int elsewhere = 0, bool isFew = false, StoreKind kind = StoreKind.Raw) =>
        new() { Type = type, Name = type.ToString(), Kind = kind, Count = count, Lockers = lockers, Elsewhere = elsewhere, IsFew = isFew };

    private static void Words()
    {
        Check("terminals: none is a word, and few says so", TerminalRules.CountText(0, true) == "none" && TerminalRules.CountText(2, true).EndsWith("2")
            && TerminalRules.CountText(2, true).Contains("only") && TerminalRules.CountText(143, false) == "143");
        Is("how many there are, and in which", TerminalRules.About(Row(TechType.Titanium, 43, 3), 0, false, null, "\"METAL\""), "43 in 3 lockers\nMost: \"METAL\"");
        Is("one locker is named right away", TerminalRules.About(Row(TechType.Lead, 2), 4, true, null, "\"LEAD\""), "2 in \"LEAD\"\n4 in your bag, kept");
        Is("or not, when nobody named it", TerminalRules.About(Row(TechType.Lead, 2), 4, false, null, null), "2 in one locker\n4 in your bag");
        Is("while it glows it says how far", TerminalRules.About(Row(TechType.Lead, 9, 2), 4, false, "\"A\", 4 m", "\"B\""), "9 in 2 lockers\nNearest: \"A\", 4 m");
        Is("there is only one place to go", TerminalRules.About(Row(TechType.Lead, 9), 0, false, "4 m", null), "9 in one locker\nThere: 4 m");
        Is("what one can't take is told apart", TerminalRules.About(Row(TechType.Lead, 0, 0, 3), 0, false, null, null), "None in the lockers\n3 in vehicle, machine");
        Is("something that was never there", TerminalRules.About(null, 1, false, null, null), "None in the lockers\n1 in your bag");

        Is("all there is", TerminalRules.InAll(0) + TerminalRules.InAll(1) + TerminalRules.InAll(812), "The lockers are empty1 thing812 things");
        Is("and what is short", TerminalRules.Overview(14, new[] { Row(TechType.Quartz, 1), Row(TechType.FilteredWater, 0) }), "in 14 lockers\nFew: water, quartz");
        Is("nothing is", TerminalRules.Overview(1, new StockRow[0]), "in one locker\n");
        StockRow[] few = StockRules.Needs.Select(need => Row(need.Types[0], 0)).ToArray();
        string many = TerminalRules.Overview(0, few);
        Check("terminals: of many it names the first ones and counts the rest", many.StartsWith("Few: water, cured food, ") && many.EndsWith(" more") && many.Length < 70
            && int.Parse(many.Split(' ').Reverse().Skip(1).First()) + many.Count(c => c == ',') + 1 == StockRules.Needs.Length, many);

        Is("parts", TerminalRules.PartsText(0, 0) + "|" + TerminalRules.PartsText(2, 0) + "|" + TerminalRules.PartsText(2, 7), "Get parts|Get parts|Get parts\n(7 missing)");
        var order = new StoreOrder { Kind = OrderKind.PutAll, Wanted = 25, Moved = 12 };
        Is("how far it is", TerminalRules.Progress(order), "Putting away 12 of 25");
        order.Kind = OrderKind.Undo;
        Is("how far it is back", TerminalRules.Progress(order), "Bringing back 12 of 25");
        Check("terminals: what is over at once doesn't flash by", TerminalRules.Progress(new StoreOrder { Kind = OrderKind.Take, Wanted = 1 }) == null);
    }

    private static void Is(string name, string text, string wanted) => Check("terminals: says " + name, text == wanted, text);

    private static void Finding()
    {
        Is("where the nearest one is", TerminalRules.Nearest(4.2f, 0.3f, null), "4 m");
        Is("on which deck, with the label", TerminalRules.Nearest(7.6f, 5.2f, "\"Metal\"") + "|" + TerminalRules.Nearest(0.2f, -5.2f, ""), "\"Metal\", 8 m, one deck up|1 m, one deck down");
        Check("lockers: one on this deck is nearer than one right below the floor", StoreRules.Walk(7f, 0.5f) < StoreRules.Walk(5f, -5f));
        Check("lockers: pages", StoreRules.Pages(0, 10) == 1 && StoreRules.Pages(10, 10) == 1 && StoreRules.Pages(11, 10) == 2);
        Check("lockers: turning pages goes round", StoreRules.Turn(2, 1, 3) == 0 && StoreRules.Turn(0, -1, 3) == 2 && StoreRules.Turn(0, 1, 1) == 0);
    }

    private static string Names(PageOrder order) => string.Join(" ", order.Rows.Select(row => $"{row.Type}{row.Count}"));

    private static void Order()
    {
        StockRow lead = Row(TechType.Lead, 3), gold = Row(TechType.Gold, 2), wire = Row(TechType.WiringKit, 1, kind: StoreKind.Parts), salt = Row(TechType.Salt, 1);
        var all = new List<StockRow> { gold, lead, wire };
        var order = new PageOrder();
        order.Open((int)StoreKind.Raw, all);
        Check("terminals: a tab shows its kind", Names(order) == "Gold2 Lead3", Names(order));
        gold.Count = 0;
        salt.Kind = StoreKind.Raw;
        all.Insert(0, salt);
        order.Follow(all);
        Check("terminals: nothing changes its place: what ran out stays, and what is new comes last", Names(order) == "Gold0 Lead3 Salt1", Names(order));
        order.Follow(all);
        Check("terminals: and only once", Names(order) == "Gold0 Lead3 Salt1", Names(order));
        order.Open((int)StoreKind.Raw, all);
        Check("terminals: a tab sorts it anew", Names(order) == "Salt1 Lead3", Names(order));

        StockRow water = Row(TechType.FilteredWater, 0, 0, isFew: true, kind: StoreKind.Food), big = Row(TechType.BigFilteredWater, 0, 0, isFew: true, kind: StoreKind.Food);
        order.Open(0, new[] { water, big, lead });
        Check("terminals: what one always needs is there with none, but only one sort of it", Names(order) == "FilteredWater0 Lead3", Names(order));

        order.Open(TerminalRules.BagTab, new[] { Row(TechType.Knife, 1, kind: StoreKind.Tools), Row(TechType.Lead, 2) });
        order.Follow(new[] { Row(TechType.Lead, 1) });
        Check("terminals: what has left your bag stays on its page with none", Names(order) == "Knife0 Lead1", Names(order));

        // Whatever happens in the lockers, no tile moves.
        var random = new System.Random(7);
        TechType[] types = { TechType.Lead, TechType.Gold, TechType.Salt, TechType.Quartz, TechType.Copper, TechType.Silver, TechType.Diamond };
        bool isCalm = true;
        for (int round = 0; round < 300 && isCalm; round++)
        {
            StockRow[] Any() => types.Where(_ => random.Next(3) > 0).OrderBy(type => type).Select(type => Row(type, random.Next(3))).ToArray();
            order.Open(0, Any());
            for (int i = 0; i < 12 && isCalm; i++)
            {
                TechType[] before = order.Rows.Select(row => row.Type).ToArray();
                StockRow[] now = Any();
                order.Follow(now);
                isCalm = order.Rows.Take(before.Length).Select(row => row.Type).SequenceEqual(before) && order.Rows.Select(row => row.Type).Distinct().Count() == order.Rows.Count
                    && order.Rows.All(row => row.Count == (now.FirstOrDefault(one => one.Type == row.Type)?.Count ?? 0)) && now.All(one => one.Count == 0 || order.Rows.Contains(one));
            }
        }
        Check("terminals: whatever comes and goes, no tile changes its place or shows a wrong number", isCalm);
    }

    // ---------- The alcove ----------

    private const float Frame = 1f / 72f;

    private static void Door()
    {
        var door = new AlcoveDoor();
        Check("alcove: it is closed and stays so", !door.Step(false, 5f) && door.Open == 0f && !door.Step(false, 5f));
        int sounds = 0;
        float opens = 0f;
        for (; door.Open < 1f && opens < 5f; opens += Frame)
        {
            sounds += door.Step(true, Frame) ? 1 : 0;
        }
        Check("alcove: the shutters open in a third of a second, with one sound", opens is > 0.3f and < 0.4f && sounds == 1, $"{opens:F2} s, {sounds}");
        float closes = 0f;
        for (; door.Open > 0f && closes < 20f; closes += Frame)
        {
            sounds += door.Step(false, Frame) ? 1 : 0;
        }
        Check("alcove: they close 4 seconds after the last need, with one more", closes is > 4.2f and < 4.5f && sounds == 2, $"{closes:F2} s, {sounds}");
        for (int i = 0; i < 1000; i++)
        {
            sounds += door.Step(i / 100 % 2 == 0, Frame) ? 1 : 0; // Another tile every other second.
        }
        Check("alcove: and don't clap while you look through the list", sounds == 3, $"{sounds}");
    }

    private static readonly object Thing = new(), Other = new();

    /// <summary>One hand and what it felt. Every letter is a tenth of a second.</summary>
    /// <param name="hand">. is empty and x or y holds something, outside; - is empty and X or Y holds something, inside.</param>
    /// <param name="grip">1 is closed.</param>
    private static string Play(string hand, string grip = null, bool rests = true)
    {
        var rules = new AlcoveHand();
        string felt = "";
        float now = 10f;
        for (int i = 0; i < hand.Length * 7; i++, now += 0.1f / 7f)
        {
            char at = hand[i / 7];
            object thing = char.ToLowerInvariant(at) switch { 'x' => Thing, 'y' => Other, _ => null };
            AlcoveHand.Says says = rules.Step(thing, at is '-' or 'X' or 'Y', rests, grip != null && grip[i / 7] == '1', now);
            felt += says switch { AlcoveHand.Says.Put => "P", AlcoveHand.Says.Soon => "s", _ => "" };
        }
        return felt;
    }

    private static void Hands()
    {
        void Feels(string what, string felt, string wanted) => Check("alcove: " + what, felt == wanted, felt);
        Feels("something held in there is put away, after two warnings", Play("xxxXXXXXXXXXXXX"), "ssP");
        Feels("passing through does nothing", Play("xxxXXxxxXXxxx"), "");
        Feels("nor does turning back after the first warning", Play("xxxXXXxxxXXXxxx"), "ss");
        Feels("letting go in there puts it away at once", Play("xxxXXXXX", "11111000"), "P");
        Feels("a tool isn't put away by resting it there", Play("xxxXXXXXXXXXXXXXXXXXXXX", null, rests: false), "");
        Feels("but by letting go of it", Play("xxxXXXXXX", "111111000", rests: false), "P");
        Feels("what was just taken out isn't put back by itself", Play("...---XXXXXXXXXXXXXXXX", "0001000000000000000000"), "");
        Feels("nor when it comes just as the grip opens again", Play("...---XXXXXXXXXXXXXXXX", "0001110000000000000000"), "");
        Feels("nor after a tap on the grip", Play("...---XXXXXXXXXXX", "00000110000000000"), "");
        Feels("but by letting go of it in there", Play("...---XXXXXXXXXXX", "00001111111100000"), "P");
        Feels("and when it was out for a moment and comes back", Play("--XXXXxxxXXXXXXXXXX"), "ssP");
        Feels("the next thing in the same hand counts anew", Play("xxXXXXXXXXXyyYYYYYYYYYY"), "ssPssP");
        Feels("something given to the hand while it is in there isn't put away", Play("----YYYYYYYYYYYYYYY"), "");
        var full = new AlcoveHand();
        full.Step(Thing, false, true, false, 0f);
        full.Step(Thing, true, true, false, 0.1f);
        full.Done();
        Check("alcove: what was put away in another way isn't put away twice", Enumerable.Range(1, 50).All(i => full.Step(Thing, true, true, i % 9 > 4, 0.1f + i * 0.1f) == AlcoveHand.Says.Nothing));
        var lost = new AlcoveHand();
        lost.Step(Thing, false, true, true, 0f);
        lost.Step(Thing, true, true, true, 0.5f);
        lost.Lost();
        Check("alcove: a hand that comes back into sight inside with an open grip puts nothing away", Enumerable.Range(0, 50).All(i => lost.Step(Thing, true, true, false, 1f + i * 0.1f) == AlcoveHand.Says.Nothing));
    }

    /// <summary>Hands that do anything at all: each stay in the alcove ends with one thing put away at most, and never by itself with what came out of it.</summary>
    private static void AnyHands()
    {
        var random = new System.Random(11);
        int puts = 0, twice = 0, byItself = 0, early = 0;
        for (int round = 0; round < 400; round++)
        {
            var rules = new AlcoveHand();
            object thing = null;
            bool isInside = false, isClosed = false, cameFromOutside = false, isPut = false;
            float now = 0f, inSince = 0f, closedAt = -10f;
            for (int i = 0; i < 1500; i++, now += Frame)
            {
                bool wasInside = isInside, wasClosed = isClosed;
                object before = thing;
                isInside = random.Next(60) == 0 ? !isInside : isInside;
                isClosed = random.Next(25) == 0 ? !isClosed : isClosed;
                thing = random.Next(80) == 0 ? (thing == null ? new object() : null) : thing;
                if (thing != before || isInside != wasInside)
                {
                    cameFromOutside = isInside && thing != null && (thing == before ? !wasInside : false);
                    inSince = now;
                    isPut = false;
                }
                closedAt = isClosed && !wasClosed ? now : closedAt;
                AlcoveHand.Says says = rules.Step(thing, isInside, true, isClosed, now);
                if (says != AlcoveHand.Says.Put)
                {
                    continue;
                }
                bool letGo = wasClosed && !isClosed;
                puts++;
                twice += isPut || thing == null || !isInside ? 1 : 0;
                byItself += !letGo && !cameFromOutside ? 1 : 0;
                bool hasRested = cameFromOutside && now - inSince >= AlcoveHand.Rests - 1e-3f;
                early += hasRested || (letGo && now - closedAt >= AlcoveHand.Tap - 1e-3f) ? 0 : 1;
                isPut = true;
            }
        }
        Check("alcove: whatever hands do, nothing is put away twice", puts > 500 && twice == 0, $"{puts} put away, {twice} twice");
        Check("alcove: or by itself when it came out of there", byItself == 0, $"{byItself}");
        Check("alcove: or before its time", early == 0, $"{early}");
    }

    private static void Sizes()
    {
        float bottle = TerminalRules.Fit(new Vector3(0.08f, 0.2f, 0.08f), out Vector3 up);
        Check("alcove: a bottle gets as small as it has to", up.y == 1f && bottle is > 0.84f and < 0.86f, $"{bottle:F2}");
        Check("alcove: a small thing isn't blown up", TerminalRules.Fit(new Vector3(0.03f, 0.02f, 0.05f), out up) == 1f && up.y == 1f);
        float knife = TerminalRules.Fit(new Vector3(0.05f, 0.04f, 0.32f), out up);
        Check("alcove: a knife stands on its end", up.z == 1f && knife > 0.5f, $"{knife:F2} {up}");
        Check("alcove: something that wouldn't get much larger on its end stays as it is", TerminalRules.Fit(new Vector3(0.3f, 0.2f, 0.3f), out up) > 0f && up.y == 1f);
        Check("alcove: something without a size does no harm", TerminalRules.Fit(Vector3.zero, out _) == 1f);
        var random = new System.Random(3);
        bool fits = true;
        for (int i = 0; i < 5000; i++)
        {
            var size = new Vector3((float)Math.Pow(10, random.NextDouble() * 3 - 2.3), (float)Math.Pow(10, random.NextDouble() * 3 - 2.3), (float)Math.Pow(10, random.NextDouble() * 3 - 2.3));
            float scale = TerminalRules.Fit(size, out up);
            float high = Vector3.Dot(size, up), a = up.x > 0.5f ? size.y : size.x, b = up.z > 0.5f ? size.y : size.z;
            fits &= scale is > 0f and <= 1f && high * scale <= TerminalRules.High + 1e-4f && Math.Sqrt(a * a + b * b) * scale <= TerminalRules.Wide + 1e-4f;
        }
        Check("alcove: nothing touches it while it turns", fits && TerminalRules.Wide <= 0.13f && TerminalRules.High <= 0.17f);
    }

    private static void InTheAlcove()
    {
        const float Front = 0.05f;
        Check("alcove: a hand in the middle of it is in it", TerminalRules.IsInAlcove(TerminalRules.InAlcove, Front, false) && TerminalRules.IsInAlcove(new Vector3(0.575f, 0f, -0.04f), Front, false));
        Check("alcove: a hand on the screen or on the big button isn't", !TerminalRules.IsInAlcove(new Vector3(0.40f, 0f, -0.02f), Front, true)
            && !TerminalRules.IsInAlcove(new Vector3(0.575f, -0.34f, -0.03f), Front, true));
        Check("alcove: a hand that trembles at its edge stays in", !TerminalRules.IsInAlcove(new Vector3(0.575f, 0f, -0.06f), Front, false) && TerminalRules.IsInAlcove(new Vector3(0.575f, 0f, -0.06f), Front, true)
            && !TerminalRules.IsInAlcove(new Vector3(0.575f, 0f, -0.09f), Front, true));

        // A finger on the lowest row of tiles or on Take 5 leaves the palm of that hand outside.
        Vector3 finger = new((TerminalRules.TakeFive.X + 170f) * Unit, TerminalRules.TakeFive.Y * Unit, 0f);
        Check("alcove: a finger on the button beside it doesn't bring the palm into it", !TerminalRules.IsInAlcove(finger + new Vector3(0.05f, -0.02f, -0.09f), Front, true));
    }

    // ---------- Things taken and put by hand ----------

    private static void ByHand()
    {
        var world = new SimWorld();
        var worker = new StoreWorker(world);
        var locker = new SimShelf { Room = 30 };
        world.Shelves.Add(locker);
        SimThing[] batteries = Enumerable.Range(1, 4).Select(i => new SimThing { Type = TechType.Battery, Worth = i * 10f }).ToArray();
        batteries.ToList().ForEach(locker.Add);
        StoreOrder Done(StoreOrder order)
        {
            for (int i = 0; i < 500 && !order.IsDone; i++)
            {
                worker.Tick(Frame);
            }
            return order;
        }
        StoreOrder take = Done(worker.Take(TechType.Battery, 1));
        Check("alcove: the hand gets the very thing that came out", take.IsDone && ReferenceEquals(take.Last, batteries[3]) && world.MyBag.Has(take.Last));
        batteries[3].InUse = true;
        Done(worker.Take(TechType.Battery, 1));
        StoreOrder put = Done(worker.PutThis(batteries[3], TechType.Battery));
        Check("alcove: the very thing in the hand is put away, though another one is emptier", put.IsDone && put.Moved == 1 && locker.Has(batteries[3]) && world.MyBag.Has(batteries[2]), put.Text);
        Check("alcove: a second time there is nothing to put away", Done(worker.PutThis(batteries[3], TechType.Battery)).Moved == 0 && locker.Things.Count == 3);
        locker.Room = 3;
        locker.IsStale = true;
        put = Done(worker.PutThis(batteries[2], TechType.Battery));
        Check("alcove: when the lockers are full it stays in the hand", put.IsDone && put.Moved == 0 && put.Why == StopWhy.StoresFull && world.MyBag.Has(batteries[2]), put.Text);
        Check("alcove: nothing was taken out for nothing", Done(worker.Take(TechType.Lead, 1)).Last == null);
        locker.Room = 30;
        world.MyBag.Room = 1;
        world.MyBag.IsStale = true;
        take = Done(worker.Take(TechType.Battery, 1));
        Check("alcove: with a full bag nothing comes into the hand", take.IsDone && take.Moved == 0 && take.Last == null && take.Why == StopWhy.BagFull, take.Text);

        // Taken and put away again a thousand times, by two hands at once: nothing is lost or doubled.
        world.MyBag.Room = 48;
        world.MyBag.IsStale = true;
        var random = new System.Random(5);
        var hands = new object[2];
        for (int i = 0; i < 1000; i++)
        {
            int hand = random.Next(2);
            if (hands[hand] == null)
            {
                hands[hand] = Done(worker.Take(TechType.Battery, 1)).Last;
            }
            else
            {
                worker.PutThis(hands[hand], TechType.Battery);
                hands[hand] = null;
            }
            worker.Tick(random.Next(3) * Frame);
        }
        Done(worker.Take(TechType.Lead, 1));
        for (int i = 0; i < 100; i++)
        {
            worker.Tick(Frame);
        }
        Check("alcove: a thousand things in and out, and all four are still there", world.MyBag.Things.Concat(locker.Things).OrderBy(thing => thing.Worth).SequenceEqual(batteries)
            && hands.All(held => held == null || world.MyBag.Has(held)), $"{world.MyBag.Things.Count} + {locker.Things.Count}");
    }

    /// <summary>What sits in a hand keeps every other thing out of it, and only the alcove may ask for it. And your friend's life comes before a bottle.</summary>
    private static void Desk()
    {
        Type[] all = typeof(Grab).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(Grab)) && !type.IsAbstract).ToArray();
        string[] own = all.Where(type => type.GetProperty(nameof(Grab.WithThingInHand)).DeclaringType != typeof(Grab)).Select(type => type.DeclaringType?.Name).ToArray();
        // The fist around the thing itself takes one too (see ThrowHands), but only when nothing else is there.
        Check("alcove: of all things one can grip, only it and a friend who has passed out take a hand with a thing in it",
            all.Length > 8 && own.OrderBy(name => name).SequenceEqual(new[] { nameof(AlcoveHands), nameof(FriendHold), nameof(ThrowHands) }), $"{all.Length}: {string.Join(" ", own)}");
        Check("alcove: and it comes before the fist around that thing", all.Where(type => type.DeclaringType == typeof(ThrowHands))
            .All(type => ((Grab)Activator.CreateInstance(type, true)).Rank < HandDesk.Body));
    }

    private static void Wiring()
    {
        List<string> Calls(Type type, string method) => WiringTests.Calls(WiringTests.Of(type, method)).Select(one => one.DeclaringType?.Name + "." + one.Name).ToList();
        List<string> tick = Calls(typeof(StoreTerminals), "Tick");
        Check("terminals: the page is written before the hands move and the lights follow", tick.IndexOf("StorePage.Tick") > tick.IndexOf("StoreTerminals.FindLive")
            && tick.IndexOf("StorePage.Tick") < tick.IndexOf("AlcoveHands.Tick") && tick.IndexOf("AlcoveHands.Tick") < tick.IndexOf("StoreTerminals.Show"), string.Join(" ", tick));
        List<string> reset = Calls(typeof(StoreTerminals), "Reset");
        Check("terminals: leaving the ship takes all of it down", new[] { "AlcoveHands.Reset", "StorePage.Reset", "StoreTerminal.Remove" }.All(reset.Contains) && Calls(typeof(StorePage), "Reset").Contains("LockerGlow.Remove"));
        Check("alcove: putting something in moves this very thing", Calls(typeof(AlcoveHands), "PutIn").Contains("StoreNet.PutThis") && !Calls(typeof(AlcoveHands), "PutIn").Contains("InHand.PutAway"));
        Check("alcove: the thing is only put into a hand once it is in the bag", Calls(typeof(AlcoveHands), "Arrive") is var arrive && arrive.IndexOf("HandCarry.InBag") < arrive.IndexOf("InHand.PutBest")
            && arrive.Contains("HandCarry.InBag"));

        // The laser of a hand in the alcove points into it as well. Grip and trigger together would take two.
        var hands = (Array)typeof(AlcoveHands).GetField("Hands", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        object right = hands.GetValue(1);
        right.GetType().GetField("IsThere").SetValue(right, true);
        bool wasThere = AlcoveHands.IsHandThere;
        AlcoveHands.Reset();
        bool asksFirst = typeof(StorePage).GetNestedTypes(BindingFlags.NonPublic).SelectMany(type => type.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Any(method => WiringTests.Calls(method).Any(one => one.Name == "get_IsHandThere"));
        Check("alcove: while a hand is in there the laser takes nothing out", wasThere && !AlcoveHands.IsHandThere && asksFirst, $"{wasThere} {AlcoveHands.IsHandThere} {asksFirst}");
    }
}
