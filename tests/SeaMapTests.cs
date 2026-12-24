using System;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of the sea map can be tried without the game.</summary>
internal static class SeaMapTests
{
    public static void Run()
    {
        Scale();
        Ground();
        Names();
        Pointing();
        Touching();
        InTheCamera();
        Directions();
        Messages();
        TwoShips();
        WhoSeesMarks();
        GameParts();
    }

    private static bool Near(float a, float b, float within = 0.001f) => Math.Abs(a - b) < within;

    private static void Scale()
    {
        const float hearing = 150f, ball = 0.75f; // The game's own: AttackCyclops, and the red ball at full noise.
        Check("sea map: the red ball is as big as the ship is loud", Near(hearing * SeaMapRules.TrueScale, ball));
        Check("sea map: creatures are on it before they can hear the ship", SeaMapRules.Reach > hearing);
        // The game puts a blip at place * display size / scan size.
        float scan = SeaMapRules.ScanSize(1.25f, SeaMapRules.TrueScale);
        Check("sea map: a blip 100 m away is 50 cm from the middle", Near(100f * 1.25f / scan, 0.5f), $"scan size {scan}");
        Check("sea map: another display size gives the same place", Near(100f * 1.5f / SeaMapRules.ScanSize(1.5f, SeaMapRules.TrueScale), 0.5f));
        Check("sea map: a scale of nothing doesn't divide by zero", !float.IsInfinity(SeaMapRules.ScanSize(1.25f, 0f)));
        Check("sea map: the small ship shrinks to fit", Near(SeaMapRules.ShipSize(SeaMapRules.TrueScale) * 0.425f, 54f * SeaMapRules.TrueScale));
        Check("sea map: a blip stays a little beyond the reach, then goes", !SeaMapRules.TooFar(160f * 160f) && !SeaMapRules.TooFar(167f * 167f)
            && SeaMapRules.TooFar(169f * 169f));
    }

    private static void Ground()
    {
        var middle = new Vector3(1000f, 1800f, 2000f); // In chunk 7, 14, 15.
        var own = new Int3(SeaMapRules.ChunkAt(middle.x), SeaMapRules.ChunkAt(middle.y), SeaMapRules.ChunkAt(middle.z));
        Check("sea map: finds the piece the ship is over", own == new Int3(7, 14, 15), own.ToString());
        Check("sea map: also below zero", SeaMapRules.ChunkAt(-1f) == -1 && SeaMapRules.ChunkAt(0f) == 0 && SeaMapRules.ChunkAt(128f) == 1);
        SeaMapRules.Gap(middle, own, out float along, out float upDown);
        Check("sea map: no distance to the piece you are in", along == 0f && upDown == 0f);
        SeaMapRules.Gap(middle, new Int3(9, 13, 15), out along, out upDown);
        Check("sea map: the distance to another piece", Near(along, 9 * 128f - 1000f) && Near(upDown, 1800f - 14 * 128f), $"{along}, {upDown}");
        SeaMapRules.Gap(middle, new Int3(6, 14, 14), out along, out _);
        Check("sea map: and to one across the corner", Near(along, Mathf.Sqrt(104f * 104f + 80f * 80f), 0.01f), along.ToString());

        // What the look fades out has to match what is loaded: all the way along, and half of it up and down.
        Check("sea map: loads along the sea as far as you can see", SeaMapRules.InSight(middle, new Int3(9, 14, 15), 153f, 0f)
            && !SeaMapRules.InSight(middle, new Int3(9, 14, 15), 151f, 0f));
        Check("sea map: and half as far up and down", SeaMapRules.InSight(middle, new Int3(7, 13, 15), 17f, 0f)
            && !SeaMapRules.InSight(middle, new Int3(7, 13, 15), 15f, 0f));

        // Sailing back and forth over an edge must not load and drop the same piece again and again.
        bool calm = true, few = true;
        for (float x = 1000f; x < 1300f; x += 1f)
        {
            int needed = 0;
            var at = new Vector3(x, 1800f, 2000f);
            for (int i = 0; i < 20 * 20 * 6; i++)
            {
                var chunk = new Int3(i % 20, 11 + i / 400, 5 + i / 20 % 20);
                bool load = SeaMapRules.InSight(at, chunk, 130f, 24f);
                needed += load ? 1 : 0;
                calm &= !load || SeaMapRules.InSight(at + new Vector3(30f, 0f, 0f), chunk, 130f, 56f);
            }
            few &= needed <= 40;
        }
        Check("sea map: a piece isn't dropped again within 30 metres", calm);
        Check("sea map: never needs more pieces than it may have", few);
    }

    private static void Names()
    {
        Check("names: the four nearest get one next to the map", SeaMapRules.GetsName(3, false, false) && !SeaMapRules.GetsName(4, false, false));
        Check("names: marked and hunting ones too, up to six", SeaMapRules.GetsName(5, true, false) && !SeaMapRules.GetsName(6, true, false));
        Check("names: at the helm only marked and hunting ones", !SeaMapRules.GetsName(0, false, true) && SeaMapRules.GetsName(0, true, true));
        Check("names: a far one that hunts goes before a near one that doesn't", SeaMapRules.Order(true, 160f) < SeaMapRules.Order(false, 10f)
            && SeaMapRules.Order(false, 10f) < SeaMapRules.Order(false, 20f));
        Check("names: distances in tens", SeaMapRules.Rounded(84f) == 80 && SeaMapRules.Rounded(86f) == 90 && SeaMapRules.Rounded(3f) == 10
            && SeaMapRules.Rounded(158f) == 160);
        Check("names: right between two steps the distance stays as it is", SeaMapRules.Rounded(124.9f, 130) == 130
            && SeaMapRules.Rounded(125.1f, 120) == 120 && SeaMapRules.Rounded(122.9f, 130) == 120
            && SeaMapRules.Rounded(127.1f, 120) == 130 && SeaMapRules.Rounded(124f, 0) == 120 && SeaMapRules.Rounded(4f, 10) == 10
            && SeaMapRules.Rounded(60f, 120) == 60);
        Check("names: two rows are clear of each other, one on the other isn't", SeaMapRules.IsClear(0f, 0.024f, 0.2f, 0.024f)
            && !SeaMapRules.IsClear(0.1f, 0.01f, 0.2f, 0.024f) && SeaMapRules.IsClear(0.25f, 0f, 0.2f, 0.024f));
        Check("names: one tone per creature in 30 seconds", !SeaMapRules.MayWarn(129f, 100f) && SeaMapRules.MayWarn(130f, 100f));
        Check("names: red goes when the other game has been quiet for a while", SeaMapRules.IsStale(0.9f, 103.5f, 100f)
            && !SeaMapRules.IsStale(0.9f, 102.5f, 100f) && !SeaMapRules.IsStale(0f, 200f, 100f));
    }

    private static void Pointing()
    {
        Vector3 from = new(1f, 2f, 3f), forward = new(0f, 0f, 1f);
        Vector3 Beside(float degrees, float metres) =>
            from + new Vector3((float)Math.Sin(degrees * Math.PI / 180), 0f, (float)Math.Cos(degrees * Math.PI / 180)) * metres;
        Check("pointing: within four degrees", SeaMapRules.Aim(from, forward, Beside(3.8f, 1f)) > 0f && SeaMapRules.Aim(from, forward, Beside(4.2f, 1f)) == 0f);
        Check("pointing: not at what is behind you or far away", SeaMapRules.Aim(from, forward, Beside(180f, 1f)) == 0f
            && SeaMapRules.Aim(from, forward, Beside(0f, 2.1f)) == 0f && SeaMapRules.Aim(from, forward, from) == 0f);
        Check("pointing: the straightest wins, not the nearest",
            SeaMapRules.Aim(from, forward, Beside(1f, 1.9f)) > SeaMapRules.Aim(from, forward, Beside(3f, 0.5f)));

        // The pilot's chair behind a blip, seen from beside the map. The game finds it straight ahead (-1), or with a ball
        // of 15 cm, or of 50 cm with the VR laser.
        Check("pointing: a blip goes before the chair behind it", SeaMapRules.IsNearer(0.9f, 1.2f, -1f) && SeaMapRules.IsNearer(0.9f, 0.9f, 0.15f));
        Check("pointing: also when the laser's wide ball touches the chair early, or from the start",
            SeaMapRules.IsNearer(0.9f, 0.3f, 0.5f) && SeaMapRules.IsNearer(0.9f, 0f, 0.5f));
        Check("pointing: something in front of the blip keeps its press", !SeaMapRules.IsNearer(0.9f, 0.6f, -1f)
            && !SeaMapRules.IsNearer(0.9f, 0.4f, 0.15f) && !SeaMapRules.IsNearer(1.5f, 0.3f, 0.5f));
    }

    private static void Touching()
    {
        var touch = new BlipTouch();
        Vector3 blip = new(-1.5f, 0.6f, -24.2f);
        Vector3 Off(float metres) => blip + new Vector3(0f, metres, 0f);
        bool Finger(float now, float metres) => touch.Step(now, Off(metres), blip);
        Check("touching: a hand that appears on a blip does nothing", !Finger(1f, 0.01f) && !Finger(1.1f, 0.05f) && !Finger(1.2f, 0.01f));
        Check("touching: one that comes from outside does, once", !Finger(2f, 0.1f) && !Finger(2.1f, 0.05f) && Finger(2.2f, 0.02f)
            && !Finger(2.3f, 0.02f) && !Finger(2.4f, 0.05f) && !Finger(2.5f, 0.02f));
        Check("touching: not again right away", !Finger(2.55f, 0.1f) && !Finger(2.6f, 0.02f) && Finger(2.8f, 0.02f));
        Finger(4f, 0.1f);
        touch.Lost();
        Check("touching: a hand that was lost has to come from outside again", !Finger(4.1f, 0.02f));
        Check("touching: nothing on the map to touch", !touch.Step(5f, Off(0.1f), null) && Finger(5.1f, 0.02f));

        // The ship turns, and a blip sweeps through a finger that rests over the map.
        Vector3 rest = Off(0f);
        bool Blip(float now, float metres) => touch.Step(now, rest, Off(metres));
        Check("touching: a blip that drifts into a resting finger isn't touched", !Blip(6f, 0.1f) && !Blip(6.1f, 0.05f) && !Blip(6.2f, 0.02f)
            && !Blip(6.3f, 0f) && !Blip(6.4f, -0.02f));
        Check("touching: also not when the hand trembles a little towards it", !touch.Step(6.5f, Off(0.015f), Off(0.03f)));
        Check("touching: but it is when the finger then goes for it", !Blip(7f, 0.1f) && !Blip(7.1f, 0.06f)
            && touch.Step(7.2f, Off(0.04f), Off(0.06f)));
    }

    private static void InTheCamera()
    {
        Vector3 from = new(3f, -80f, 5f), ahead = Vector3.forward;
        Vector3 At(float degrees, float metres) =>
            from + new Vector3((float)Math.Sin(degrees * Math.PI / 180), 0f, (float)Math.Cos(degrees * Math.PI / 180)) * metres;
        Check("camera: what is in the middle is meant", SeaMapRules.Beside(from, ahead, At(0f, 150f)) < 0.1f && SeaMapRules.Beside(from, ahead, At(6f, 150f)) < 7f);
        Check("camera: what is beside it isn't", float.IsPositiveInfinity(SeaMapRules.Beside(from, ahead, At(8f, 150f)))
            && float.IsPositiveInfinity(SeaMapRules.Beside(from, ahead, At(30f, 15f))));
        Check("camera: a large body close by is meant with its middle further out", SeaMapRules.Beside(from, ahead, At(25f, 12f)) < 26f);
        Check("camera: nothing behind you", float.IsPositiveInfinity(SeaMapRules.Beside(from, ahead, At(180f, 3f)))
            && float.IsPositiveInfinity(SeaMapRules.Beside(from, ahead, At(95f, 1f))) && float.IsPositiveInfinity(SeaMapRules.Beside(from, ahead, from)));
        Check("camera: the straighter one wins", SeaMapRules.Beside(from, ahead, At(1f, 100f)) < SeaMapRules.Beside(from, ahead, At(5f, 20f)));
    }

    private static void Directions()
    {
        // The bow is at negative z, starboard at negative x.
        Check("clock: ahead, starboard, astern, port", SeaMapRules.Hour(new Vector3(0f, 0f, -50f)) == 12 && SeaMapRules.Hour(new Vector3(-50f, 0f, 0f)) == 3
            && SeaMapRules.Hour(new Vector3(0f, 0f, 50f)) == 6 && SeaMapRules.Hour(new Vector3(50f, 0f, 0f)) == 9);
        bool all = true;
        for (int hour = 1; hour <= 12; hour++)
        {
            for (int off = -14; off <= 14; off += 7)
            {
                double angle = (hour * 30 + off) * Math.PI / 180;
                int got = SeaMapRules.Hour(new Vector3(-(float)Math.Sin(angle), 0f, -(float)Math.Cos(angle)) * 70f);
                all &= got == hour;
            }
        }
        Check("clock: every hour, also a bit beside it", all);
        string below = SeaMapRules.Direction(new Vector3(-60f, -50f, -35f));
        Check("clock: the whole line", below == "2 o'clock, 90 m, below", below);
        string level = SeaMapRules.Direction(new Vector3(0f, 20f, -80f));
        Check("clock: nothing about height when it is about level", level == "12 o'clock, 80 m", level);
        string above = SeaMapRules.Direction(new Vector3(0f, 40f, 0f));
        Check("clock: right above", above == "right above, 40 m", above);
    }

    private static void Messages()
    {
        Guid creature = Guid.NewGuid(), ship = Guid.NewGuid();
        ShipBites.PackIds(creature, ship, out Vector3 position, out Quaternion rotation);
        Check("marks: the creature and the ship arrive", ShipBites.UnpackIds(position, rotation, out Guid got, out byte[] start) && got == creature
            && ShipBites.StartsWith(ship, start) && !ShipBites.StartsWith(Guid.NewGuid(), start));
        Check("marks: the message's number is one that passes through the server",
            PeerEvents.SeaMark >= HandCodec.FirstEvent && PeerEvents.SeaMark <= HandCodec.LastEvent);

        byte almostOver = SeaMapMarks.RepeatWith(9.3f), full = SeaMapMarks.RepeatWith(120f);
        Check("marks: a new one lasts two minutes", Near(SeaMapMarks.SecondsLeft(SeaMapMarks.Place), 120f));
        Check("marks: whoever joins late gets only the time that is left", almostOver >= SeaMapMarks.Repeat
            && Near(SeaMapMarks.SecondsLeft(almostOver), 10f) && Near(SeaMapMarks.SecondsLeft(full), 120f), $"{almostOver}, {full}");
        Check("marks: a strange number doesn't make one last longer", Near(SeaMapMarks.SecondsLeft(255), 120f)
            && SeaMapMarks.RepeatWith(-5f) == SeaMapMarks.Repeat && SeaMapMarks.RepeatWith(1000f) == full);
    }

    private static void TwoShips()
    {
        Guid reaper = Guid.NewGuid(), ship = Guid.NewGuid(), other = Guid.NewGuid();
        ShipBites.PackIds(reaper, ship, out Vector3 position, out Quaternion rotation);
        ShipBites.UnpackIds(position, rotation, out _, out byte[] first);
        byte[] second = ShipBites.StartOf(other);
        SeaMapMarks.Mark forFirst = new() { Id = reaper, ShipStart = ShipBites.StartOf(ship) }, forSecond = new() { Id = reaper, ShipStart = second };
        SeaMapMarks.Marks.Add(forFirst);
        Check("marks: one for another ship isn't taken for this ship's", SeaMapMarks.Of(reaper, first) == forFirst
            && SeaMapMarks.Of(reaper, second) == null && SeaMapMarks.Of(Guid.NewGuid(), first) == null);
        SeaMapMarks.Marks.Add(forSecond);
        Check("marks: each ship has its own on the same creature", SeaMapMarks.Of(reaper, first) == forFirst && SeaMapMarks.Of(reaper, second) == forSecond);
        SeaMapMarks.Marks.Clear();
    }

    private static void WhoSeesMarks()
    {
        PeerCheck.Clear();
        bool nobody = PeerCheck.AnyoneSeesMarks;
        PeerCheck.Heard(1, new ModVersion(0, 4, 0), true);
        Check("marks: not 'for the driver' when nobody else can see them", !nobody && !PeerCheck.AnyoneSeesMarks);
        PeerCheck.Heard(2, new ModVersion(0, 5, 0), true);
        bool newer = PeerCheck.AnyoneSeesMarks;
        PeerCheck.Forget(2);
        Check("marks: but as soon as one can, and until that one leaves", newer && !PeerCheck.AnyoneSeesMarks);
        PeerCheck.Clear();
    }

    private static void GameParts()
    {
        Check("sea map: the game's list of blips is there", SeaMap.Resolve());
    }
}
