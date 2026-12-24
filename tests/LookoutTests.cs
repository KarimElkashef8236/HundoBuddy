using System;
using System.Collections.Generic;
using HarmonyLib;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The outside cameras for a passenger, the lookout lamp and the copilot's finger buttons.</summary>
internal static class LookoutTests
{
    public static void Run()
    {
        Check("lookout: the game's own parts were found", CameraStand.Resolve() && CameraLamp.Resolve());
        StandingStill();
        WhoseKeys();
        Readout();
        LampMessages();
        LampMoves();
        Beam();
        CopilotButtons();
    }

    /// <summary>Plays the frames of a visit to the cameras. Returns whether the stick works afterwards.</summary>
    private static bool Play(ref bool holding, bool connected, params (bool Looking, bool Alive, bool? Game)[] frames)
    {
        foreach ((bool looking, bool alive, bool? game) in frames)
        {
            connected = game ?? connected; // What the game itself does with the stick.
            switch (CameraStand.Next(holding, looking, alive, connected))
            {
                case CameraStand.Step.Hold: holding = true; connected = false; break;
                case CameraStand.Step.GiveBack: holding = false; connected = true; break;
                case CameraStand.Step.Forget: holding = false; break;
            }
        }
        return connected;
    }

    private static void StandingStill()
    {
        bool holding = false;
        bool during = Play(ref holding, true, (true, true, null), (true, true, null));
        Check("lookout: at a camera the stick doesn't move you", !during && holding);
        Check("lookout: afterwards it does", Play(ref holding, during, (false, true, null)) && !holding);

        holding = false;
        bool dead = Play(ref holding, true, (true, true, null), (false, false, false), (false, false, null));
        Check("lookout: dying at a camera leaves the stick to the game", !dead && !holding);
        Check("lookout: which gives it back", Play(ref holding, dead, (false, true, null), (false, true, true)) && !holding);

        holding = false;
        Check("lookout: a stick the game took away isn't given back early",
            !Play(ref holding, false, (true, true, null), (false, true, null)) && !holding);
        Check("lookout: the game giving it back at a camera doesn't make you walk",
            !Play(ref holding, false, (true, true, null), (true, true, true)) && holding);
        holding = false;
        Check("lookout: without a camera nothing happens", CameraStand.Next(false, false, true, false) == CameraStand.Step.None
            && CameraStand.Next(false, false, false, false) == CameraStand.Step.None);
    }

    /// <summary>Something that can have the game's input, like the cameras, the chat or a menu.</summary>
    private sealed class Listener : IInputHandler
    {
        public bool HandleInput() => true;
        public bool HandleLateInput() => true;
        public void OnFocusChanged(InputFocusMode mode) { }
    }

    private static void WhoseKeys()
    {
        // The game's own list. Its Push also switches objects on and off, which needs the engine.
        var input = new InputHandlerStack();
        Type entry = AccessTools.Inner(typeof(InputHandlerStack), "Wrapper");
        object list = AccessTools.Field(typeof(InputHandlerStack), "stack").GetValue(input);
        void Push(IInputHandler handler) => AccessTools.Method(list.GetType(), "Push").Invoke(list, new[] { Activator.CreateInstance(entry, handler) });

        IInputHandler feet = new Listener(), cameras = new Listener(), chat = new Listener();
        Push(feet);
        bool closed = CameraStand.HaveInput(input, cameras);
        Push(cameras);
        Check("lookout: the button that marks works at a camera", CameraStand.HaveInput(input, cameras) && !closed);
        Push(chat);
        Check("lookout: typing in the chat there marks nothing", !CameraStand.HaveInput(input, cameras));
        Check("lookout: nor does anything before the game listens at all", !CameraStand.HaveInput(null, cameras));
    }

    private static void Readout()
    {
        Check("lookout: a heading is a whole number from 0 to 359", CameraReadout.Heading(-150f) == 210 && CameraReadout.Heading(359.7f) == 0
            && CameraReadout.Heading(-0.2f) == 0 && CameraReadout.Heading(180f) == 180 && CameraReadout.Heading(-180f) == 180);
        Check("lookout: and has a name", CameraReadout.Point(0) == "N" && CameraReadout.Point(22) == "N" && CameraReadout.Point(23) == "NE"
            && CameraReadout.Point(210) == "SW" && CameraReadout.Point(337) == "NW" && CameraReadout.Point(338) == "N" && CameraReadout.Point(359) == "N");
        Check("lookout: north is the game's north, and east is right of it", CameraReadout.Heading(HelmCameras.LevelYaw(new Vector3(0f, -0.5f, 1f), 0f)) == 0
            && CameraReadout.Heading(HelmCameras.LevelYaw(new Vector3(1f, 0f, 0f), 0f)) == 90);
        string vr = CameraReadout.With("Keel\n<size=55%>Buttons</size>", 45, 85), monitor = CameraReadout.With("Keel", 7, 0);
        Check("lookout: it goes under the camera's name and leaves the buttons' line at the end",
            vr.StartsWith("Keel\n", StringComparison.Ordinal) && vr.Contains("NE 045") && vr.Contains("85 m") && vr.EndsWith("\n<size=55%>Buttons</size>", StringComparison.Ordinal), vr);
        Check("lookout: also without a line for the buttons", monitor.Contains("N 007") && monitor.Split('\n').Length == 2, monitor);
    }

    private static Quaternion Around(Vector3 axis, float degrees)
    {
        double half = degrees * Math.PI / 360;
        axis = axis.normalized * (float)Math.Sin(half);
        return new Quaternion(axis.x, axis.y, axis.z, (float)Math.Cos(half));
    }

    private static void LampMessages()
    {
        bool same = LampRules.Pack(0, false) != 0;
        for (int index = 0; index < 3; index++)
        {
            foreach (bool half in new[] { false, true })
            {
                byte state = LampRules.Pack(index, half);
                same &= LampRules.IsOn(state) && LampRules.Index(state) == index && LampRules.IsHalf(state) == half;
            }
        }
        Check("lamp: a message says which camera and how bright", same && !LampRules.IsOn(0));

        byte on = LampRules.Pack(1, false), other = LampRules.Pack(2, false);
        Check("lamp: going on, off or to another camera is told at once",
            LampRules.IsDue(0, on, 0f, 0f) && LampRules.IsDue(on, 0, 0f, 0f) && LampRules.IsDue(on, other, 0f, 0f));
        Check("lamp: off is told once", !LampRules.IsDue(0, 0, 90f, 1000f));
        Check("lamp: a lamp that hangs still only says that it is there", !LampRules.IsDue(on, on, 0.3f, 1f) && LampRules.IsDue(on, on, 0f, 1.6f));
        Check("lamp: missing two of those doesn't put it out", LampRules.SilentFor > 3 * LampRules.StillThere);

        int sent = 0;
        float at = -10f, told = 0f;
        for (int frame = 0; frame < 900; frame++)
        {
            float now = frame / 90f, angle = now * 40f; // Turning all the time.
            if (LampRules.IsDue(on, on, angle - told, now - at))
            {
                sent++;
                at = now;
                told = angle;
            }
        }
        Check("lamp: turning it takes at most five messages a second", sent <= 51 && sent >= 45, $"{sent} in 10 s");
    }

    private static void LampMoves()
    {
        Quaternion a = Around(Vector3.up, 20f), b = Around(Vector3.up, 60f);
        Check("lamp: angles are measured right", Math.Abs(LampRules.Degrees(a, b) - 40f) < 0.05f && LampRules.Degrees(a, a) < 0.1f,
            $"{LampRules.Degrees(a, b)}");
        var turned = new Quaternion(-b.x, -b.y, -b.z, -b.w); // The same direction, written the other way.
        Check("lamp: it takes the short way round", LampRules.Degrees(a, turned) < 41f
            && Math.Abs(LampRules.Degrees(a, LampRules.Between(a, turned, 0.5f)) - 20f) < 0.1f);

        // A camera that turns 30 degrees a second, told five times a second and not quite evenly.
        foreach (float hz in new[] { 72f, 120f })
        {
            var turn = new LampTurn();
            turn.Jump(Around(Vector3.up, 0f));
            var random = new System.Random(7);
            float next = 0.2f, slowest = float.MaxValue, fastest = 0f, behind = 0f;
            Quaternion last = turn.At(0f);
            for (int frame = 1; frame < 6 * hz; frame++)
            {
                float now = frame / hz;
                if (now >= next)
                {
                    turn.Aim(Around(Vector3.up, 30f * now), now);
                    next += 0.2f + (float)(random.NextDouble() - 0.5) * 0.04f;
                }
                Quaternion shown = turn.At(now);
                if (now > 2f)
                {
                    float speed = LampRules.Degrees(last, shown) * hz;
                    slowest = Math.Min(slowest, speed);
                    fastest = Math.Max(fastest, speed);
                    behind = Math.Max(behind, LampRules.Degrees(shown, Around(Vector3.up, 30f * now)));
                }
                last = shown;
            }
            Check($"lamp: it turns evenly between messages ({hz:F0} Hz)", slowest > 15f && fastest < 45f, $"{slowest:F0} to {fastest:F0} degrees a second");
            Check($"lamp: and isn't far behind ({hz:F0} Hz)", behind < 16f, $"{behind:F1} degrees");
        }

        var still = new LampTurn();
        still.Jump(a);
        still.Aim(b, 5f);
        Check("lamp: it ends where the last message said", LampRules.Degrees(still.At(5.3f), b) < 0.1f && LampRules.Degrees(still.At(900f), b) < 0.1f);
        still.Jump(a);
        Check("lamp: another camera's beam doesn't sweep over", LampRules.Degrees(still.At(900f), a) < 0.1f);
        Check("lamp: a rotation that can't be is refused", !LampRules.TryUnit(new Quaternion(0f, 0f, 0f, 0f), out _)
            && !LampRules.TryUnit(new Quaternion(1e20f, 0f, 0f, 0f), out _) && LampRules.TryUnit(new Quaternion(0f, 0.6f, 0f, 0.6f), out Quaternion unit)
            && Math.Abs(unit.y * unit.y + unit.w * unit.w - 1f) < 1e-5f);
    }

    private static void Beam()
    {
        // The camera's lamp and the floodlight, as they are in the game.
        Vector3 scale = LampRules.BeamScale(55f, 60f, 65f);
        double edge = Math.Atan(scale.x * Math.Tan(32.5 * Math.PI / 180) / scale.z) * 180 / Math.PI;
        Check("lamp: the visible beam is as wide and long as the light", Math.Abs(edge - 30) < 0.01 && scale.z == 55f && scale.x == scale.y, $"{edge:F2} degrees");
        Check("lamp: from inside the beam you don't see it", LampRules.SeenFrom(new Vector3(0f, -9f, 21f), 30f) == 0f && LampRules.SeenFrom(Vector3.zero, 30f) == 0f);
        Check("lamp: from beside it you do", LampRules.SeenFrom(new Vector3(0f, -20f, 21f), 30f) == 1f && LampRules.SeenFrom(new Vector3(0f, 0f, -5f), 30f) == 1f);
        float half = LampRules.SeenFrom(new Vector3(10f * (float)Math.Tan(34 * Math.PI / 180), 0f, 10f), 30f);
        Check("lamp: and it fades in between", half > 0.4f && half < 0.6f, $"{half:F2}");

        float most = 0f;
        foreach (float away in new[] { 0.03f, 0.3f, 0.9f })
        {
            foreach (Vector3 to in new[] { Vector3.back, Vector3.left, Vector3.right, Vector3.up, Vector3.down, Vector3.forward })
            {
                most = Math.Max(most, LampRules.SeenFrom(to * away, 30f));
            }
        }
        Check("lamp: at the same camera you don't see it, wherever your head is", most == 0f, $"{most:F2}");
        float before = 0f, step = 0f;
        for (float away = 0f; away < 4f; away += 0.01f)
        {
            float seen = LampRules.SeenFrom(Vector3.back * away, 30f);
            step = Math.Max(step, Math.Abs(seen - before));
            before = seen;
        }
        Check("lamp: further away it comes slowly, not all at once", before == 1f && step < 0.02f, $"{step:F3} per cm");
    }

    private static void CopilotButtons()
    {
        Check("copilot: standing at the map brings the buttons", CopilotLayout.IsThere(new Vector3(-1.35f, 0.85f, -23.55f), false));
        Check("copilot: sitting at the helm or walking by doesn't", !CopilotLayout.IsThere(new Vector3(-0.05f, 1.09f, -23.66f), false)
            && !CopilotLayout.IsThere(new Vector3(-0.6f, 0.85f, -21.5f), false));
        Check("copilot: nor does the lower deck", !CopilotLayout.IsThere(new Vector3(-1.35f, -1.9f, -23.55f), false));
        Check("copilot: they stay when you lean back a little", CopilotLayout.IsThere(new Vector3(-1.2f, 0.8f, -22.1f), true)
            && !CopilotLayout.IsThere(new Vector3(-1.2f, 0.8f, -22.1f), false));

        var spots = new List<HelmPadLayout.Spot> { CopilotLayout.Fire };
        foreach (HelmPadLayout.Spot spot in new[] { HelmPadLayout.Cameras, HelmPadLayout.Silent, HelmPadLayout.Decoy, HelmPadLayout.Sonar, HelmPadLayout.Shield })
        {
            spots.Add(spot.Moved(CopilotLayout.Shift));
        }
        bool apart = true;
        for (int i = 0; i < spots.Count; i++)
        {
            for (int j = 0; j < i; j++)
            {
                HelmPadLayout.Spot a = spots[i], b = spots[j];
                apart &= Math.Abs(a.X - b.X) >= (a.Width + b.Width) / 2 || Math.Abs(a.Y - b.Y) >= (a.Height + b.Height) / 2;
            }
        }
        Check("copilot: no two finger buttons overlap", apart);
        Check("copilot: the sixth is big enough for a finger, too", CopilotLayout.Fire.Height * HelmPadLayout.UnitSize >= 0.06f);

        // In the ship's axes: the bow is at -z and starboard at -x, so -x is on your right.
        Vector3 map = new(-1.35f, 0.53f, -24.37f);
        const float MapRadius = 0.65f;
        float fromMap = float.MaxValue, fromGlass = float.MaxValue, bearing = float.MaxValue, reach = 0f, pilot = float.MinValue;
        foreach (float height in new[] { 0.2f, 0.7f, 0.85f, 1.4f })
        {
            Vector3 eyes = CopilotLayout.Eyes(height), centre = CopilotLayout.Centre(height);
            Vector3 forward = (centre - eyes).normalized, across = Vector3.Cross(Vector3.up, forward).normalized, up = Vector3.Cross(forward, across);
            Vector3 shoulder = eyes + new Vector3(-0.18f, -0.28f, 0.02f);
            foreach (HelmPadLayout.Spot spot in spots)
            {
                Vector3 At(float x, float y) => centre + (across * (spot.X + x * spot.Width / 2) + up * (spot.Y + y * spot.Height / 2)) * HelmPadLayout.UnitSize;
                reach = Math.Max(reach, (At(0, 0) - shoulder).magnitude);
                foreach (int x in new[] { -1, 1 })
                {
                    foreach (int y in new[] { -1, 1 })
                    {
                        Vector3 corner = At(x, y);
                        fromMap = Math.Min(fromMap, (float)Math.Sqrt(Math.Pow(corner.x - map.x, 2) + Math.Pow(corner.z - map.z, 2)));
                        // The inside of the starboard window, from the ship's colliders: x -2.23 at z -23.8, x -1.88 at z -24.4.
                        fromGlass = Math.Min(fromGlass, (corner.x + 2.23f + (corner.z + 23.8f) * 0.583f) * 0.864f);
                        bearing = Math.Min(bearing, (float)(Math.Atan2(eyes.x - corner.x, eyes.z - corner.z) * 180 / Math.PI));
                        pilot = Math.Max(pilot, corner.x);
                    }
                }
            }
        }
        float mapEdge = (float)(Math.Asin(MapRadius / (map - CopilotLayout.Eyes(0.53f)).magnitude) * 180 / Math.PI);
        Check("copilot: the buttons hang beside the map, not over it", fromMap > MapRadius, $"{fromMap * 100:F0} cm from its middle");
        Check("copilot: and don't hide it, nor the ship's own buttons behind it", bearing > mapEdge, $"they start at {bearing:F0} degrees, the map ends at {mapEdge:F0}");
        Check("copilot: they don't touch the window", fromGlass > 0.12f, $"{fromGlass * 100:F0} cm");
        Check("copilot: they stay out of the pilot's reach", pilot < -1.5f, $"{pilot:F2}");
        Check("copilot: they are within your own", reach < 0.7f, $"{reach * 100:F0} cm from the shoulder");
    }
}
