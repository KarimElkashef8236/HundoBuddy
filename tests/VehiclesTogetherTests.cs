using System;
using System.Reflection;
using HarmonyLib;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of the vehicles with two players can be tried without the game.</summary>
internal static class VehiclesTogetherTests
{
    public static void Run()
    {
        Launch();
        Rocks();
        TwoDrills();
        Rocket();
        Hits();
        GameParts();
        NitroxParts();
    }

    private static void Launch()
    {
        // A ship at full speed, seen in uneven frames, as when a friend steers it.
        var random = new System.Random(3);
        var speed = new Vector3(0f, -1f, 9.4f);
        var ride = new LaunchRide(new Vector3(100f, -50f, 20f));
        Vector3 hatch = new(100f, -50f, 20f), way = Vector3.zero;
        float worst = 0f;
        for (int i = 0; i < 70; i++)
        {
            float frame = 0.011f, jitter = (float)(random.NextDouble() - 0.5) * 0.04f;
            hatch += speed * frame;
            way = ride.Tick(hatch + new Vector3(0f, 0f, jitter), frame);
            if (i > 40) worst = Mathf.Max(worst, (ride.Speed - speed).magnitude);
        }
        Check("launch: the vehicle goes the ship's way", (way - speed * 0.77f).magnitude < 0.05f, way.ToString("F3"));
        Check("launch: it leaves with about the ship's speed, even when that looks uneven", worst < 0.5f && ride.Sails, worst.ToString("F2"));

        var still = new LaunchRide(Vector3.zero);
        for (int i = 1; i <= 60; i++) still.Tick(new Vector3(0f, 0.002f * i, 0f), 0.011f);
        Check("launch: a ship that only drifts gives no push", !still.Sails, still.Speed.ToString("F3"));

        var jump = new LaunchRide(Vector3.zero);
        jump.Tick(new Vector3(0f, 0f, 0.05f), 0.011f);
        Vector3 before = jump.Speed;
        Vector3 after = jump.Tick(new Vector3(0f, 0f, 5f), 0.011f);
        Check("launch: a ship put back in its place takes the vehicle along, but doesn't throw it", after.z == 5f && jump.Speed == before);
        jump.Tick(new Vector3(0f, 0f, 5f), 0f);
        Check("launch: a frame without time changes nothing", jump.Speed == before);

        // In the other games: some seconds in the hatch, and then the drop, seen late.
        static float Lasts(float inHatch, float frame)
        {
            var launch = new FriendLaunch();
            float time = 0f;
            while (time < 99f && launch.Goes(time < inHatch, frame)) time += frame;
            return time;
        }
        Check("launch: a friend's vehicle and the ship can't hurt each other until it is well away", Lasts(8f, 0.011f) is > 12.9f and < 13.1f
            && Lasts(8f, 0.03f) is > 12.9f and < 13.1f, Lasts(8f, 0.011f).ToString("F2"));
        Check("launch: one that never leaves doesn't keep that for good", Lasts(99f, 0.011f) is > 29.9f and < 30.1f, Lasts(99f, 0.011f).ToString("F2"));
    }

    private static void Rocks()
    {
        float[] mine = { 200f, 0f, 50f }, theirs = { 195f, 120f, 80f };
        DrillRules.News news = DrillRules.Merge(mine, theirs);
        Check("rocks: what either of you drilled away stays away", news == DrillRules.News.Hit && theirs[0] == 195f && theirs[1] == 0f && theirs[2] == 50f, string.Join(", ", theirs));
        Check("rocks: my own list is left to Nitrox", mine[0] == 200f && mine[1] == 0f && mine[2] == 50f);

        theirs = new[] { 200f, 200f, 200f };
        Check("rocks: one that is made whole again becomes whole", DrillRules.Merge(mine, theirs) == DrillRules.News.None && theirs[1] == 200f);
        theirs = new[] { 10f, 20f };
        Check("rocks: a list that doesn't fit is left alone", DrillRules.Merge(mine, theirs) == DrillRules.News.None && theirs[0] == 10f);

        Check("rocks: each broke what the other had left, so it is finished", DrillRules.Merge(new[] { 0f, 5f }, new[] { 10f, 0f }) == DrillRules.News.Finished);
        Check("rocks: the friend's last hit is his to finish", DrillRules.Merge(new[] { 0f, 5f }, new[] { 0f, 0f }) == DrillRules.News.Hit);
        Check("rocks: my last hit is mine to finish", DrillRules.Merge(new[] { 0f, 0f }, new[] { 0f, 5f }) == DrillRules.News.Hit);
    }

    /// <summary>Two players on one rock, with a delay between them. Both must end with the same rock, and it must end.</summary>
    private static void TwoDrills()
    {
        var random = new System.Random(5);
        int same = 0, ended = 0, back = 0;
        const int Tries = 300, Delay = 2;
        for (int t = 0; t < Tries; t++)
        {
            float[][] left = { new[] { 200f, 200f, 200f }, new[] { 200f, 200f, 200f } };
            var mail = new System.Collections.Generic.Queue<(int At, int To, float[] List)>();
            bool[] finishes = new bool[2];
            for (int step = 0; step < 400; step++)
            {
                for (int player = 0; player < 2; player++)
                {
                    int piece = Array.FindIndex(left[player], l => l > 0f);
                    if (player == 1) piece = Array.FindLastIndex(left[player], l => l > 0f);
                    if (piece < 0 || random.Next(3) > 0) continue;
                    left[player][piece] = Math.Max(0f, left[player][piece] - 5f);
                    finishes[player] |= Array.TrueForAll(left[player], l => l <= 0f);
                    mail.Enqueue((step + Delay, 1 - player, (float[])left[player].Clone()));
                }
                while (mail.Count > 0 && mail.Peek().At <= step)
                {
                    (_, int to, float[] list) = mail.Dequeue();
                    finishes[to] |= DrillRules.Merge(left[to], list) == DrillRules.News.Finished;
                    for (int i = 0; i < 3; i++) back += list[i] > left[to][i] ? 1 : 0;
                    left[to] = list;
                }
            }
            same += left[0][0] == left[1][0] && left[0][1] == left[1][1] && left[0][2] == left[1][2] ? 1 : 0;
            ended += finishes[0] || finishes[1] ? 1 : 0;
        }
        Check("rocks: with two drills, nothing ever comes back", back == 0, back.ToString());
        Check("rocks: with two drills, both see the same in the end", same == Tries, $"{same} of {Tries}");
        Check("rocks: with two drills, somebody always clears the empty rock away", ended == Tries, $"{ended} of {Tries}");
    }

    private static void Rocket()
    {
        var button = new PressTwice();
        Check("rocket: the first press asks", button.Press(100f) == PressTwice.Answer.Ask);
        Check("rocket: a finger that slips twice isn't an answer", button.Press(100.3f) == PressTwice.Answer.Slipped);
        Check("rocket: the second press is", button.Press(104f) == PressTwice.Answer.Sure);
        Check("rocket: after that it asks again", button.Press(105f) == PressTwice.Answer.Ask);
        Check("rocket: too late asks again", button.Press(120f) == PressTwice.Answer.Ask);
        button.Forget();
        Check("rocket: a new session asks again", button.Press(122f) == PressTwice.Answer.Ask);
        Vector3 cockpit = new(10f, 90f, 10f);
        Check("rocket: who is in the cockpit", RocketCrew.IsInside(new Vector3(13f, 88f, 12f), cockpit, 5.05f) && !RocketCrew.IsInside(new Vector3(10f, 84.5f, 10f), cockpit, 5.05f));
    }

    private static void Hits()
    {
        Check("hits: a scratch, a bump and a bite sound different", VehicleHits.Loudness(3f) == 0 && VehicleHits.Loudness(20f) == 1 && VehicleHits.Loudness(80f) == 2);
    }

    private static void GameParts()
    {
        string missing = "";
        foreach ((Type type, string name) in new[]
        {
            (typeof(LiveMixin), "loopingDamageEffectObj"), (typeof(Drillable), "timeLastDrilled"), (typeof(Drillable), "renderers"),
            (typeof(Exosuit), "leftArm"), (typeof(Exosuit), "rightArm"), (typeof(Vehicle), "steeringWheelYaw"), (typeof(Vehicle), "quickSlotCharge"),
            (typeof(VehicleDockingBay), "startPosition"), (typeof(VehicleDockingBay), "startRotation"), (typeof(VehicleDockingBay), "timeDockingStarted"),
            (typeof(ExosuitClawArm), "exosuit"), (typeof(ExosuitGrapplingArm), "exosuit"), (typeof(LaunchRocket), "forcedRocketReady"),
        })
        {
            if (AccessTools.Field(type, name) == null) missing += $" {type.Name}.{name}";
        }
        foreach ((Type type, string name) in new[] { (typeof(Drillable), "DestroySelf"), (typeof(LaunchRocket), "IsRocketReady") })
        {
            if (AccessTools.Method(type, name) == null) missing += $" {type.Name}.{name}";
        }
        Check("game: everything for vehicles with two players was found", missing == "", missing);
        string sound = "";
        try { if (!Emitters.Resolve()) sound = "not resolved"; } catch (Exception e) { sound = e.Message; }
        Check("game: how a sound is stopped was found", sound == "", sound);
    }

    private static void NitroxParts()
    {
        WireTests.LoadNitrox();
        string missing = "";
        try
        {
            if (!(NitroxBridge.Vehicles.ResolveRocks() & NitroxBridge.Vehicles.ResolveSounds() & NitroxBridge.Vehicles.ResolveLaunch())) missing = "not resolved";
        }
        catch (Exception e)
        {
            missing = e.Message;
        }
        Check("Nitrox: everything for vehicles with two players was found", missing == "", missing);

        // Nitrox reads the list again after it was changed, so it has to be the same one and not a copy.
        Assembly model = Assembly.Load("Nitrox.Model.Subnautica");
        Type rock = model.GetType("Nitrox.Model.Subnautica.DataStructures.GameLogic.Entities.Metadata.DrillableMetadata", true);
        object news = Activator.CreateInstance(rock, new[] { 200f, 40f }, 123f);
        DrillRules.Merge(new[] { 100f, 60f }, NitroxBridge.Vehicles.PiecesOf(news));
        float[] now = NitroxBridge.Vehicles.PiecesOf(news);
        Check("Nitrox: a rock's news can be changed before Nitrox reads it", now[0] == 100f && now[1] == 40f, string.Join(", ", now));

        Type idType = Assembly.Load("Nitrox.Model").GetType("Nitrox.Model.DataStructures.NitroxId", true);
        object id = Activator.CreateInstance(idType, Guid.NewGuid().ToByteArray());
        object launch = Activator.CreateInstance(model.GetType("Nitrox.Model.Subnautica.Packets.VehicleUndocking", true), id, id, (ushort)7, true);
        Check("Nitrox: who launches is read", NitroxBridge.Vehicles.LauncherOf(launch) == 7);
    }
}
