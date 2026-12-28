using System;
using System.Collections.Generic;
using HundoBuddy;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>Looking on at a friend's game: who is told, where one stands, and how one gets to play.</summary>
internal static class WatchTests
{
    private const ushort Player = 7, Onlooker = 9, Third = 11;

    public static void Run()
    {
        OneLine();
        Asking();
        BadLine();
        BothAsk();
        LooksOn();
        Old();
        Places();
        Walking();
        InTheWay();
        Turning();
        Rooms();
        Wall();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("looking on: " + name, ok, detail);

    // ---------- Who is told ----------

    private static void OneLine()
    {
        var calls = new PlayCall();
        bool isAt = true;
        int told = 0;
        for (double now = 0; now < 3600; now += 0.25)
        {
            told += isAt && calls.Begins(Player, now) ? 1 : 0;
            calls.Keep(_ => isAt);
        }
        Check("an hour of a friend's play is one line", told == 1, told + " lines");
        isAt = false;
        calls.Keep(_ => isAt);
        isAt = true;
        Check("the next time he plays is another one", calls.Begins(Player, 3700) && !calls.Begins(Player, 3701));
        calls.Keep(_ => false);
        Check("but not when he only took a new bat", !calls.Begins(Player, 3710));
        Check("another friend is news of his own", calls.Begins(Third, 3711));
        string all = HallRules.Invitation(true, true, "bat") + HallRules.Invitation(true, false, "bat") + HallRules.Invitation(false, true, "bat");
        Check("the line says what one can do", all.Contains("Watch or join") && all.Contains("You can watch") && all.Contains("Take the other bat")
            && HallRules.Invitation(false, false, "cue").Contains("headset"), all);
    }

    // ---------- "Play me" ----------

    /// <summary>One PC with its question and its answers, and what is on the way to it.</summary>
    private sealed class Pc
    {
        public readonly StepIn Asks;
        public readonly ushort Id;
        public HallKind Mine;
        public readonly List<KeyValuePair<double, KeyValuePair<ushort, TableMessage>>> Coming = new();
        public int Yes, No, Silent, Asked;
        private bool _wasAsked;

        public Pc(ushort id, HallKind mine)
        {
            Id = id;
            Mine = mine;
            Asks = new StepIn(id * 1000);
        }

        public void Step(List<Pc> all, double now, Func<double> delay)
        {
            for (int i = 0; i < Coming.Count; i++)
            {
                if (Coming[i].Key <= now)
                {
                    Asks.Hear(Coming[i].Value.Key, Coming[i].Value.Value, Id, Mine, now);
                    Coming.RemoveAt(i--);
                }
            }
            Asks.Tick(now);
            bool isAsked = Asks.IsAsked(Mine, out _);
            Asked += isAsked && !_wasAsked ? 1 : 0;
            _wasAsked = isAsked;
            StepNews news = Asks.TakeNews();
            Yes += news == StepNews.Yes ? 1 : 0;
            No += news == StepNews.No ? 1 : 0;
            Silent += news == StepNews.NoAnswer ? 1 : 0;
            while (Asks.TryMessage(out TableMessage said))
            {
                if (!Codec.TryRead((byte)said.What, Codec.Pack(said), out TableMessage message))
                {
                    throw new InvalidOperationException($"The other game wouldn't take this {said.What}.");
                }
                foreach (Pc other in all)
                {
                    double late = delay();
                    if (other != this && late >= 0)
                    {
                        other.Coming.Add(new(now + late, new(Id, message)));
                    }
                }
            }
        }
    }

    private static void Go(List<Pc> all, ref double now, double seconds, Func<double> delay)
    {
        for (double until = now + seconds; now < until; now += 1 / 72.0)
        {
            foreach (Pc pc in all)
            {
                pc.Step(all, now, delay);
            }
        }
    }

    private static void Asking()
    {
        double now = 50;
        Func<double> good = () => 0.06;
        Pc plays = new(Player, HallKind.Tennis), looks = new(Onlooker, HallKind.None), third = new(Third, HallKind.Tennis);
        var all = new List<Pc> { plays, looks, third };
        looks.Asks.Ask(Player, HallKind.Tennis, now);
        Go(all, ref now, 1, good);
        bool isAsked = plays.Asks.IsAsked(HallKind.Tennis, out ushort who) && who == Onlooker && !third.Asks.IsAsked(HallKind.Tennis, out _) && looks.Asks.IsAsking;
        plays.Asks.Answer(true);
        Go(all, ref now, 1, good);
        Check("the player is asked, and nobody else, and his yes arrives", isAsked && looks.Yes == 1 && !looks.Asks.IsAsking && !plays.Asks.IsAsked(HallKind.Tennis, out _));

        looks.Asks.Ask(Player, HallKind.Tennis, now);
        Go(all, ref now, 1, good);
        plays.Asks.Answer(false);
        Go(all, ref now, 10, good);
        Check("so does his no, and it stays a no", looks.No == 1 && looks.Yes == 1 && plays.Asked == 2, $"{looks.No} {plays.Asked}");

        looks.Asks.Ask(Player, HallKind.Tennis, now);
        Go(all, ref now, 1, good);
        bool wasOpen = plays.Asks.IsAsked(HallKind.Tennis, out _);
        looks.Asks.TakeBack(now);
        Go(all, ref now, 1, good);
        Check("a question that was taken back is gone from his panel", wasOpen && !plays.Asks.IsAsked(HallKind.Tennis, out _) && looks.No == 1);

        looks.Asks.Ask(Player, HallKind.Tennis, now);
        Go(all, ref now, 40, good);
        Check("without an answer it ends by itself, on both PCs", !looks.Asks.IsAsking && !plays.Asks.IsAsked(HallKind.Tennis, out _) && looks.No + looks.Silent == 2);

        plays.Mine = HallKind.Pool;
        looks.Asks.Ask(Player, HallKind.Tennis, now);
        Go(all, ref now, 1, good);
        Check("whoever has gone over to the other game isn't asked about this one", plays.Asked == 4 && !looks.Asks.IsAsking, $"{plays.Asked}");
        plays.Asks.Clear();
        looks.Asks.Clear();
        Check("nothing is left of it after the session", !looks.Asks.TryMessage(out _) && looks.Asks.TakeNews() == StepNews.None);
    }

    private static void BadLine()
    {
        string wrong = null;
        for (int seed = 0; seed < 300 && wrong == null; seed++)
        {
            var random = new System.Random(seed);
            Func<double> bad = () => random.Next(3) == 0 ? -1 : random.NextDouble() * 0.6;
            double now = 10 + seed;
            Pc plays = new(Player, HallKind.Pool), looks = new(Onlooker, HallKind.None);
            var all = new List<Pc> { plays, looks };
            bool isYes = random.Next(2) == 0;
            looks.Asks.Ask(Player, HallKind.Pool, now);
            for (int i = 0; i < 300 && !plays.Asks.IsAsked(HallKind.Pool, out _); i++)
            {
                Go(all, ref now, 0.1, bad);
            }
            plays.Asks.Answer(isYes);
            Go(all, ref now, 25, bad);
            wrong = looks.Asks.IsAsking || (isYes ? looks.Yes != 1 || looks.No != 0 : looks.No != 1 || looks.Yes != 0) || plays.Asked != 1
                ? $"round {seed}: asked {plays.Asked} times, {looks.Yes} yes, {looks.No} no" : null;
        }
        Check("with every third message lost and the others late, one question and one answer", wrong == null, wrong ?? "");
    }

    private static void BothAsk()
    {
        double now = 20;
        Pc plays = new(Player, HallKind.Tennis), first = new(Onlooker, HallKind.None), second = new(Third, HallKind.None);
        var all = new List<Pc> { plays, first, second };
        first.Asks.Ask(Player, HallKind.Tennis, now);
        second.Asks.Ask(Player, HallKind.Tennis, now);
        Go(all, ref now, 3, () => 0.05);
        plays.Asks.IsAsked(HallKind.Tennis, out ushort who);
        plays.Asks.Answer(false);
        Go(all, ref now, 5, () => 0.05);
        bool isNext = plays.Asks.IsAsked(HallKind.Tennis, out ushort then) && then != who;
        plays.Asks.Answer(true);
        Go(all, ref now, 2, () => 0.05);
        Check("two who ask at once are asked for one after the other", isNext && first.Yes + second.Yes == 1 && first.No + second.No == 1);
    }

    // ---------- Who looks on ----------

    private static void LooksOn()
    {
        TennisTalk plays = new(3) { Me = Player }, looks = new(4) { Me = Onlooker };
        double now = 100;
        void Pass(TennisTalk from, ushort id, TennisTalk to, bool isLost = false)
        {
            while (from.TryMessage(out TableMessage said))
            {
                if (!isLost && Codec.TryRead((byte)said.What, Codec.Pack(said), out TableMessage message))
                {
                    to.Hear(id, message, true, now);
                }
            }
        }
        plays.Keep(new List<ushort> { Onlooker });
        looks.Keep(new List<ushort> { Player });
        plays.SetAboard(Onlooker, true, now);
        looks.SetAboard(Player, true, now);
        plays.SayHello(true);
        looks.SayHello(true);
        Pass(plays, Player, looks);
        Pass(looks, Onlooker, plays);
        Check("nobody at the table, nobody to look at", !looks.TryPlayer(0, _ => true, out _));
        plays.Join(now);
        Pass(plays, Player, looks);
        Check("a friend with a bat is one, if his HundoBuddy can show it", looks.TryPlayer(0, _ => true, out ushort at) && at == Player
            && !looks.TryPlayer(0, _ => false, out _) && looks.EndOf(Player) != Side.None && looks.EndOf(Third) == Side.None);
        bool wasAlone = !plays.HasOnlooker(now);
        int said = 0;
        for (int i = 0; i < 720; i++, now += 1 / 72.0)
        {
            looks.SayLooksOn(Player, false, now);
            while (looks.TryMessage(out TableMessage message))
            {
                said++;
                plays.Hear(Onlooker, message, true, now);
            }
        }
        Check("he says it every three seconds and no more", wasAlone && plays.HasOnlooker(now) && said is >= 3 and <= 5, said + " in ten seconds");
        bool isNew = plays.TakeNewOnlooker() && !plays.TakeNewOnlooker();
        now += 1.1;
        looks.SayLooksOn(Player, true, now);
        Pass(looks, Onlooker, plays);
        Check("whoever lacks something gets everything again", isNew && plays.TakeNewOnlooker());
        Check("the silence after he has gone is enough", plays.HasOnlooker(now + 7) && !plays.HasOnlooker(now + 9));
        plays.SetAboard(Onlooker, false, now);
        Check("and whoever leaves the ship doesn't look on", !plays.HasOnlooker(now));
    }

    /// <summary>What an older HundoBuddy says, and what it makes of the new messages.</summary>
    private static void Old()
    {
        // 0.9.0 read every kind up to Gone and refused the rest, and it listens to no event 0x7D and to no entry 11 or 12.
        Check("no new kind of message has the number of an old one", (byte)TableKind.LooksOn == 9 && (byte)TableKind.PlayMe == 10 && (byte)TableKind.WantsIn == 11
            && (byte)TableKind.Gone == 8 && Codec.SeenEvent == 0x7D && Codec.OtherBatEntry == 11 && Codec.BallEntry == 12);
        TableMessage hello = new() { What = TableKind.Hello, Version = TennisTalk.Version, Side = Side.A, MatchId = 5 };
        Check("the old ones are as they were", Codec.TryRead((byte)TableKind.Hello, Codec.Pack(hello), out TableMessage read) && read.MatchId == 5 && read.Side == Side.A);
        var first = TableTennis.FirstWithCrowd;
        Check("0.9.0 can't show its table tennis", new ModVersion(0, 9, 0).CompareTo(first) < 0 && new ModVersion(1, 0, 0).CompareTo(first) >= 0);
    }

    // ---------- Where one stands ----------

    private static WatchPlan Plan(Vector2 half)
    {
        WatchPlan.Free = () => HallArea.ShipsRoom;
        return new WatchPlan(null, half);
    }

    private static void Places()
    {
        foreach (Vector2 half in new[] { HallRoom.ForTennis, HallRoom.ForPool })
        {
            WatchPlan plan = Plan(half);
            plan.Choose(new List<Vector2>());
            Vector2 back = plan.Spot;
            float backYaw = plan.Yaw;
            bool isFree = WatchPlan.DepthIn(back, half, 0f) < 0f;
            plan.Choose(new List<Vector2> { back });
            Vector2 front = plan.Spot;
            Check("one stands beside the game, on the free side", isFree && WatchPlan.DepthIn(front, half, 0f) < 0f && back.y < HallRoom.MiddleZ && front.y > HallRoom.MiddleZ);
            Check("and looks at the table", Aims(back, backYaw) > 0.98f && Aims(front, plan.Yaw) > 0.98f, $"{Aims(back, backYaw)} {Aims(front, plan.Yaw)}");
            plan.Choose(new List<Vector2> { back, front });
            Check("two others are no reason not to come", plan.Spot == back || plan.Spot == front);
            plan.ChooseAcross(back);
            bool isAcross = plan.Spot == front;
            plan.ChooseAcross(front);
            Check("the button leads to the other side and back", isAcross && plan.Spot == back);
            Check("both are free floor of the ship", HallArea.ShipsRoom.Nearest(back) == back && HallArea.ShipsRoom.Nearest(front) == front);
        }
    }

    private static float Aims(Vector2 from, float yaw)
    {
        Vector2 there = new Vector2(HallRoom.MiddleX, HallRoom.MiddleZ) - from;
        there /= there.magnitude;
        return there.x * (float)Math.Sin(yaw * Math.PI / 180) + there.y * (float)Math.Cos(yaw * Math.PI / 180);
    }

    private static void Walking()
    {
        var random = new System.Random(5);
        foreach (Vector2 half in new[] { HallRoom.ForTennis, HallRoom.ForPool })
        {
            WatchPlan plan = Plan(half);
            plan.Choose(new List<Vector2>());
            Vector2 at = plan.Spot;
            float deepest = 0f, body = 0f, moved = 0f;
            Vector2 way = default;
            for (int i = 0; i < 40000; i++)
            {
                if (i % 90 == 0)
                {
                    double turn = random.NextDouble() * 2 * Math.PI;
                    way = new Vector2((float)Math.Sin(turn), (float)Math.Cos(turn)) * (1.2f / 72f);
                }
                Vector2 step = plan.Step(at, way);
                at += step;
                moved += step.magnitude;
                deepest = Math.Max(deepest, WatchPlan.DepthIn(at, half, 0f));
                Vector3 sent = plan.ToSend(new Vector3(at.x, 0.8f, at.y), random.Next(360));
                body = Math.Max(body, WatchPlan.DepthIn(new Vector2(sent.x, sent.z), half, 0f));
            }
            Check("however one walks, one never gets into the game with the stick", deepest <= 0f && moved > 50f, $"{deepest:0.000} m deep, {moved:0} m walked");
            Check("nor does the figure that the others see, but for the console at the pool", body <= (half == HallRoom.ForPool ? 0.03f : 0f), $"{body:0.000}");
        }
        // With his own feet he can walk anywhere in his real room.
        WatchPlan tennis = Plan(HallRoom.ForTennis);
        var inside = new Vector2(HallRoom.MiddleX + 0.5f, HallRoom.MiddleZ - 0.4f);
        Vector2 outwards = tennis.Step(inside, new Vector2(0f, -0.02f));
        Vector3 seen = tennis.OnFloor(inside);
        Check("whoever has walked in there himself gets out, and is seen beside it", outwards.y < 0f && WatchPlan.DepthIn(new Vector2(seen.x, seen.z), HallRoom.ForTennis, 0f) <= 0f);
        Check("a place that isn't a number leads nowhere", !(tennis.Step(new Vector2(float.NaN, 0f), new Vector2(0.01f, 0f)).magnitude > 0.02f));
    }

    private static void InTheWay()
    {
        Vector2 At(float x, float z) => new(HallRoom.MiddleX + x, HallRoom.MiddleZ + z);
        Check("nobody stands in the middle of my table tennis", HallAside.IsInTheWay(At(0f, 0f), HallKind.Tennis, false)
            && HallAside.IsInTheWay(At(1.9f, 0.5f), HallKind.Tennis, false) && !HallAside.IsInTheWay(At(0f, 1.2f), HallKind.Tennis, false));
        Check("and he doesn't flicker at the edge", !HallAside.IsInTheWay(At(0f, 1.05f), HallKind.Tennis, false) && HallAside.IsInTheWay(At(0f, 1.05f), HallKind.Tennis, true));
        bool areSeen = true;
        foreach (HallKind game in new[] { HallKind.Tennis, HallKind.Pool })
        {
            Vector2 half = game == HallKind.Pool ? HallRoom.ForPool : HallRoom.ForTennis;
            WatchPlan plan = Plan(half);
            for (float x = -3f; x < 3f; x += 0.1f)
            {
                foreach (float z in new[] { -WatchPlan.FromMiddle, WatchPlan.FromMiddle })
                {
                    Vector3 stands = plan.OnFloor(At(x, z));
                    areSeen &= !HallAside.IsInTheWay(new Vector2(stands.x, stands.z), game, false);
                }
            }
        }
        Check("whoever looks on from the hall is seen", areSeen);
    }

    private static void Turning()
    {
        bool isTurned = false;
        int turns = 0;
        for (int i = 0; i < 100; i++)
        {
            turns += HallWatcher.Turn(new Vector2(1f, 0.2f), ref isTurned);
        }
        bool isOnce = turns == 1;
        HallWatcher.Turn(new Vector2(0.5f, 0f), ref isTurned);
        bool isStill = HallWatcher.Turn(new Vector2(-0.9f, 0f), ref isTurned) == 0;
        HallWatcher.Turn(default, ref isTurned);
        Check("one push of the stick is one turn", isOnce && isStill && HallWatcher.Turn(new Vector2(-0.9f, 0f), ref isTurned) == -1);
        isTurned = false;
        Check("up and down is none", HallWatcher.Turn(new Vector2(0.75f, 0.9f), ref isTurned) == 0);
    }

    private static void Rooms()
    {
        RoomTalk.Clear();
        RoomTalk.Hear(Player, Codec.PackRoom((byte)Surroundings.GamesRoom), 10);
        Check("the room of a friend's pool counts for as long as he says it", RoomTalk.Of(Player, 12) == Surroundings.GamesRoom && RoomTalk.Of(Third, 12) == null
            && RoomTalk.Of(Player, 30) == null);
        RoomTalk.Hear(Player, Codec.PackRoom(9), 31);
        Check("a room that I don't know is none", RoomTalk.Of(Player, 31) == null);
        RoomTalk.Clear();
    }

    private static void Wall()
    {
        // The middle of the panel, which is 12 cm high, against the rack with the bats and the cues.
        float top = 0f, sign = 0f;
        for (byte spot = 0; spot < TennisPlace.NoRoom; spot++)
        {
            foreach (HallKind game in new[] { HallKind.Tennis, HallKind.Pool })
            {
                Vector3 at = WatchKey.PlaceOn(spot, game);
                top = Math.Max(top, at.y + 0.06f);
                sign = Math.Max(sign, game == HallKind.Pool && at.z < FoldedTable.Depth ? 1f : 0f);
            }
        }
        Check("the buttons at the wall are out of the way of bats, cues and the folded table", top < FoldedTable.RackLow - 0.2f && sign == 0f, $"{top:0.00}");
    }
}
