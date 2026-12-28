using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HundoBuddy;
using HundoBuddy.Art;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The decisions and sums behind the Seaglide's map, torch and lamps.</summary>
internal static class GlideMapTests
{
    public static void Run()
    {
        Buttons();
        Holding();
        Wiring();
        OutOfTheWay();
        GroundPieces();
        Depth();
        SolidCopy();
        Places();
        Texts();
        Motion();
        Lamps();
        FiguresOnMaps();
        TurnsToYou();
    }

    private static void Buttons()
    {
        Check("glide map: A was meant for an item, also when it has just gone into your bag",
            GlideMapRules.IsForA(true, false) && GlideMapRules.IsForA(false, true));
        Check("glide map: A isn't meant for an item that can't be taken", !GlideMapRules.IsForA(false, false));
        Check("glide map: friends see the clear map too, for which the game's own is off", GlideMapRules.IsOpen(true, true, false));
        Check("glide map: friends don't see a map that is closed", !GlideMapRules.IsOpen(true, false, true) && !GlideMapRules.IsOpen(false, true, false));
        Check("glide map: without ours, friends see the game's", GlideMapRules.IsOpen(false, false, true));
        Check("glide map: a new battery lights the torch only if it was on",
            GlideMapRules.Relights(true, true) && !GlideMapRules.Relights(true, false));
        Check("glide map: a Seaglide in nobody's hand never lights itself", !GlideMapRules.Relights(false, true));
        Check("glide map: it shows under water, with power, outside", GlideMapRules.CanShow(true, false, 0f));
        Check("glide map: not without power or aboard", !GlideMapRules.CanShow(false, false, 0f) && !GlideMapRules.CanShow(true, true, 0f));
        Check("glide map: a wave doesn't close it, surfacing does", GlideMapRules.CanShow(true, false, 0.5f) && !GlideMapRules.CanShow(true, false, 1f));
    }

    // Presses a button and says what came out of it, frame by frame.
    private static string Press(GlideButton button, float from, float seconds, float frame = 1f / 72f, float busyFrom = 1000f)
    {
        var steps = new List<GlideButton.Step>();
        for (int i = 0; i * frame < seconds; i++)
        {
            steps.Add(button.Update(from + i * frame, true, i * frame < busyFrom));
        }
        steps.Add(button.Update(from + seconds, false, seconds < busyFrom));
        steps.RemoveAll(s => s == GlideButton.Step.None);
        return string.Join(" ", steps);
    }

    private static void Holding()
    {
        var button = new GlideButton();
        Check("glide map: a short press is one short press", Press(button, 10f, 0.2f) == "Short");
        Check("glide map: holding is one long press, however long, and nothing on letting go", Press(button, 11f, 0.7f) == "Long" && Press(button, 13f, 5f) == "Long");
        Check("glide map: it is felt while A is still down", button.Update(20f, true, true) == GlideButton.Step.None
            && button.Update(20.44f, true, true) == GlideButton.Step.None && button.Update(20.46f, true, true) == GlideButton.Step.Long
            && button.Update(20.5f, false, true) == GlideButton.Step.None);
        Check("glide map: the same with slow frames", Press(button, 25f, 0.2f, 1f / 30f) == "Short" && Press(button, 27f, 0.7f, 1f / 30f) == "Long");
        Check("glide map: a tap during a hitch is still a tap", button.Update(30f, true, true) == GlideButton.Step.None
            && button.Update(30.8f, false, true) == GlideButton.Step.Short);
        Check("glide map: opening the PDA in between cancels it", Press(button, 40f, 0.3f, busyFrom: 0.1f) == "" && Press(button, 42f, 2f, busyFrom: 0.1f) == "");
        Check("glide map: letting go twice is nothing", button.Update(50f, false, true) == GlideButton.Step.None);

        button.Update(60f, true, true);
        button.Forget(); // The Seaglide is put away while A is down, and drawn again much later.
        Check("glide map: a press from before doesn't switch it when you draw the Seaglide", button.Update(70f, false, true) == GlideButton.Step.None);
        Check("glide map: and the next press counts", Press(button, 71f, 0.1f) == "Short");
        button.Forget();
        Check("glide map: A that is held while you draw it does nothing, however long", Press(button, 80f, 2f) == "");
        Check("glide map: after letting go, A counts again", Press(button, 83f, 0.1f) == "Short");
    }

    /// <summary>What needs the running game is at least asked, and in the right order.</summary>
    private static void Wiring()
    {
        List<MethodInfo> hand = Calls(typeof(GlideMap), "HandUpdate_Postfix"), map = Calls(typeof(GlideMap), "MapUpdate_Prefix");
        Check("glide map: only an A that ButtonReferee leaves to the tool counts", Before(hand, "GetButtonHeld", "Update")
            && !hand.Any(m => m.DeclaringType == typeof(HelmInput)));
        Check("glide map: what A has just taken counts as pointed at", Calls(typeof(GlideMap), "PointedAt").Any(m => m.Name == "IsForA"));
        Check("glide map: another tool in your hand forgets the press",
            Calls(typeof(GlideMap), "LookInHand").Contains(AccessTools.Method(typeof(GlideButton), "Forget")));
        Check("glide map: a friend's Seaglide is left to one owner", Before(map, "ShowsMapOf", "Show") && Before(map, "ShowsMapOf", "ShowGameMap"));
        Check("glide map: friends are told by the map you see", Calls(typeof(GlideTogether), "State").Contains(AccessTools.Method(typeof(GlideMap), "IsOpen")));
    }

    private static List<MethodInfo> Calls(Type type, string method) =>
        PatchProcessor.GetOriginalInstructions(AccessTools.Method(type, method)).Select(i => i.operand).OfType<MethodInfo>().ToList();

    private static bool Before(List<MethodInfo> calls, string first, string then)
    {
        int at = calls.FindIndex(m => m.Name == first);
        return at >= 0 && at < calls.FindIndex(m => m.Name == then);
    }

    private static void OutOfTheWay()
    {
        const float Radius = 0.16f, Free = 0.16f;
        float Degrees(Vector3 a, Vector3 b) => Mathf.Acos(Mathf.Clamp(Vector3.Dot(a.normalized, b.normalized), -1f, 1f)) * Mathf.Rad2Deg;
        float least = float.MaxValue, highest = float.MinValue, leap = 0f, moved = 0f;
        foreach (float up in new[] { -60f, -30f, 0f, 20f, 50f })
        {
            var ahead = new Vector3(0f, Mathf.Sin(up * Mathf.Deg2Rad), Mathf.Cos(up * Mathf.Deg2Rad));
            Vector3 before = Vector3.zero;
            for (float height = -0.7f; height <= 0.3f; height += 0.01f) // The hand goes up, from the lap to over the eyes.
            {
                var hand = new Vector3(0.02f, height, 0.6f);
                Vector3 place = GlideMapRules.OutOfTheWay(hand, ahead, Radius, Free);
                float along = Vector3.Dot(place, ahead);
                if (along > 0.3f) // Nearer than that it is pushed away from your eyes anyway.
                {
                    Vector3 below = Vector3.down + ahead * ahead.y;
                    least = Math.Min(least, Degrees(place, ahead) - Mathf.Atan2(Radius, along) * Mathf.Rad2Deg);
                    highest = Math.Max(highest, Vector3.Dot(place - ahead * along, -below));
                }
                leap = before != Vector3.zero ? Math.Max(leap, (place - before).magnitude) : leap;
                moved = up == 0f && height < -0.28f ? Math.Max(moved, (place - hand).magnitude) : moved;
                before = place;
            }
        }
        Check("glide map: it leaves the way ahead free, wherever the hand is", least > 5f && highest < 0f, $"{least:0.0} degrees");
        Check("glide map: low enough, it stays at the hand, and it never leaps", moved == 0f && leap < 0.05f, $"{leap:0.000} m");
        Vector3 behind = new(0.1f, -0.2f, -0.4f), beside = new(0.7f, 0f, 0.5f);
        Check("glide map: beside you or behind you it isn't in the way", GlideMapRules.OutOfTheWay(behind, Vector3.forward, Radius, Free) == behind
            && GlideMapRules.OutOfTheWay(beside, Vector3.forward, Radius, Free) == beside);
        Vector3 east = Vector3.right;
        Check("glide map: it is held out the way you go, and never freezes while you look somewhere",
            GlideMapRules.Heading(new Vector3(0.6f, 0.8f, 0f), Vector3.forward, Vector3.back) == east
            && GlideMapRules.Heading(new Vector3(0.1f, -0.99f, 0f), new Vector3(0.7f, -0.7f, 0f), Vector3.back) == east
            && GlideMapRules.Heading(Vector3.down, Vector3.down, east) == east && GlideMapRules.Heading(Vector3.zero, east, Vector3.back) == east);
    }

    private static void GroundPieces()
    {
        Check("glide map: over a small hole the last depth still counts", !GlideMapRules.IsPastGuessing(new Vector3(20f, -300f, 20f)));
        Check("glide map: beyond the edge of the world there is no depth", GlideMapRules.IsPastGuessing(new Vector3(0f, 0f, 60f)));
        Check("glide map: pieces are 128 metres", GlideMapRules.ChunkAt(0f) == 0 && GlideMapRules.ChunkAt(127.9f) == 0
                                                  && GlideMapRules.ChunkAt(128f) == 1 && GlideMapRules.ChunkAt(-0.1f) == -1);
        Check("glide map: the gap to a piece", GlideMapRules.Gap(100f, 0) == 0f && Math.Abs(GlideMapRules.Gap(100f, 1) - 28f) < 0.001f
                                              && Math.Abs(GlideMapRules.Gap(300f, 1) - 44f) < 0.001f);
        var middle = new Vector3(1000f, 1500f, 1000f); // In piece 7, 11, 7.
        Check("glide map: the piece you are in is in sight", GlideMapRules.InSight(middle, new Int3(7, 11, 7), 150f, 0f));
        Check("glide map: up and down it ends sooner than sideways",
            GlideMapRules.InSight(middle, new Int3(8, 11, 7), 110f, 0f) && GlideMapRules.InSight(middle, new Int3(6, 11, 7), 110f, 0f)
            && !GlideMapRules.InSight(middle, new Int3(7, 10, 7), 110f, 0f));
        Check("glide map: far pieces aren't", !GlideMapRules.InSight(middle, new Int3(9, 11, 7), 150f, 0f)
                                              && !GlideMapRules.InSight(middle, new Int3(8, 11, 8), 30f, 0f));
    }

    // A floor of one unit squares from 0 to 32 whose height is a slope, as one of the game's pieces.
    private static void Floor(float height, float slope, List<Vector3> corners, List<ushort> triangles)
    {
        int first = corners.Count;
        for (int z = 0; z <= 32; z++)
        {
            for (int x = 0; x <= 32; x++)
            {
                corners.Add(new Vector3(x, height + slope * x, z));
            }
        }
        for (int z = 0; z < 32; z++)
        {
            for (int x = 0; x < 32; x++)
            {
                int at = first + z * 33 + x;
                foreach (int corner in new[] { at, at + 33, at + 1, at + 1, at + 33, at + 34 })
                {
                    triangles.Add((ushort)corner);
                }
            }
        }
    }

    private static void Depth()
    {
        var corners = new List<Vector3>();
        var triangles = new List<ushort>();
        Floor(4f, 0.25f, corners, triangles);
        float ground = float.NegativeInfinity;
        bool roof = false;
        GlideMapRules.Under(corners, triangles, new Vector3(10.3f, 20f, 7.7f), ref ground, ref roof);
        Check("glide map: the ground under you is found, on a slope", Math.Abs(ground - (4f + 0.25f * 10.3f)) < 0.001f && !roof, $"{ground}");

        Floor(12f, 0f, corners, triangles); // A shelf above it.
        ground = float.NegativeInfinity;
        GlideMapRules.Under(corners, triangles, new Vector3(10.3f, 9f, 7.7f), ref ground, ref roof);
        Check("glide map: in a cave it is the floor, and there is a roof", Math.Abs(ground - 6.575f) < 0.001f && roof, $"{ground}");
        ground = float.NegativeInfinity;
        roof = false;
        GlideMapRules.Under(corners, triangles, new Vector3(10.3f, 20f, 7.7f), ref ground, ref roof);
        Check("glide map: above the cave it is the top", ground == 12f && !roof, $"{ground}");
        ground = float.NegativeInfinity;
        GlideMapRules.Under(corners, triangles, new Vector3(10.3f, 1f, 7.7f), ref ground, ref roof);
        Check("glide map: below all of it there is none", float.IsNegativeInfinity(ground) && roof);
        ground = float.NegativeInfinity;
        GlideMapRules.Under(corners, triangles, new Vector3(40f, 20f, 7.7f), ref ground, ref roof);
        Check("glide map: nor beside it", float.IsNegativeInfinity(ground));

        var wall = new List<Vector3> { new(5f, 0f, 5f), new(5f, 9f, 5f), new(6f, 5f, 6f) };
        roof = false;
        GlideMapRules.Under(wall, new List<ushort> { 0, 1, 2 }, new Vector3(5.5f, 20f, 5.5f), ref ground, ref roof);
        Check("glide map: an upright wall is no floor", float.IsNegativeInfinity(ground) && !roof);

        Check("glide map: near the sea floor the middle is where you are", GlideMapRules.Slide(20f, 35f) == 0f);
        Check("glide map: over deep water the sea floor stays in reach", GlideMapRules.Slide(335f, 35f) == 300f);
    }

    private static void SolidCopy()
    {
        var corners = new List<Vector3>();
        var triangles = new List<ushort>();
        Floor(10f, 0f, corners, triangles);
        var seen = new bool[corners.Count];
        var kept = new ushort[triangles.Count];
        // The map's middle is in the middle of the piece, 20 metres above the floor.
        Vector3 offset = new(-64f, -60f, -64f);
        int all = GlideMapRules.KeepVisible(corners, triangles, offset, Vector3.up, 150f, 1000f, seen, kept);
        Check("glide map: ground well inside the rim is kept whole", all == triangles.Count && kept[5] == triangles[5]);
        int some = GlideMapRules.KeepVisible(corners, triangles, offset, Vector3.up, 50f, 1000f, seen, kept);
        bool inside = some > 0 && some < all && some % 3 == 0;
        for (int i = 0; i < some; i++)
        {
            Vector3 corner = corners[kept[i]] * GlideMapRules.MetresPerUnit + offset;
            inside &= corner.magnitude < 50f;
        }
        Check("glide map: past the rim nothing hides anything", inside, $"{some} of {all}");
        Check("glide map: too far down nothing does either",
            GlideMapRules.KeepVisible(corners, triangles, new Vector3(-64f, -120f, -64f), Vector3.up, 150f, 1000f, seen, kept) == 0);
        Check("glide map: the rock over you doesn't",
            GlideMapRules.KeepVisible(corners, triangles, new Vector3(-64f, -20f, -64f), Vector3.up, 150f, 10f, seen, kept) == 0);
        // Tilted, one side of the disc is higher in the world and fades out sooner.
        var tilted = new Vector3(0.5f, 0.866f, 0f);
        int cut = GlideMapRules.KeepVisible(corners, triangles, offset, tilted, 80f, 1000f, seen, kept);
        bool level = cut > 0;
        for (int i = 0; i < cut; i++)
        {
            level &= Mathf.Abs(Vector3.Dot(corners[kept[i]] * GlideMapRules.MetresPerUnit + offset, tilted)) < 40f;
        }
        Check("glide map: the tilt is counted", level && cut < all, $"{cut} of {all}");
    }

    private static void Places()
    {
        GlideMapRules.Spot spot = GlideMapRules.Place(new Vector3(30f, -20f, 40f), 150f, out Vector3 at);
        Check("glide map: something near is where it is", spot == GlideMapRules.Spot.Inside && at == new Vector3(30f, -20f, 40f));
        spot = GlideMapRules.Place(new Vector3(300f, -400f, 400f), 150f, out at);
        float flat = new Vector2(at.x, at.z).magnitude;
        Check("glide map: something far is at the rim, in its direction", spot == GlideMapRules.Spot.Rim && Math.Abs(flat - 157.5f) < 0.01f
            && Math.Abs(at.x / at.z - 0.75f) < 0.001f && at.y >= -22.6f, at.ToString());
        spot = GlideMapRules.Place(new Vector3(0f, 300f, 0f), 150f, out at);
        Check("glide map: high above the sea floor you stay on the map", spot == GlideMapRules.Spot.Inside && at.x == 0f && Math.Abs(at.y - 69f) < 0.01f,
            at.ToString());
        bool finite = true;
        foreach (float x in new[] { 0f, 1f, 137.9f, 138.1f, 5000f })
        {
            GlideMapRules.Place(new Vector3(x, 10f, 0f), 150f, out at);
            finite &= at.magnitude < 170f;
        }
        Check("glide map: nothing is ever drawn far off the map", finite);
    }

    private static void Texts()
    {
        Check("glide map: distances don't flicker", GlideMapRules.Rounded(43f) == 45 && GlideMapRules.Rounded(238f) == 240 && GlideMapRules.Rounded(1234f) == 1200);
        Check("glide map: long names are cut", GlideMapRules.Shortened("Lifepod 5", 18) == "Lifepod 5"
                                               && GlideMapRules.Shortened("Precursor thing far away", 18).Length <= 18);
        Check("glide map: a far friend comes before a near beacon",
            GlideMapRules.Order(GlideMapMarks.Kind.Friend, 90000f) < GlideMapRules.Order(GlideMapMarks.Kind.Place, 1f)
            && GlideMapRules.Order(GlideMapMarks.Kind.Place, 10f) < GlideMapRules.Order(GlideMapMarks.Kind.Place, 20f));
        Check("glide map: labels beside or above each other are free",
            GlideMapRules.AreClear(0.1f, 0f, 0.09f, 0.01f) && GlideMapRules.AreClear(0f, -0.02f, 0.09f, 0.01f) && !GlideMapRules.AreClear(0.05f, 0.005f, 0.09f, 0.01f));
    }

    private static void Motion()
    {
        // A hand that trembles by 4 mm, eight times a second. How much of it is left?
        float at = 0f, most = 0f;
        for (int frame = 0; frame < 720; frame++)
        {
            float hand = 0.004f * Mathf.Sin(frame / 72f * 8f * 2f * Mathf.PI);
            at += (hand - at) * GlideMapRules.Follow(Mathf.Abs(hand - at), 3f, 14f, 0.12f, 1f / 72f);
            most = frame > 200 ? Mathf.Max(most, Mathf.Abs(at)) : most;
        }
        Check("glide map: a trembling hand moves the map by a tenth at most", most < 0.0004f, $"{most * 1000f:0.00} mm");
        at = 0f;
        for (int frame = 0; frame < 36; frame++)
        {
            at += (0.4f - at) * GlideMapRules.Follow(Mathf.Abs(0.4f - at), 3f, 14f, 0.12f, 1f / 72f);
        }
        Check("glide map: a real movement is followed within half a second", at > 0.36f, $"{at:0.00} of 0.40");
        Check("glide map: a long frame doesn't overshoot", GlideMapRules.Follow(1f, 3f, 14f, 0.12f, 5f) <= 1f && GlideMapRules.Follow(1f, 3f, 14f, 0.12f, 0f) == 0f);
    }

    private static void Lamps()
    {
        Check("glide gauge: full, half and empty", GlideMapRules.Lamps(1f, 5) == 5 && GlideMapRules.Lamps(0.5f, 5) == 3 && GlideMapRules.Lamps(0f, 5) == 0);
        Check("glide gauge: the last lamp stays on to the end", GlideMapRules.Lamps(0.01f, 5) == 1 && GlideMapRules.Lamps(0.2f, 5) == 1 && GlideMapRules.Lamps(0.21f, 5) == 2);
    }

    // ---------- Figures ----------

    private static float Light(Color32 tint) => (tint.r + tint.g + tint.b) / 765f;

    // How light a figure is at one of its ends, on average.
    private static float LightWhere(ModelFile.Shape shape, Func<Vector3, bool> where) =>
        Enumerable.Range(0, shape.Places.Length).Where(i => where(shape.Places[i])).Select(i => Light(shape.Tints[i])).DefaultIfEmpty(-1f).Average();

    private static void FiguresOnMaps()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load(Figures.Model));
        ModelFile.Shape Shape(string name) => file.Shapes[file.Nodes.Single(node => node.Name == name).Shape];
        string[] names = { Figures.Cyclops, Figures.Seamoth, Figures.Prawn, Figures.Swimming, Figures.Standing, Figures.Pin, Figures.Foam + 1, Figures.Foam + 2, Figures.Foam + 3 };
        Check("figures: the model has every one of them", names.All(name => file.Nodes.Count(node => node.Name == name) == 1));
        Check("figures: they are drawn with few triangles", names.All(name => Shape(name).Parts.Sum(part => part.Length / 3) is > 100 and <= 410),
            string.Join(", ", names.Select(name => $"{name} {Shape(name).Parts.Sum(part => part.Length / 3)}")));
        Check("figures: each has one look, and its shade in its corners", names.All(name => Shape(name).Parts.Length == 1 && Shape(name).Tints != null
            && Shape(name).Tints.Max(Light) > 0.8f && Shape(name).Tints.Max(Light) - Shape(name).Tints.Min(Light) > 0.2f && Shape(name).Tints.All(tint => tint.a == 255)));
        bool One(float size) => Math.Abs(size - 1f) < 0.04f;
        Check("figures: those that lie are one long, those that stand one high", One(Shape(Figures.Cyclops).Size.z) && One(Shape(Figures.Seamoth).Size.z)
            && One(Shape(Figures.Swimming).Size.z) && One(Shape(Figures.Prawn).Size.y) && One(Shape(Figures.Standing).Size.y) && One(Shape(Figures.Pin).Size.y));
        Check("figures: nothing is off its middle to one side", names.Where(name => !name.StartsWith(Figures.Foam)).All(name => Math.Abs(Shape(name).Low.x + Shape(name).Size.x / 2f) < 0.005f));

        // The dark glass is in front, and front is +z.
        ModelFile.Shape ship = Shape(Figures.Cyclops), moth = Shape(Figures.Seamoth), suit = Shape(Figures.Prawn), diver = Shape(Figures.Standing);
        Check("figures: the ship's glass nose is in front", LightWhere(ship, p => p.z > 0.44f) < 0.5f * LightWhere(ship, p => p.z < -0.44f));
        Check("figures: so is the glass of the Seamoth", LightWhere(moth, p => p.z > 0.2f && Math.Abs(p.x) < 0.09f) < 0.4f * LightWhere(moth, p => p.z < 0f && p.z > -0.3f && Math.Abs(p.x) < 0.2f));
        Check("figures: and that of the Prawn Suit", LightWhere(suit, p => p.z > 0.2f && Math.Abs(p.x) < 0.08f && p.y > 0f) < 0.4f * LightWhere(suit, p => p.z < -0.1f && p.y > 0f));
        Check("figures: the diver's mask is before the eyes, and the eyes are where a player is", LightWhere(diver, p => p.z > 0.075f && Math.Abs(p.y - Figures.Eyes) < 0.05f) is > 0f and < 0.3f);
        float feet = diver.Low.y - Figures.Eyes;
        Check("figures: in the hologram the diver's feet are on the deck", Math.Abs(feet * Figures.PersonHeight + 1.68f) < 0.05f, $"{-feet * Figures.PersonHeight:0.00} m below the eyes");
        Check("figures: light falls from above", names.Take(5).All(name => LightWhere(Shape(name), p => p.y > Shape(name).Low.y + 0.7f * Shape(name).Size.y) > 0.25f));

        ModelFile.Shape pin = Shape(Figures.Pin);
        int tip = Array.FindIndex(pin.Places, p => p.magnitude < 0.05f);
        Check("figures: the tip of the pin is at the place it shows", tip >= 0 && pin.Low.y > -0.001f);
        Check("figures: the pin has a hole one can look through", !pin.Places.Any(p => new Vector2(p.x, p.y - 0.66f).magnitude < 0.13f));
        Check("figures: a lump of foam has a radius of one", new[] { 1, 2, 3 }.All(i => Math.Abs(Shape(Figures.Foam + i).Places.Max(p => p.magnitude) - 1f) < 0.01f));

        Check("figures: a vehicle is as large in the hologram as beside the ship", Math.Abs(Figures.Size(false, 0.05f) - 0.2015f) < 1e-4f && Math.Abs(Figures.Size(true, 0.05f) - 0.2255f) < 1e-4f);
        Check("figures: a parked vehicle looks to the bow", (HullPlaces.Facing * Vector3.forward).z < -0.999f);
    }

    private static void TurnsToYou()
    {
        Check("map: the way ahead is level and one long", MapRules.Heading(new Vector3(0.36f, 0.8f, -0.48f), out Vector3 ahead)
            && (ahead - new Vector3(0.6f, 0f, -0.8f)).magnitude < 1e-5f);
        Check("map: looking straight up or down gives no way ahead", !MapRules.Heading(Vector3.up, out _) && !MapRules.Heading(new Vector3(0.05f, -0.9987f, 0f), out _));

        const float Lean = 0.87f;
        var random = new System.Random(3);
        bool turns = true, upright = true, one = true;
        for (int i = 0; i < 500; i++)
        {
            var to = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
            if (to.x * to.x + to.z * to.z < 0.02f * Vector3.Dot(to, to))
            {
                continue;
            }
            to *= 30f;
            Vector3 faces = MapRules.PinFaces(to, Vector3.forward, Lean);
            one &= Math.Abs(faces.magnitude - 1f) < 1e-4f;
            upright &= Math.Abs(faces.y) <= Math.Sin(Lean) + 1e-4f;
            turns &= faces.x * to.z - faces.z * to.x < 1e-3f && faces.x * to.x + faces.z * to.z > 0f
                && (Math.Abs(to.y) / to.magnitude > Math.Sin(Lean) || Vector3.Distance(faces, to / to.magnitude) < 1e-3f);
        }
        Check("pin: its face turns to your eyes", turns && one);
        Check("pin: it never lies down", upright);
        Vector3 before = MapRules.PinFaces(new Vector3(0f, 5f, -5f), Vector3.zero, Lean), over = MapRules.PinFaces(new Vector3(0.01f, 5f, 0.02f), before, Lean);
        Check("pin: right above it, it keeps the way it had", over.z < -0.5f && Math.Abs(over.x) < 0.01f, $"{over}");
        Check("pin: no eyes and no way before still give one", MapRules.PinFaces(Vector3.zero, Vector3.back, Lean) == Vector3.back
            && Math.Abs(MapRules.PinFaces(Vector3.up, Vector3.zero, Lean).magnitude - 1f) < 1e-4f);
        Check("pin: it grows with the distance as the dot did", MarkerRules.PinHeight(1f) == 2f * MarkerRules.DotSize(1f) && MarkerRules.PinHeight(80f) > 2.5f && MarkerRules.PinHeight(80f) < 3f);
    }
}
