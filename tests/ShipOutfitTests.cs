using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy;
using HundoBuddy.Art;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The wheel, the rails and the tow eye of the Cyclops, and the Seaglide's gauge. Sizes were measured on the game's own models.</summary>
internal static class ShipOutfitTests
{
    private static readonly ModelFile Model = ModelFile.Read(ModelStock.Load(ShipOutfit.Model));

    public static void Run()
    {
        OnTheHull();
        OutOfTheWay();
        Reaching();
        Holding();
        TwoFists();
        Rail();
        Wheel();
        Eye();
        Gauge();
    }

    private static ModelFile.Shape ShapeOf(string part)
    {
        ModelFile.Node node = Model.Nodes.Single(n => n.Name == part);
        Check($"outfit: {part} sits where it was made", node.Place == Vector3.zero && node.Size == Vector3.one && Math.Abs(node.Turn.w) > 0.99999f);
        return Model.Shapes[node.Shape];
    }

    private static float Radius(Vector3 place) => new Vector2(place.x, place.z).magnitude;

    // ---------- The rails ----------

    // The hull there is a flat strip from z -21.9 on and from y -5.95 to -4.4. Where it is at y -5.55, and how it leans.
    private const float WallLeft = 1.3335f, WallRight = -1.432f, WallAt = -5.55f, Lean = 0.1722f;

    private static void OnTheHull()
    {
        HandleRules.Place left = RailRules.Rails[0], right = RailRules.Rails[1];
        Check("hull rails: one on either side", left.Middle.x > 1f && right.Middle.x < -1f && left.Middle.y == right.Middle.y && left.Middle.z == right.Middle.z);
        float worst = 0f;
        bool flat = true, square = true;
        foreach (HandleRules.Place rail in RailRules.Rails)
        {
            square &= Math.Abs(rail.Out.magnitude - 1f) < 1e-3f && Math.Abs(Vector3.Dot(rail.Out, rail.Way)) < 1e-4f;
            foreach (float end in new[] { -RailRules.Half, RailRules.Half })
            {
                Vector3 foot = rail.Middle + rail.Way * end - rail.Out * RailRules.Clear;
                float side = Math.Sign(foot.x), wall = (side > 0f ? WallLeft : WallRight) + side * Lean * (foot.y - WallAt);
                worst = Math.Max(worst, Math.Abs(foot.x - wall));
                flat &= foot.z > -21.9f + 0.08f && foot.y is > -5.95f + 0.06f and < -4.4f - 0.06f;
            }
        }
        Check("hull rails: all four feet stand on the hull", worst < 0.004f, $"{worst * 1000f:0.0} mm off at most");
        Check("hull rails: where it is flat", flat);
        Check("hull rails: square to it", square);
    }

    private static void OutOfTheWay()
    {
        const float doorsTop = -6.335f; // The two outer doors of the hatch never swing higher than this.
        float lowest = RailRules.Rails.Min(rail => rail.Middle.y) - 0.06f;
        Check("hull rails: clear of the hatch's doors", lowest - doorsTop > 0.3f, $"{lowest - doorsTop:0.00} m");
        float leaks = 99f, parked = 99f;
        foreach (HandleRules.Place rail in RailRules.Rails)
        {
            foreach (Vector3 leak in new[] { new Vector3(-1.54f, -5.14f, -20.96f), new Vector3(1.73f, -3.56f, -20.06f) })
            {
                leaks = Math.Min(leaks, ToBar(rail, leak));
            }
            for (int place = 0; place < HullPlaces.Count; place++)
            {
                parked = Math.Min(parked, Math.Min(ToBar(rail, HullPlaces.At(place, suit: false)), ToBar(rail, HullPlaces.At(place, suit: true))));
            }
        }
        Check("hull rails: not on top of a place that can leak", leaks > 0.3f, $"{leaks:0.00} m");
        Check("hull rails: far from vehicles that park on the hull", parked > 3f, $"{parked:0.0} m");
    }

    private static float ToBar(HandleRules.Place rail, Vector3 point)
    {
        Vector3 off = point - rail.Middle;
        float along = Mathf.Clamp(Vector3.Dot(off, rail.Way), -RailRules.Half, RailRules.Half);
        return (off - rail.Way * along).magnitude;
    }

    private static void Reaching()
    {
        Check("hull rails: a palm on the bar has it there", RailRules.Reach(new Vector3(0.2f, 0.03f, 0f), false, 0f, out float along) && along == 0.2f);
        Check("hull rails: a palm on the bare hull beside it doesn't", !RailRules.Reach(new Vector3(0f, -0.078f, 0.3f), false, 0f, out _)
            && !RailRules.Reach(new Vector3(0.9f, 0f, 0f), false, 0f, out _));
        var random = new System.Random(3);
        float Any(float most) => ((float)random.NextDouble() * 2f - 1f) * most;
        float end = 0f, apart = 1f, pulled = 0f;
        for (int i = 0; i < 2000; i++)
        {
            var palm = new Vector3(Any(0.7f), Any(0.2f), Any(0.2f));
            float other = Any(0.44f);
            if (RailRules.Reach(palm, true, other, out along))
            {
                end = Math.Max(end, Math.Abs(along));
                apart = Math.Min(apart, Math.Abs(along - other));
                pulled = Math.Max(pulled, (palm - new Vector3(along, 0f, 0f)).magnitude);
            }
        }
        Check("hull rails: two fists never share a place", apart > 0.18f, $"{apart * 100f:0} cm apart at least");
        Check("hull rails: no fist on a bend", end <= 0.4401f && end > 0.43f, $"{end:0.00} m from the middle at most");
        Check("hull rails: no hand is drawn far from its own", pulled < 0.22f, $"{pulled:0.00} m");
    }

    private static void Holding()
    {
        var random = new System.Random(8);
        float Any() => (float)random.NextDouble() * 2f - 1f;
        float worst = 1f, off = 0f;
        for (int i = 0; i < 400; i++)
        {
            bool isLeft = i % 2 == 0;
            float along = Any() * 0.44f;
            HandBar bar = RailRules.BarAt(along);
            Quaternion turn = new Quaternion(Any(), Any(), Any(), Any()).normalized;
            bar.Fit(isLeft, new Vector3(along, 0f, 0f) + new Vector3(Any(), Any(), Any()) * 0.2f, turn, out Vector3 wrist, out Quaternion way);
            worst = Math.Min(worst, -(way * new Vector3(0f, isLeft ? -1f : 1f, 0f)).y);
            Vector3 held = wrist + way * HandBar.InFist(isLeft, bar.Thick);
            off = Math.Max(off, Math.Max(new Vector2(held.y, held.z).magnitude, Math.Abs(held.x - along) - bar.Room));
        }
        Check("hull rails: the palm always lies on the bar from outside, at its place", worst > 0.35f && off < 0.001f, $"{worst:0.00}, {off * 1000f:0.0} mm beside it");
    }

    /// <summary>Both hands on one rail, as they are drawn, while the real ones come closer to each other and turn as they like.</summary>
    private static void TwoFists()
    {
        // Measured on the game's own hand around this bar, from the middle of its place: to the thumb's side, and to the other.
        const float toThumb = 0.0902f, toLittle = 0.0444f;
        var random = new System.Random(21);
        float Any() => (float)random.NextDouble() * 2f - 1f;
        int count = 0, facing = 0;
        float room = 1f;
        for (int i = 0; i < 3000; i++)
        {
            var at = new[] { Any() * 0.44f, 0f };
            if (!RailRules.Reach(new Vector3(at[0] + Any() * 0.25f, Any() * 0.15f, Any() * 0.15f), true, at[0], out at[1]))
            {
                continue;
            }
            count++;
            float[] low = new float[2], high = new float[2], thumbs = new float[2];
            for (int hand = 0; hand < 2; hand++)
            {
                bool isLeft = hand == 0;
                // Up to 15 cm from where it took hold, towards the other one.
                Vector3 real = new(at[hand] + (at[1 - hand] > at[hand] ? 0.15f : -0.15f) * (float)random.NextDouble(), Any() * 0.1f, Any() * 0.1f);
                Quaternion turn = new Quaternion(Any(), Any(), Any(), Any()).normalized;
                HandBar bar = RailRules.BarAt(at[hand]);
                bar.Fit(isLeft, real - turn * HandBar.InFist(isLeft, bar.Thick), turn, out Vector3 wrist, out Quaternion way);
                float middle = (wrist + way * HandBar.InFist(isLeft, bar.Thick)).x;
                thumbs[hand] = (way * new Vector3(0.2f, -0.1f, -0.97f)).x * (isLeft ? -1f : 1f);
                low[hand] = middle - (thumbs[hand] > 0f ? toLittle : toThumb);
                high[hand] = middle + (thumbs[hand] > 0f ? toThumb : toLittle);
            }
            int first = at[0] < at[1] ? 0 : 1;
            facing += thumbs[first] > 0f && thumbs[1 - first] < 0f ? 1 : 0;
            room = Math.Min(room, low[1 - first] - high[first]);
        }
        Check("hull rails: two fists as drawn never go into each other", room > 0.005f && count > 1000 && facing > 200,
            $"{room * 1000f:0} mm between them at least, {facing} of {count} times thumb to thumb");
    }

    private static void Rail()
    {
        ModelFile.Shape shape = ShapeOf("Rail");
        // All that a fist can touch: from there on the bar bends, and below it are the feet.
        Vector3[] bar = shape.Places.Where(place => Math.Abs(place.x) < 0.49f && place.y > -0.05f).ToArray();
        float least = bar.Min(place => new Vector2(place.y, place.z).magnitude), most = bar.Max(place => new Vector2(place.y, place.z).magnitude);
        float thick = RailRules.BarAt(0f).Thick * 0.5f;
        Check("hull rails: the bar is where the fist closes, and as thick", least > thick - 0.003f && most < thick + 0.0015f, $"{least * 1000f:0.0} to {most * 1000f:0.0} mm");
        Check("hull rails: the feet stand a little way in the hull", shape.Low.y < -RailRules.Clear - 0.003f && shape.Low.y > -RailRules.Clear - 0.01f, $"{shape.Low.y * 1000f:0.0} mm");
        float[] feet = shape.Places.Where(place => place.y < -RailRules.Clear).Select(place => Math.Abs(place.x)).ToArray();
        Check("hull rails: and where the sums have them", Math.Abs((feet.Min() + feet.Max()) * 0.5f - RailRules.Half) < 0.002f && feet.Max() - RailRules.Half < 0.08f);
    }

    // ---------- The wheel ----------

    private static void Wheel()
    {
        ModelFile.Shape quarter = ShapeOf("WheelQuarter"), hub = ShapeOf("WheelHub");
        Vector3[] rim = quarter.Places.Where(place => Radius(place) > 0.24f).ToArray();
        float outer = rim.Max(Radius), inner = 2f * 0.252f - outer;
        // The old rim: 0.2215 to 0.2825 from the middle, and from 29 mm below to 27 mm above.
        Check("hatch wheel: as wide as the game's own", outer is > 0.277f and < 0.2835f && inner < 0.228f, $"{outer * 1000f:0.0} mm");
        Check("hatch wheel: and as thick", rim.Max(place => place.y) is > 0.022f and < 0.0285f && rim.Min(place => place.y) is < -0.027f and > -0.0335f,
            $"{rim.Min(place => place.y) * 1000f:0.0} to {rim.Max(place => place.y) * 1000f:0.0} mm");
        Check("hatch wheel: hands are taken to be on its rim", HatchTurn.Rim > inner && HatchTurn.Rim < outer);
        // Four of them go once round: each fills its quarter, and no more of the next one than hides the joint.
        float[] angles = rim.Select(place => Mathf.Atan2(place.z, place.x) * Mathf.Rad2Deg).Select(angle => angle < -90f ? angle + 360f : angle).ToArray();
        float wide = angles.Max() - angles.Min();
        Check("hatch wheel: four quarters close the ring", wide is >= 89.9f and < 96f, $"{wide:0.0} degrees");
        Check("hatch wheel: its shaft goes as far down as the old one", hub.Places.Min(place => place.y) < -0.058f, $"{hub.Places.Min(place => place.y) * 1000f:0.0} mm");
    }

    // ---------- The tow eye ----------

    private static void Eye()
    {
        ModelFile.Shape shape = ShapeOf("TowEye");
        Vector3[] placed = shape.Places.Select(place => RailRules.TowEye + RailRules.Astern * place).ToArray();
        // The end of the fin is flat at z 25.967, from x -0.23 to 0.13, and the tail light begins at y -2.2.
        Check("tow eye: on the end of the fin", placed.Min(place => place.x) > -0.23f && placed.Max(place => place.x) < 0.13f
            && placed.Min(place => place.y) > -2.18f && placed.Max(place => place.y) < -1.62f);
        Check("tow eye: a little way in, and it sticks out astern", placed.Min(place => place.z) is > 25.955f and < 25.967f && placed.Max(place => place.z) is > 26.0f and < 26.2f,
            $"{(placed.Max(place => place.z) - 25.967f) * 1000f:0} mm");
    }

    // ---------- The Seaglide's gauge ----------

    private static void Gauge()
    {
        // Measured in the running game (4457 corners, to 0.01 mm): its animations draw the Seaglide 1.088 times as big as its file.
        // With the numbers of the file, the frame was a centimetre inside the housing and nobody saw it.
        const float Bigger = 1.088f;
        var place = (Vector3)typeof(GlideGauge).GetField("_framePlace", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        var size = (float)typeof(GlideGauge).GetField("_frameSize", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        Check("glide gauge: on the Seaglide as the game draws it, not as in its file", Math.Abs(size - Bigger) < 0.0005f
            && Math.Abs(place.x) < 0.0003f && Math.Abs(place.y - 0.116f * Bigger) < 0.0003f && Math.Abs(place.z + 0.027f * Bigger) < 0.0003f, $"{place.y} {place.z} {size}");
        ModelFile.Shape frame = ShapeOf("Gauge");
        // The dark ring of the screen ends 63.5 mm from its middle, and the two lit buttons begin at z -0.083 from there.
        Check("glide gauge: between the screen and the buttons", frame.Places.Min(Radius) > 0.0640f && frame.Places.Max(Radius) < 0.0830f && frame.Places.Max(place => place.z) < 0f,
            $"{frame.Places.Min(Radius) * 1000f:0.0} to {frame.Places.Max(Radius) * 1000f:0.0} mm");
        var ends = new List<(float From, float To)>();
        ModelFile.Shape[] lamps = Enumerable.Range(0, 5).Select(i => ShapeOf("Lamp" + i)).ToArray();
        bool inside = true;
        foreach (ModelFile.Shape lamp in lamps)
        {
            float[] angles = lamp.Places.Select(place => Mathf.Atan2(place.x, -place.z) * Mathf.Rad2Deg).ToArray();
            ends.Add((angles.Min(), angles.Max()));
            inside &= lamp.Places.Min(Radius) > frame.Places.Min(Radius) && lamp.Places.Max(Radius) < frame.Places.Max(Radius);
        }
        Check("glide gauge: five windows from left to right, apart from each other", Enumerable.Range(1, 4).All(i => ends[i].From > ends[i - 1].To + 0.5f));
        Check("glide gauge: in the middle of the frame", Math.Abs(ends[0].From + ends[4].To) < 0.5f && inside);
        // They lean towards you, or they would be thin lines when you hold the Seaglide up in front of your face.
        Vector3[] window = lamps[2].Places;
        float least = window.Min(Radius), most = window.Max(Radius);
        float inner = window.Where(place => Radius(place) < least + 0.0005f).Min(place => place.y);
        float outer = window.Where(place => Radius(place) > most - 0.0005f).Min(place => place.y);
        float lean = Mathf.Atan2(inner - outer, most - least) * Mathf.Rad2Deg;
        Check("glide gauge: its windows lean to the player", lean is > 34f and < 41f, $"{lean:0} degrees");
        // The rim of the screen is 7 to 12 mm high there. Anything higher would hide some of it from low down.
        float highest = frame.Places.Max(place => place.y);
        Check("glide gauge: and hide little of the screen", highest < 0.0125f, $"{highest * 1000f:0.0} mm high");
    }
}
