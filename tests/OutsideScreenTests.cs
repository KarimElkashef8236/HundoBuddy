using System;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

internal static class OutsideScreenTests
{
    private const float Frame = 1f / 90f;

    public static void Run()
    {
        Way();
        Words();
        Hull();
        Distance();
        Room();
        Place();
        Lines();
        Budget();
    }

    // ---------- When it wakes ----------

    private static void Way()
    {
        Vector3 astern = new(0f, 0f, 1.5f), ahead = new(0f, 0f, -6f), down = new(0f, -1.5f, 0f), up = new(0f, 1.5f, 0f);
        Check("outside: backing up, sinking and rising are told apart",
            WayWatch.Of(astern) == OutsideWay.Astern && WayWatch.Of(down) == OutsideWay.Below && WayWatch.Of(up) == OutsideWay.Above);
        Check("outside: nothing for lying still, sailing ahead or drifting aside", WayWatch.Of(Vector3.zero) == OutsideWay.None
            && WayWatch.Of(ahead) == OutsideWay.None && WayWatch.Of(new Vector3(2f, 0.1f, 0.1f)) == OutsideWay.None);
        Check("outside: nothing for diving at full speed", WayWatch.Of(ahead + down) == OutsideWay.None);
        Check("outside: backing up comes before sinking, but not when the ship drops like a stone",
            WayWatch.Of(astern + down) == OutsideWay.Astern && WayWatch.Of(new Vector3(0f, -3f, 0.5f)) == OutsideWay.Below);

        var ways = new WayWatch();
        Check("outside: a wobble doesn't wake it",
            After(ways, astern, 0.3f) == OutsideWay.None && After(ways, Vector3.zero, 0.2f) == OutsideWay.None && After(ways, astern, 0.3f) == OutsideWay.None);
        Check("outside: backing up wakes it within half a second", After(ways, astern, 0.2f) == OutsideWay.Astern);
        Check("outside: it stays two seconds after the ship stopped, then goes dark",
            After(ways, Vector3.zero, 1.9f) == OutsideWay.Astern && After(ways, Vector3.zero, 0.2f) == OutsideWay.None);
        ways.Clear();
        After(ways, down, 1f);
        Check("outside: it turns to the stern when you start to back up", After(ways, astern + down, 0.3f) == OutsideWay.Below
            && After(ways, astern + down, 0.2f) == OutsideWay.Astern);
        After(ways, ahead, 1.9f);
        Check("outside: sailing on makes it go dark", After(ways, ahead, 0.2f) == OutsideWay.None);

        Check("outside: backing up always lights it", OutsideView.Lit(false, OutsideWay.Astern, false, float.PositiveInfinity));
        Check("outside: sinking in deep open water doesn't",
            !OutsideView.Lit(false, OutsideWay.Below, true, float.PositiveInfinity) && !OutsideView.Lit(false, OutsideWay.Below, true, 33f));
        Check("outside: sinking or rising towards something does",
            OutsideView.Lit(false, OutsideWay.Below, true, 29f) && OutsideView.Lit(false, OutsideWay.Above, true, 5f));
        Check("outside: it doesn't flicker at the edge",
            OutsideView.Lit(true, OutsideWay.Below, true, 33f) && !OutsideView.Lit(true, OutsideWay.Below, true, 41f));
        Check("outside: a world that isn't loaded wakes nothing",
            !OutsideView.Lit(false, OutsideWay.Above, false, 5f) && OutsideView.Lit(true, OutsideWay.Above, false, 5f));
        Check("outside: dark when the ship goes nowhere", !OutsideView.Lit(true, OutsideWay.None, true, 1f));
    }

    private static OutsideWay After(WayWatch ways, Vector3 speed, float seconds)
    {
        OutsideWay way = OutsideWay.None;
        for (int i = 0; i < Mathf.RoundToInt(seconds / Frame); i++)
        {
            way = ways.Tick(speed, Frame);
        }
        return way;
    }

    // ---------- What it says ----------

    private static void Words()
    {
        Check("outside: metres are rounded down, so never too many",
            OutsideView.Metres(12.9f, -1) == 12 && OutsideView.Metres(0.4f, -1) == 0 && OutsideView.Metres(-3f, -1) == 0);
        Check("outside: a number doesn't flicker between two",
            OutsideView.Metres(13.1f, 12) == 12 && OutsideView.Metres(13.4f, 12) == 13 && OutsideView.Metres(12.95f, 13) == 12);
        Check("outside: the words", OutsideView.Text(7) == "7 m" && OutsideView.Text(OutsideView.Metres(40f, -1)) == "40 m"
            && OutsideView.Text(OutsideView.Metres(float.PositiveInfinity, -1)) == "over 40 m");
        Check("outside: nothing is made anew each frame", ReferenceEquals(OutsideView.Text(12), OutsideView.Text(12)));
        Color far = OutsideView.Colour(15), careful = OutsideView.Colour(14), close = OutsideView.Colour(6);
        Check("outside: white, amber under 15 metres, red under 7",
            far == Color.white && OutsideView.Colour(OutsideView.Far) == far && careful != far && OutsideView.Colour(7) == careful && close != careful);
    }

    // ---------- Metres from the hull ----------

    private static void Hull()
    {
        foreach (OutsideWay way in new[] { OutsideWay.Astern, OutsideWay.Below, OutsideWay.Above })
        {
            HullSide side = HullSide.Of(way);
            float points = float.NegativeInfinity, blocks = float.NegativeInfinity;
            bool inside = true;
            foreach (Vector3 point in side.Points)
            {
                points = Mathf.Max(points, Vector3.Dot(point, side.Way));
                inside &= Mathf.Abs(point.x) <= HullSide.Wide && point.y >= HullSide.Keel && point.y <= 7.68f && point.z >= -26.12f && point.z <= HullSide.Stern;
            }
            foreach (HullSide.Block block in side.Blocks)
            {
                blocks = Mathf.Max(blocks, Vector3.Dot(block.Face, side.Way));
                inside &= Mathf.Abs(block.Face.x) + block.Half.x <= HullSide.Wide && block.Face.y - block.Half.y >= HullSide.Keel - 0.01f
                          && block.Face.y + block.Half.y <= 7.69f && block.Face.z - block.Half.z >= -26.12f && block.Face.z + block.Half.z <= HullSide.Stern + 0.01f
                          && Vector3.Dot(block.Half, side.Way) == 0f;
            }
            float end = way == OutsideWay.Astern ? HullSide.Stern : way == OutsideWay.Below ? -HullSide.Keel : 7.68f;
            Check($"outside: it measures from the ship's own edge ({way})", inside && Mathf.Abs(points - end) < 0.11f && Mathf.Abs(blocks - end) < 0.11f,
                $"{points:0.00} and {blocks:0.00} of {end:0.00}");
        }
    }

    /// <summary>Looks once all the way through a made-up sea, in which depth says how far a place is inside the ground.</summary>
    /// <param name="at">Where the ship is.</param>
    /// <param name="turned">How far it is turned, in degrees.</param>
    private static SeaGauge Look(OutsideWay way, Func<Vector3, float> depth, Vector3 at, float turned = 0f)
    {
        var gauge = new SeaGauge(HullSide.Of(way));
        float sin = Mathf.Sin(turned * Mathf.Deg2Rad), cos = Mathf.Cos(turned * Mathf.Deg2Rad);
        Vector3 Turn(Vector3 v) => new(v.x * cos + v.z * sin, v.y, v.z * cos - v.x * sin);
        Vector3 along = Turn(HullSide.Of(way).Way);
        float Read(Vector3 place)
        {
            // As in the game's map: one value for each cubic metre, that of its middle, and only near the surface a fine one.
            Vector3 world = at + Turn(place);
            float value = depth(new Vector3(Mathf.Floor(world.x) + 0.5f, Mathf.Floor(world.y) + 0.5f, Mathf.Floor(world.z) + 0.5f));
            byte density = Mathf.Abs(value) < 1f ? (byte)Mathf.RoundToInt(126f + 126f * value) : (byte)0;
            return SeaGauge.Depth((byte)(value >= 0f ? 1 : 0), density) + SeaGauge.FromMiddle(world, along);
        }
        while (gauge.Look(Read, 0f))
        {
        }
        return gauge;
    }

    /// <summary>The largest error over many places of the ship in the blocks of the map.</summary>
    private static float Worst(OutsideWay way, Func<Vector3, float> depth, float expected, float turned = 0f)
    {
        float worst = 0f;
        for (int i = 0; i < 20; i++)
        {
            // The sea moves along with the ship, so only the blocks lie differently each time.
            Vector3 at = new Vector3(3.17f, -7.31f, 11.13f) * i;
            worst = Mathf.Max(worst, Mathf.Abs(Look(way, world => depth(world - at), at, turned).Clear(0f) - expected));
        }
        return worst;
    }

    private static void Distance()
    {
        Check("outside: the map's numbers", SeaGauge.Depth(0, 0) == -1f && SeaGauge.Depth(3, 0) == 1f && SeaGauge.Depth(3, 126) == 0f
            && SeaGauge.Depth(0, 63) == -0.5f && SeaGauge.Depth(3, 252) == 1f);

        float error = Worst(OutsideWay.Below, p => -17.2f - p.y, 10f);
        Check("outside: 10 metres of water under the keel are 10 metres, not 17", error < 0.1f, $"{error:0.00} m off");
        error = Worst(OutsideWay.Above, p => p.y - 17.6f, 10f);
        Check("outside: 10 metres between the tower and a ceiling", error < 0.1f, $"{error:0.00} m off");
        error = Worst(OutsideWay.Astern, p => p.z - 40f, 12.3f);
        Check("outside: a wall 40 metres from the ship's middle is 12.3 from its tail", error < 0.1f, $"{error:0.00} m off");
        error = Worst(OutsideWay.Astern, p => p.z * 0.8f + p.x * 0.6f - 50f, 22.3f, Mathf.Atan2(0.6f, 0.8f) * Mathf.Rad2Deg);
        Check("outside: the same with the ship turned", error < 0.6f, $"{error:0.00} m off");
        error = Worst(OutsideWay.Below, p => Mathf.Max(-25f - p.y, Mathf.Min(-9f - p.y, p.z - 15f)), 6.2f);
        Check("outside: a rock under the tail is measured from the tail, not from the keel", error < 0.1f, $"{error:0.00} m off");
        // It rises away from the ship at 45 degrees, so the underside of the tail (2.5 metres down, at 25.9) touches it first.
        error = Worst(OutsideWay.Astern, p => (p.z - p.y - 47f) * 0.7071f, -2.5f + 47f - 25.9f);
        Check("outside: a slope behind, to about half a metre", error < 0.6f, $"{error:0.00} m off");

        SeaGauge open = Look(OutsideWay.Below, p => -60f - p.y, Vector3.zero);
        Check("outside: a sea floor 53 metres down is over 40 away", open.Looked && !open.Unknown && float.IsPositiveInfinity(open.Clear(0f)));
        SeaGauge near = Look(OutsideWay.Below, p => -15.2f - p.y, Vector3.zero);
        Check("outside: it counts down while the ship sinks", Mathf.Abs(near.Clear(3f) - 5f) < 0.1f && near.Clear(9f) == 0f, $"{near.Clear(3f):0.00} m");
        SeaGauge aground = Look(OutsideWay.Below, p => -6f - p.y, Vector3.zero);
        Check("outside: nothing is left when the keel is in the sand", aground.Clear(0f) == 0f);

        var gauge = new SeaGauge(HullSide.Of(OutsideWay.Astern));
        Check("outside: it hasn't looked before it has looked", !gauge.Looked && gauge.Look(_ => -1f, 0f) && !gauge.Looked);
        gauge = new SeaGauge(HullSide.Of(OutsideWay.Astern));
        while (gauge.Look(place => place.z > 45f ? float.NaN : -1f, 2f))
        {
        }
        Check("outside: it says so when the world isn't loaded there", gauge.Looked && gauge.Unknown && gauge.Clear(2f) > 16f && gauge.Clear(2f) < 19f);
        while (gauge.Look(_ => -1f, 2f))
        {
        }
        Check("outside: and forgets it once it is", !gauge.Unknown && float.IsPositiveInfinity(gauge.Clear(2f)));
        // The ship moves a little between two looks at the water, here five metres a second at 45 frames.
        gauge = new SeaGauge(HullSide.Of(OutsideWay.Astern));
        float gone = 0f;
        for (int frame = 0; frame < 45; frame++)
        {
            gone += 5f / 45f;
            float now = gone;
            _ = gauge.Look(place => Mathf.Clamp(place.z + now - 60f, -1f, 1f), gone) && gauge.Look(place => Mathf.Clamp(place.z + now - 60f, -1f, 1f), gone);
        }
        Check("outside: right while the ship moves", Mathf.Abs(gauge.Clear(gone) - (32.3f - gone)) < 0.2f, $"{gauge.Clear(gone):0.00} of {32.3f - gone:0.00} m");
    }

    /// <summary>A cast that gives as many hits as fit: first the ship's own parts, and last the wreck 26 metres away.</summary>
    private static void Room()
    {
        bool seen = true;
        int casts = 0;
        var hits = new float[64];
        foreach (int own in new[] { 0, 53, 63, 64, 300, 1000 })
        {
            int found;
            do
            {
                casts++;
                found = Math.Min(own + 1, hits.Length);
                for (int i = 0; i < found; i++)
                {
                    hits[i] = i == own ? 26f : 0f;
                }
            }
            while (SeaAhead.MadeRoom(ref hits, found));
            seen &= found == own + 1 && hits[found - 1] == 26f;
        }
        Check("outside: a full ship doesn't hide a wreck under it", seen && casts == 10, $"{casts} casts, room for {hits.Length}");
        int rounds = 0;
        while (SeaAhead.MadeRoom(ref hits, hits.Length))
        {
            rounds++;
        }
        Check("outside: it doesn't make room without end", rounds == 2 && hits.Length == 4096, $"room for {hits.Length}");
    }

    // ---------- Where it hangs, and the lines ----------

    private static void Place()
    {
        Vector3 to = OutsideScreen.Place - OutsideScreen.Eyes;
        float glass = Mathf.Atan2(-to.x, -to.z) * Mathf.Rad2Deg, half = Mathf.Atan2(0.21f, to.magnitude) * Mathf.Rad2Deg;
        Vector3 pad = HelmPadLayout.RightCentre - HelmPadLayout.Eyes;
        float buttons = Mathf.Atan2(pad.x, pad.z) * Mathf.Rad2Deg, wide = Mathf.Atan2(HelmPadLayout.Shield.Width * HelmPadLayout.UnitSize, pad.magnitude) * Mathf.Rad2Deg;
        Check("outside: it hangs between the window and the finger buttons", glass - half > 20f && glass + half < buttons - wide * 0.5f,
            $"{glass - half:0} to {glass + half:0} degrees right, buttons from {buttons - wide * 0.5f:0}");
    }

    private static void Lines()
    {
        const float aspect = 420f / 236f;
        var level = new OutsideCamera.Pose(Vector3.zero, 0f, 90f, true);
        Vector2 at = OutsideView.OnScreen(new Vector3(2f, -5f, 10f), level, 2f);
        Check("outside: a point in a level picture", (at - new Vector2(0.1f, -0.5f)).magnitude < 1e-4f, at.ToString());
        var tilted = new OutsideCamera.Pose(new Vector3(0f, 1f, 2f), 45f, 60f, true);
        at = OutsideView.OnScreen(new Vector3(0f, -9f, 12f), tilted, 2f);
        Check("outside: a tilted camera looks at what is below it", at.magnitude < 1e-4f, at.ToString());

        OutsideView.Line[] lines = OutsideView.SternLines(OutsideCamera.PoseOf(OutsideWay.Astern), aspect);
        bool seen = lines.Length == 4;
        foreach (OutsideView.Line line in lines)
        {
            foreach (Vector2 end in new[] { line.From, line.To })
            {
                seen &= Mathf.Abs(end.x) < 0.95f && end.y > -1f + 2f * 54f / 236f && end.y < 0.95f; // Above the words.
            }
        }
        bool even = lines[0].From.x < 0f && Mathf.Abs(lines[0].From.x + lines[1].From.x) < 0.05f && lines[3].From.y > lines[2].From.y;
        Check("outside: the lines behind the stern are in the picture", seen && even,
            $"10 m at {lines[2].From.y:0.00}, 20 m at {lines[3].From.y:0.00}, sides {lines[0].From.x:0.00} and {lines[1].From.x:0.00}");
    }

    // ---------- The guard ----------

    private sealed class Pc
    {
        public readonly PictureBudget Budget = new();
        public float Usual = Frame, Known = Frame, Render = 0.002f;
        /// <summary>How much longer the frame after a picture takes, how likely, and how likely any frame is late by itself.</summary>
        public float Extra, Often = 1f, Random;
        /// <summary>How much a frame varies, and how many of the pictures take 8 to 14 ms, because the PC is busy with something else.</summary>
        public float Jitter, Busy;
        public int Seed = 4;
        public int Drawn, Late;
        public float Time;

        private System.Random _dice;
        private int _since = 100, _closest = 100;
        public int Closest => _closest;

        /// <param name="shown">Whether the picture is on screen in a frame.</param>
        public Pc Run(float seconds, Func<int, bool> shown = null)
        {
            _dice ??= new System.Random(Seed);
            float until = Time + seconds;
            for (int frame = 0; Time < until && Budget.Stopped == null; frame++)
            {
                float last = Usual + (Jitter > 0f ? Jitter * (2f * (float)_dice.NextDouble() - 1f) : 0f);
                if (_since == 0 && _dice.NextDouble() < Often)
                {
                    last += Extra;
                }
                if (_dice.NextDouble() < Random)
                {
                    last += Usual;
                }
                Late += last > Usual * 1.4f ? 1 : 0;
                Time += last;
                _since++;
                if (shown != null && !shown(frame))
                {
                    Budget.Rest(last);
                }
                else if (Budget.Frame(last, Known))
                {
                    bool busy = Busy > 0f && _dice.NextDouble() < Busy;
                    Budget.Drew(busy ? 0.008f + 0.006f * (float)_dice.NextDouble() : Render, Known);
                    _closest = Mathf.Min(_closest, _since);
                    _since = 0;
                    Drawn++;
                }
            }
            return this;
        }
    }

    /// <summary>The same PC forty times over, each time with other luck. Gives how many of them pass.</summary>
    private static int OfForty(Func<Pc> make, float seconds, Func<Pc, bool> passes)
    {
        int passed = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            Pc pc = make();
            pc.Seed = seed;
            passed += passes(pc.Run(seconds)) ? 1 : 0;
        }
        return passed;
    }

    private static void Budget()
    {
        Pc good = new Pc().Run(60f);
        Check("picture: a good PC draws it eight times a second", good.Budget.Stopped == null && good.Drawn > 430 && good.Drawn <= 481, $"{good.Drawn} in a minute");
        Check("picture: never in two frames in a row", good.Closest >= 8, $"{good.Closest} frames apart");
        Pc flicker = new Pc().Run(5f, frame => frame % 2 == 0);
        Check("picture: not even when you look at it and away again", flicker.Closest >= 8 && flicker.Drawn <= 41, $"{flicker.Closest} frames apart");

        Pc bad = new Pc { Extra = Frame }.Run(60f);
        Check("picture: it stops by itself when it makes frames late", bad.Budget.Stopped != null && bad.Time < 3f && bad.Late <= 13,
            $"after {bad.Time:0.0} s and {bad.Late} late frames: {bad.Budget.Stopped}");
        Pc half = new Pc { Extra = Frame, Often = 0.5f }.Run(60f);
        Check("picture: also when only every second one does", half.Budget.Stopped != null && half.Time < 8f, $"after {half.Time:0.0} s and {half.Late} late frames");
        bool slower = false;
        var step = new Pc { Extra = Frame };
        for (int i = 0; i < 300 && step.Budget.Stopped == null; i++)
        {
            step.Run(0.01f);
            slower |= step.Budget.Rate < 8f;
        }
        Check("picture: it draws less often before it stops", slower && step.Budget.Stopped != null);

        Pc hitches = new Pc().Run(5f);
        hitches.Budget.Drew(0.002f, Frame);
        hitches.Budget.Frame(3f, Frame);
        hitches.Run(5f);
        Check("picture: one hitch from loading changes nothing", hitches.Budget.Stopped == null && hitches.Budget.Rate == 8f);
        Pc rough = new Pc { Random = 0.03f }.Run(600f);
        Check("picture: a game that is late now and then isn't blamed on it", rough.Budget.Stopped == null, $"{rough.Late} late frames in {rough.Time / 60f:0} minutes");
        Chance();
        Pc weak = new Pc { Usual = 2f * Frame }.Run(60f);
        Check("picture: a PC that can't keep up without it gets one now and then", weak.Budget.Stopped == null && weak.Budget.Rate == 3f && weak.Drawn is > 160 and < 200,
            $"{weak.Drawn} in a minute");
        weak.Usual = Frame;
        weak.Run(10f);
        Check("picture: and all of them once it does keep up", weak.Budget.Stopped == null && weak.Budget.Rate == 8f);
        Pc weaker = new Pc { Usual = 2f * Frame, Extra = 2f * Frame }.Run(60f);
        Check("picture: there too it stops when it makes things worse", weaker.Budget.Stopped != null && weaker.Time < 9f, $"after {weaker.Time:0.0} s: {weaker.Budget.Stopped}");
        int shaky = OfForty(() => new Pc { Random = 0.35f }, 300f, pc => pc.Budget.Stopped == null);
        Check("picture: a game that stutters all the time keeps it", shaky == 40, $"still there after 5 minutes in {shaky} of 40 games");
        Cost();

        Pc monitor = new Pc { Usual = 1f / 60f, Known = 0f }.Run(60f);
        Pc slowMonitor = new Pc { Usual = 1f / 60f, Known = 0f, Extra = 1f / 60f }.Run(60f);
        Check("picture: the same on a monitor", monitor.Budget.Stopped == null && slowMonitor.Budget.Stopped != null, $"after {slowMonitor.Time:0.0} s");
        Pc fast = new Pc { Usual = 1f / 240f, Known = 0f, Extra = 0.004f }.Run(60f);
        Check("picture: 240 frames a second may drop to 120 for one", fast.Budget.Stopped == null);

        bad.Budget.TryAgain();
        bool again = bad.Budget.Stopped == null && bad.Budget.Rate == 8f;
        bad.Run(60f);
        bad.Budget.TryAgain();
        Check("picture: one more try the next time you sit down, then not until the next start", again && bad.Budget.Stopped != null);
    }

    /// <summary>Frames that are late by themselves, at random. By luck more of them follow a picture now and then.</summary>
    private static void Chance()
    {
        static bool NotBlamed(Pc pc) => pc.Budget.Stopped != "frames came late because of it";
        int fair = OfForty(() => new Pc { Random = 0.05f }, 600f, pc => pc.Budget.Stopped == null);
        Check("picture: nor when every twentieth frame is late", fair == 40, $"still there after 10 minutes in {fair} of 40 games");
        fair = OfForty(() => new Pc { Random = 0.1f }, 600f, NotBlamed);
        Check("picture: nor when every tenth is", fair == 40, $"not blamed in {fair} of 40 games");
        fair = OfForty(() => new Pc { Random = 0.05f, Extra = Frame }, 60f, pc => !NotBlamed(pc) && pc.Time < 5f);
        Check("picture: in such a game it still stops when it makes frames late", fair == 40, $"within 5 s in {fair} of 40 games");
    }

    /// <summary>With two games at once and other programs busy, drawing mostly took 2 ms, but now and then 8 to 14.</summary>
    private static void Cost()
    {
        int kept = OfForty(() => new Pc { Usual = 0.0105f, Jitter = 0.002f, Render = 0.0018f, Busy = 0.2f }, 600f, pc => pc.Budget.Stopped == null);
        Check("picture: single slow ones on a busy PC don't stop it", kept == 40, $"still there after 10 minutes in {kept} of 40 games");
        Pc spell = new Pc { Render = 0.01f }.Run(1.8f);
        spell.Render = 0.0018f;
        spell.Run(5f);
        Check("picture: nor does a busy spell of nearly two seconds", spell.Budget.Stopped == null && spell.Budget.Rate == 8f);

        bool stopped = true;
        string times = "";
        foreach (float rate in new[] { 72f, 80f, 90f, 120f })
        {
            Pc costly = new Pc { Usual = 1f / rate, Known = 1f / rate, Render = 0.65f / rate }.Run(60f);
            stopped &= costly.Budget.Stopped == "drawing it takes too long" && costly.Time < 3f;
            times += $"{costly.Time:0.0} s at {rate:0} Hz, ";
        }
        Check("picture: it stops within three seconds when drawing always takes most of a frame", stopped, times + "with no late frame");
        int soon = OfForty(() => new Pc { Render = 0.65f * Frame, Extra = Frame, Often = 0.4f }, 60f, pc => pc.Budget.Stopped != null && pc.Time < 4f);
        Check("picture: also when it was drawn less often before that", soon == 40, $"within 4 s in {soon} of 40 games");
    }
}
