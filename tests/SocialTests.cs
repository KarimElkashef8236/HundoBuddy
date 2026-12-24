using System;
using System.Collections.Generic;
using System.Reflection;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;
using Result = HundoBuddy.HandContact.Result;
using Step = HundoBuddy.HoldToPlace.Step;

namespace HundoBuddyTests;

/// <summary>High fives, "look here" markers, warnings about friends, and shared doors: everything that decides, without a game.</summary>
internal static class SocialTests
{
    public static void Run()
    {
        Vibration();
        Contacts();
        Trail();
        TwoGames();
        TouchData();
        Pointing();
        Marking();
        TroubleComesAndGoes();
        Texts();
        Doors();
        Nitrox();
    }

    // ---------- High fives ----------

    /// <summary>Follows a path of distances between two palms and says when it counted.</summary>
    private static List<float> Play(Func<float, float> distance, float seconds, int fps = 80, HandContact contact = null, float toldAt = -1f)
    {
        contact ??= new HandContact();
        var felt = new List<float>();
        bool told = false;
        for (int i = 0; i <= seconds * fps; i++)
        {
            float t = i / (float)fps;
            if (toldAt >= 0f && t >= toldAt && !told)
            {
                told = true;
                contact.Tell(t, fist: false);
            }
            if (contact.Step(t, distance(t)) != Result.None) felt.Add(t);
        }
        return felt;
    }

    /// <summary>Swings in from half a metre at this speed, touches at 1 s, and goes back.</summary>
    private static Func<float, float> Slap(float speed, float closest = 0.05f) => t => Math.Min(0.6f, closest + Math.Abs(t - 1f) * speed);

    private static void Contacts()
    {
        bool every = true, quick = true;
        foreach (int fps in new[] { 45, 72, 80, 90, 120, 144 })
        {
            foreach (float speed in new[] { 0.8f, 1.5f, 3f, 5f })
            {
                List<float> felt = Play(Slap(speed), 2f, fps);
                every &= felt.Count == 1;
                quick &= felt.Count == 1 && felt[0] <= 1.01f;
            }
        }
        Check("high five: every slap counts once, at any speed and frame rate", every);
        Check("high five: it is felt by the time the palms are together", quick);

        Check("high five: hands that drift together don't count", Play(t => Math.Max(0.05f, 0.6f - 0.25f * t), 4f).Count == 0);
        Check("high five: hands resting on each other don't count again",
            Play(t => t < 1f ? Slap(2f)(t) : 0.08f + 0.05f * (float)Math.Sin(t * 25f), 8f).Count == 1);
        Check("high five: working side by side doesn't count", Play(t => 0.28f + 0.06f * (float)Math.Sin(t * 3f), 20f).Count == 0);
        Check("high five: a hand that appears next to yours doesn't count", Play(_ => 0.05f, 2f).Count == 0);
        Check("high five: a hand that jumps to yours doesn't count", Play(t => t < 1f ? 2.5f : 0.1f, 2f).Count == 0);
        Check("high five: five in a row count five times", Play(t => Slap(2f)(0.5f + t % 1.5f), 7.4f).Count == 5);
        Check("high five: a hand that was gone in between starts over", ComesBack());

        Check("high five: told after noticing it yourself is still one", Play(Slap(2f), 2.5f, toldAt: 1.15f).Count == 1);
        List<float> late = Play(t => 0.4f, 2f, toldAt: 1f);
        Check("high five: told about one you didn't see is felt once, soon", late.Count == 1 && late[0] - 1f <= HandContact.ToldDelay + 0.02f);
        List<float> arriving = Play(t => Slap(3f)(t - 0.05f), 2f, toldAt: 0.95f);
        Check("high five: told just before you see it is felt once, as you see it", arriving.Count == 1 && arriving[0] <= 1.06f);
        Check("high five: hands that are nowhere near aren't told", Play(_ => 1.5f, 2f, toldAt: 1f).Count == 0);
    }

    private static bool ComesBack()
    {
        var contact = new HandContact();
        contact.Step(0f, 0.6f);
        return contact.Step(5f, 0.1f) == Result.None && contact.Step(5.01f, 0.1f) == Result.None;
    }

    /// <summary>
    /// Two whole games. Each sees its own hand at once and the other's 0.2 s late, and messages take 0.08 s. Both swing,
    /// or one holds still.
    /// </summary>
    private static void TwoGames()
    {
        const float Fps = 80f, SeenLate = 0.2f, MessageTime = 0.08f;
        int slaps = 0, once = 0, twice = 0;
        float apart = 0f;
        foreach (float mine in new[] { 0f, 1f, 2f, 3f })
        {
            foreach (float theirs in new[] { 0f, 1f, 2f, 3f })
            {
                if (mine + theirs < 1.5f) continue;
                slaps++;
                // Positions on a line; the hands meet at 0 when t = 1, stay for a moment, and go back.
                float Swing(float t, float speed) => Math.Min(0.5f, Math.Max(0f, Math.Abs(t - 1.05f) - 0.05f) * speed);
                float A(float t) => -0.04f - Swing(t, mine);
                float B(float t) => 0.04f + Swing(t, theirs);
                HandContact a = new(), b = new();
                HandTrail trailA = new(), trailB = new();
                float tellA = -1f, tellB = -1f, feltA = -1f, feltB = -1f;
                int countA = 0, countB = 0;
                for (int i = 0; i < 3 * Fps; i++)
                {
                    float t = i / Fps;
                    if (tellA >= 0f && t >= tellA) { a.Tell(t, false); tellA = -1f; }
                    if (tellB >= 0f && t >= tellB) { b.Tell(t, false); tellB = -1f; }
                    trailA.Add(t, new Vector3(A(t), 0f, 0f));
                    trailB.Add(t, new Vector3(B(t), 0f, 0f));
                    Result ra = a.Step(t, trailA.Distance(t, new Vector3(B(t - SeenLate), 0f, 0f)));
                    Result rb = b.Step(t, trailB.Distance(t, new Vector3(A(t - SeenLate), 0f, 0f)));
                    if (ra != Result.None) { countA++; feltA = t; }
                    if (rb != Result.None) { countB++; feltB = t; }
                    if (ra == Result.Met) tellB = t + MessageTime;
                    if (rb == Result.Met) tellA = t + MessageTime;
                }
                if (countA == 1 && countB == 1)
                {
                    once++;
                    apart = Math.Max(apart, Math.Abs(feltA - feltB));
                }
                if (countA > 1 || countB > 1) twice++;
            }
        }
        Check("high five: with a delay between the games, both players feel it", once == slaps, $"{once} of {slaps} slaps");
        Check("high five: and never twice", twice == 0);
        Check("high five: at nearly the same time", apart <= 0.25f, $"up to {apart * 1000:0} ms apart");
    }

    private static void Trail()
    {
        var trail = new HandTrail();
        Check("high five: no path, no contact", trail.Distance(0f, Vector3.zero) > 1000f);
        for (int i = 0; i <= 200; i++) trail.Add(i * 0.01f, new Vector3(i * 0.01f, 0f, 0f)); // 1 m/s, now at 2 m.
        Check("high five: the path is only as long as it should be",
            Math.Abs(trail.Distance(2f, new Vector3(1.8f, 0.1f, 0f)) - 0.1f) < 0.01f && Math.Abs(trail.Distance(2f, Vector3.zero) - (2f - HandTrail.Length)) < 0.02f);
        trail.Add(5f, new Vector3(9f, 0f, 0f));
        Check("high five: an old path is forgotten", Math.Abs(trail.Distance(5f, new Vector3(2f, 0f, 0f)) - 7f) < 0.001f);
    }

    private static void TouchData()
    {
        bool all = true;
        bool toOne = true;
        for (int i = 0; i < 8; i++)
        {
            bool sender = (i & 1) != 0, receiver = (i & 2) != 0, fist = (i & 4) != 0;
            foreach (ushort player in new ushort[] { 0, 1, 7, 31, 32, 300, ushort.MaxValue })
            {
                byte data = HighFives.Pack(sender, receiver, fist, player);
                HighFives.Unpack(data, out bool s, out bool r, out bool f);
                all &= s == sender && r == receiver && f == fist;
                toOne &= HighFives.IsFor(data, player) && !HighFives.IsFor(data, (ushort)(player + 1)) && !HighFives.IsFor(data, (ushort)(player ^ 2));
            }
        }
        Check("high five: which hands met arrives intact", all);
        Check("high five: a third player standing close doesn't feel it", toOne);
        Check("fist: closed on the buttons, whatever the thumb and index finger do", HighFives.IsFist(new[] { 0f, 0.2f, 0.9f, 0.9f, 1f }));
        Check("fist: an open hand isn't one", !HighFives.IsFist(new[] { 1f, 1f, 0.3f, 0.2f, 0.2f }));
    }

    // ---------- Markers ----------

    private static void Pointing()
    {
        var b = new HoldToPlace();
        bool ok = b.Update(0f, true, true) == Step.Idle && b.Update(0.1f, true, true) == Step.Idle && b.Update(0.15f, false, true) == Step.Idle;
        Check("marker: a short press does nothing", ok);
        ok = b.Update(1f, true, true) == Step.Idle && b.Update(1.3f, true, true) == Step.Aiming && b.Update(2f, true, true) == Step.Aiming
             && b.Update(2.1f, false, true) == Step.Place && b.Update(2.2f, false, true) == Step.Idle;
        Check("marker: hold to aim, let go to place, once", ok);
        ok = b.Update(3f, true, true) == Step.Idle && b.Update(3.5f, true, true) == Step.Aiming && b.Update(3.6f, true, false) == Step.Idle
             && b.Update(4f, true, true) == Step.Idle && b.Update(4.1f, false, true) == Step.Idle;
        Check("marker: opening a menu or drawing a tool cancels it until the next press", ok);
        ok = b.Update(5f, true, true) == Step.Idle && b.Update(5.5f, true, true) == Step.Aiming && b.Update(5.6f, false, false) == Step.Idle
             && b.Update(5.7f, false, true) == Step.Idle;
        Check("marker: a loading screen while aiming places nothing", ok);
    }

    private static void Marking()
    {
        Check("marker: a far one ends when someone gets there", MarkerRules.EndsOnArrival(20f) && MarkerRules.IsThere(2f) && !MarkerRules.IsThere(5f));
        Check("marker: one placed right in front of you stays, for a shorter time",
            !MarkerRules.EndsOnArrival(2f) && MarkerRules.Lifetime(false) < MarkerRules.Lifetime(true) && MarkerRules.Lifetime(false) >= 10f);
        Check("marker: everything you can point at is accepted", MarkerRules.Reach < MarkerRules.MaxFromSender && MarkerRules.NothingHit < MarkerRules.Reach);
        Check("marker: the dot looks about as big from anywhere",
            MarkerRules.DotSize(0.5f) >= 0.05f && Math.Abs(MarkerRules.DotSize(80f) / 80f - MarkerRules.DotSize(20f) / 20f) < 0.0001f);
    }

    // ---------- Friends in trouble ----------

    private static void TroubleComesAndGoes()
    {
        var w = new TroubleWatch();
        float now = 0f;
        Trouble Hear(float oxygen, float health = 100f, float capacity = 75f) => w.Update(now += 3f, oxygen, capacity, health);
        int Said(params float[] oxygen)
        {
            int said = 0;
            foreach (float o in oxygen) if (Hear(o) != Trouble.None) said++;
            return said;
        }

        Check("trouble: a dive with plenty of air is quiet", Said(75, 70, 60, 50, 40, 30, 20) == 0 && !w.InTrouble);
        Check("trouble: running low warns once", Said(18, 15, 12, 9, 6) == 1 && w.InTrouble);
        Check("trouble: a sip of air doesn't end it", Said(20, 25, 18, 15) == 0 && w.InTrouble);
        Check("trouble: coming up for air does", Said(60, 75) == 0 && !w.InTrouble);
        Check("trouble: the next dive soon after only turns the marker red", Said(40, 15, 10) == 0 && w.InTrouble);
        Said(75);
        now += TroubleWatch.NotAgainFor;
        Check("trouble: later it warns again", Said(40, 15, 10) == 1);

        w = new TroubleWatch();
        Check("trouble: joining while a friend surfaces with little air is quiet", Said(5, 20, 60) == 0 && !w.InTrouble);
        w = new TroubleWatch();
        Check("trouble: no air to speak of, as when loading, is quiet", Hear(0f, capacity: 0f) == Trouble.None && Hear(0f, capacity: 0f) == Trouble.None && !w.InTrouble);

        w = new TroubleWatch();
        Check("trouble: badly hurt warns once", Hear(75, 60) == Trouble.None && Hear(75, 20) == Trouble.Hurt && Hear(75, 15) == Trouble.None && w.InTrouble);
        Check("trouble: being hurt doesn't hide running out of air", Hear(18, 15) == Trouble.None | Hear(10, 15) == Trouble.LowAir | w.InTrouble);
        Check("trouble: healed is over", Hear(75, 80) == Trouble.None && !w.InTrouble);
        w = new TroubleWatch();
        Hear(75, 20);
        Check("trouble: dead is Nitrox's news, not ours", Hear(75, 0) == Trouble.None && !w.InTrouble && Hear(75, 100) == Trouble.None && !w.InTrouble);

        Check("trouble: the limit fits every tank", TroubleWatch.LowAirBelow(45f) == 12f && TroubleWatch.LowAirBelow(75f) == 18.75f && TroubleWatch.LowAirBelow(225f) == 30f);
        w = new TroubleWatch();
        Check("trouble: broken numbers are quiet",
            Hear(float.NaN, float.NaN, float.NaN) == Trouble.None && Hear(float.NaN, float.NaN, float.NaN) == Trouble.None && !w.InTrouble);
    }

    private static void Texts()
    {
        int shown = 0, changes = 0;
        for (int i = 0; i < 1000; i++)
        {
            int next = FriendTexts.Depth(shown, 47.5f + (float)Math.Sin(i) * 1.2f);
            if (next != shown) changes++;
            shown = next;
        }
        Check("depth: bobbing between two steps doesn't flicker", changes == 1, shown.ToString());
        bool close = true;
        shown = 0;
        for (float depth = 0f; depth < 300f; depth += 0.7f)
        {
            shown = FriendTexts.Depth(shown, depth);
            close &= Math.Abs(shown - depth) <= 5f && shown % 5 == 0;
        }
        Check("depth: never more than 5 m off on the way down", close);
        Check("depth: gone at the surface", FriendTexts.Depth(5, 0f) == 0 && FriendTexts.Depth(0, 2f) == 0 && FriendTexts.Depth(0, float.NaN) == 0);
        Check("depth: the label", FriendTexts.Label("Player Diver", 120) == "Player Diver, 120 m deep" && FriendTexts.Label("Player Diver", 0) == "Player Diver");
        Check("trouble: the words", FriendTexts.Warning("Diver", Trouble.LowAir, 34.6f) == "Diver is running out of air, 35 m away."
                                    && FriendTexts.Warning("Diver", Trouble.Hurt, -1f) == "Diver is badly hurt.");
    }

    // ---------- Doors ----------

    private static void Doors()
    {
        var doors = new DoorMemory();
        doors.Set(new Vector3(10f, -20f, 30f), true);
        doors.Set(new Vector3(15f, -20f, 30f), false);
        doors.Set(new Vector3(10.02f, -20.01f, 30f), false);
        Check("doors: the same place is the same door, with its last state", doors.Count == 2 && !doors.OpenAt(1) && !doors.OpenAt(0));
        doors.Remove(new Vector3(15f, -20f, 30f));
        Check("doors: a neighbouring door isn't touched", doors.Count == 1 && DoorMemory.Same(doors.PlaceAt(0), new Vector3(10f, -20f, 30f)));
        for (int i = 0; i < 500; i++) doors.Set(new Vector3(i * 5f, 0f, 0f), true);
        var known = new DoorMemory();
        known.Set(new Vector3(0f, 0f, 0f), true);
        known.Set(new Vector3(50f, 0f, 0f), true);
        var waiting = new DoorMemory();
        waiting.Set(new Vector3(50.1f, 0f, 0f), false);
        waiting.AddMissing(known);
        Check("doors: a resync puts back known doors, but not over newer news",
            waiting.Count == 2 && !waiting.OpenAt(0) && waiting.OpenAt(1) && waiting.PlaceAt(1).x == 0f);
        Check("doors: remembers a limited number, the newest", doors.Count == DoorMemory.Max && doors.PlaceAt(DoorMemory.Max - 1).x == 499 * 5f);
        doors.Clear();
        Check("doors: forgets them all", doors.Count == 0);
    }

    // ---------- Nitrox's own types ----------

    private static void Nitrox()
    {
        WireTests.LoadNitrox();
        Check("Nitrox: players' vitals and colours were found", FriendInfo.Resolve());

        Type packetType = Hooks.FindType("Nitrox.Model", "Nitrox.Model.Packets.Packet");
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        packetType.GetMethod("InitSerializer", Any).Invoke(null, null);
        object Relay(object packet)
        {
            object bytes = packetType.GetMethod("Serialize", Type.EmptyTypes).Invoke(packet, null);
            return packetType.GetMethod("Deserialize", new[] { typeof(byte[]) }).Invoke(null, new[] { bytes });
        }

        Type stats = Hooks.FindType("Nitrox.Model.Subnautica", "Nitrox.Model.Subnautica.Packets.PlayerStats");
        object sent = stats.GetConstructors()[0].Invoke(new object[] { (ushort)7, 12.5f, 75f, 40f, 50f, 60f, 0f });
        Check("wire: a friend's vitals are read correctly",
            FriendInfo.ReadStats(Relay(sent), out ushort player, out float oxygen, out float capacity, out float health)
            && player == 7 && oxygen == 12.5f && capacity == 75f && health == 40f);

        bool intact = true;
        foreach (byte type in new[] { PeerEvents.Touch, PeerEvents.Marker, PeerEvents.Door })
        {
            var at = new Vector3(-1234.5678f, -321.125f, 987.654f);
            byte[] id = HandCodec.EncodeEvent(type, 300, 5);
            object packet = Relay(NitroxBridge.EventPacket(id, at, Quaternion.identity));
            NitroxBridge.ReadEvent(packet, out Vector3 gotAt, out _);
            intact &= NitroxBridge.ReadControl(packet, out byte[] gotId) && HandCodec.TryDecodeEvent(gotId, out byte gotType, out ushort sender, out byte data)
                      && gotType == type && sender == 300 && data == 5 && (gotAt - at).sqrMagnitude < 0.0001f
                      && !HandCodec.TryDecodeControl(gotId, out _, out _, out _, out _, out _);
        }
        Check("wire: touches, markers and doors arrive intact, and never look like a handshake", intact);
    }

    private static void Vibration()
    {
        Haptics.Reset();
        bool Plays(Haptics.Hand hand, float strength, float seconds, float at, Haptics.Hand expected)
        {
            Haptics.Hand got = hand;
            return Haptics.Free(ref got, strength, seconds, at) && got == expected;
        }
        bool hit = Plays(Haptics.Hand.Left, 0.9f, 0.35f, 10f, Haptics.Hand.Left);
        bool tick = Plays(Haptics.Hand.Left, 0.2f, 0.02f, 10.1f, Haptics.Hand.Left);
        bool other = Plays(Haptics.Hand.Both, 0.2f, 0.02f, 10.2f, Haptics.Hand.Right);
        bool stronger = Plays(Haptics.Hand.Both, 1f, 0.05f, 10.25f, Haptics.Hand.Both);
        bool after = Plays(Haptics.Hand.Both, 0.1f, 0.05f, 10.31f, Haptics.Hand.Both);
        Check("vibration: a hit isn't cut off by something weaker", hit && !tick);
        Check("vibration: the other hand and stronger pulses still get through", other && stronger && after);
        Haptics.Reset();
    }
}
