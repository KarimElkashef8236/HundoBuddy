using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using HundoBuddy;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using HundoBuddyTests.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Pool;

/// <summary>Which room stands around a game, which game it is, and how one stands in it.</summary>
internal static class HallRulesTests
{
    private const float Picture = 1f / 90f;

    public static void Run()
    {
        Walls();
        Lamps();
        Rooms();
        AnyOrder();
        Choice();
        Model();
        Setting();
        LongEvening();
        Games();
        TwoComputers();
        Standing();
        Watching();
        Panel();
        Wiring();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("hall: " + name, ok, detail);

    private static bool Near(float a, float b, float by = 1e-4f) => Math.Abs(a - b) <= by;

    /// <summary>Between two ways, in degrees.</summary>
    private static float Apart(float a, float b)
    {
        float between = HallSums.Round(a - b);
        return Math.Min(between, 360f - between);
    }

    // ---------- The walls ----------

    private static void Walls()
    {
        TennisShape small = TennisShapes.Hall();
        uint mark = 2166136261;
        void Add(float value)
        {
            foreach (byte one in BitConverter.GetBytes(value))
            {
                mark = (mark ^ one) * 16777619;
            }
        }
        for (int i = 0; i < small.Corners.Count; i++)
        {
            Vector3 at = small.Corners[i];
            Color colour = small.Colors[i];
            foreach (float value in new[] { at.x, at.y, at.z, colour.r, colour.g, colour.b, colour.a })
            {
                Add(value);
            }
        }
        small.Order.ForEach(one => Add(one));
        // Taken from 0.7.0. The players like that hall as it is.
        Check("the dark hall of the tennis is the same to the last bit", small.Corners.Count == 6473 && small.Order.Count == 36972 && mark == 2267248060,
            $"{small.Corners.Count} {small.Order.Count} {mark}");

        TennisShape large = TennisShapes.Hall(HallArea.LargeHall);
        float left = large.Corners.Min(at => at.x), right = large.Corners.Max(at => at.x), back = large.Corners.Min(at => at.z), front = large.Corners.Max(at => at.z);
        Check("the pool's is as large as the games room", Near(left, HallRoom.Left, 0.02f) && Near(right, HallRoom.Right, 0.02f)
            && Near(back, HallRoom.Back, 0.02f) && Near(front, HallRoom.Front, 0.02f), $"{left} {right} {back} {front}");
        var random = new System.Random(8);
        int holes = 0;
        foreach (Vector3 eyes in new[] { new Vector3(-3.4f, 0.8f, -1.4f), new Vector3(3.3f, 0.5f, 1.0f), new Vector3(0f, 0.9f, -4.0f) })
        {
            for (int i = 0; i < 80; i++)
            {
                Vector3 way = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f).normalized;
                holes += IsHit(large, eyes, way) ? 0 : 1;
            }
        }
        Check("and closed on all sides", holes == 0, holes + " holes");
        Bounds ships = TennisRoom.Hall, box = TennisRoom.Between(HallRoom.Left, HallRoom.Right, HallRoom.Back, HallRoom.Front);
        Check("the box that is looked through is the room", Near(box.min.x, HallRoom.Left) && Near(box.max.z, HallRoom.Front)
            && Near(box.min.y, HallRoom.Floor) && box.max.y >= HallRoom.Top && Near(ships.min.x, TennisShapes.HallLeft) && Near(ships.max.z, TennisShapes.HallFront));

        // With the ship around you, only this much of the room is cleared: the table, who stands at it, and the boards.
        foreach (HallKind game in new[] { HallKind.Tennis, HallKind.Pool })
        {
            Bounds needs = HallRoom.Needs(game);
            bool isIn = true;
            foreach (float end in new[] { -1f, 1f })
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    isIn &= IsIn(needs, new Vector3(HallRoom.MiddleX + end * 2.62f, 1.60f, HallRoom.MiddleZ + side * 0.68f)); // A board's corner.
                    isIn &= IsIn(needs, new Vector3(HallRoom.MiddleX + end * 1.95f, -0.05f, HallRoom.MiddleZ + side * (game == HallKind.Pool ? 1.10f : 0.80f)));
                }
            }
            Check(game + " in the Cyclops: the place of table, players and boards is cleared", isIn);
            Check(game + " in the Cyclops: and no more than the dark hall would hide", IsIn(ships, needs.min) && IsIn(ships, needs.max));
            Check(game + " in the Cyclops: what hangs or stands at the long walls stays", needs.min.z > ships.min.z + 0.5f && needs.max.z < ships.max.z - 0.5f);
        }
    }

    /// <summary>Unity's own Contains can't run here.</summary>
    private static bool IsIn(Bounds box, Vector3 at) =>
        at.x >= box.min.x - 1e-4f && at.x <= box.max.x + 1e-4f && at.y >= box.min.y - 1e-4f && at.y <= box.max.y + 1e-4f
        && at.z >= box.min.z - 1e-4f && at.z <= box.max.z + 1e-4f;

    private static bool IsHit(TennisShape shape, Vector3 from, Vector3 way)
    {
        for (int i = 0; i < shape.Order.Count; i += 3)
        {
            Vector3 a = shape.Corners[shape.Order[i]], b = shape.Corners[shape.Order[i + 1]], c = shape.Corners[shape.Order[i + 2]];
            Vector3 normal = Vector3.Cross(b - a, c - a);
            float facing = Vector3.Dot(normal, way);
            if (facing >= -1e-12f)
            {
                continue;
            }
            float far = Vector3.Dot(a - from, normal) / facing;
            Vector3 at = from + way * far;
            if (far > 0f && Vector3.Dot(Vector3.Cross(b - a, at - a), normal) >= 0f && Vector3.Dot(Vector3.Cross(c - b, at - b), normal) >= 0f
                && Vector3.Dot(Vector3.Cross(a - c, at - c), normal) >= 0f)
            {
                return true;
            }
        }
        return false;
    }

    // ---------- The lamps ----------

    private static void Lamps()
    {
        var swap = new RoomSwap();
        swap.Step(true, false, true, Picture);
        Check("no room before the dark hall is full", !swap.IsRoom && swap.MayFade);
        swap.Step(true, true, false, Picture);
        Check("nor without its model", !swap.IsRoom && swap.MayFade);
        swap.Step(true, true, true, Picture);
        Check("it comes in the dark", swap.IsRoom && swap.Level == 0f && !swap.MayFade);
        float darkUntil = 0f, halfAt = 0f, fullAt = 0f, before = 0f, jump = 0f;
        for (float now = Picture; now < 2f; now += Picture)
        {
            swap.Step(true, true, true, Picture);
            darkUntil = swap.Level <= 0f ? now : darkUntil;
            halfAt = swap.Level < HallRoom.LitFrom ? now : halfAt;
            fullAt = swap.Level < 1f ? now : fullAt;
            jump = Math.Max(jump, Math.Abs(swap.Level - before));
            before = swap.Level;
        }
        Check("a tenth of a second of dark, then the lamps go up in 0.6", Near(darkUntil, 0.1f, 0.02f) && Near(halfAt, 0.4f, 0.02f) && Near(fullAt, 0.7f, 0.02f)
            && jump < 0.03f, $"{darkUntil:0.00} {halfAt:0.00} {fullAt:0.00}, {jump:0.000} at once");
        float down = 0f;
        while (swap.IsRoom && down < 2f)
        {
            swap.Step(false, true, true, Picture);
            down += Picture;
        }
        Check("they go down in a quarter of a second, and then it is gone", Near(down, 0.25f, 0.02f) && swap.Level == 0f && swap.MayFade, $"{down:0.00}");

        Run(swap, true, 0.45f);
        float half = swap.Level;
        swap.Step(false, true, true, Picture);
        float less = swap.Level;
        Run(swap, false, 0.05f);
        float low = swap.Level;
        swap.Step(true, true, true, Picture);
        Check("changing one's mind on the way doesn't make them flash", half is > 0.4f and < 0.8f && less < half && half - less < 0.05f && low > 0f
            && Math.Abs(swap.Level - low) < 0.05f, $"{half:0.00} {less:0.00} {low:0.00} {swap.Level:0.00}");
        swap.Step(true, false, true, Picture);
        Check("when the ship is drawn again, no room is left in the middle of it", !swap.IsRoom && swap.MayFade);

        swap.HasLamps = false;
        swap.Step(true, true, true, 0f);
        bool isThere = swap.IsRoom && swap.Level == 1f;
        swap.Step(false, true, true, 0f);
        Check("without lamps it comes and goes in one picture", isThere && !swap.IsRoom);
    }

    private static void Run(RoomSwap swap, bool isWanted, float seconds)
    {
        for (float now = 0f; now < seconds; now += Picture)
        {
            swap.Step(isWanted, true, true, Picture);
        }
    }

    /// <summary>Nobody starves over a match, and whatever stops one has its words.</summary>
    private static void LongEvening()
    {
        Check("the clock of hunger stands still while somebody plays, and only then", HallHunger.Counts(10f, true, true) == 0f
            && HallHunger.Counts(10f, false, true) == 10f && HallHunger.Counts(10f, true, false) == 10f && HallHunger.Counts(10f, false, false) == 10f);
        bool isSaid = HallWatch.Words(ShipNeed.None) == null;
        foreach (ShipNeed need in Enum.GetValues(typeof(ShipNeed)))
        {
            isSaid &= need == ShipNeed.None || HallWatch.Words(need) != null;
        }
        Check("every danger to the ship is named on the board", isSaid);
    }

    // ---------- One room after the other ----------

    /// <summary>The rooms with the real fade of the dark hall, and with what HallRoom does between them.</summary>
    private sealed class World
    {
        public readonly RoomSteps Steps = new();
        public readonly HallFade Dark = new();
        public Surroundings Chosen;
        public bool IsWanted, IsPool, IsReady = true, IsShipDrawn;
        public float Time;
        public string Wrong;
        private bool _isUp;
        private HallWalls _before;

        /// <summary>One picture, in the order of HallRoom.Tick.</summary>
        public void Step(float seconds = Picture)
        {
            Time += seconds;
            Dark.Step(seconds);
            IsShipDrawn = !Dark.IsFull;
            bool wasThere = _before > HallWalls.Dark, wasFull = Dark.IsFull;
            Steps.Step(IsWanted, Chosen, IsPool, Dark.IsFull, Dark.Share > 0f, IsReady, true, seconds);
            if (Steps.IsHallUp != _isUp)
            {
                _isUp = Steps.IsHallUp;
                Dark.Go(_isUp, _isUp ? 0.5f : 0.3f);
            }
            bool isLarge = Steps.Walls > HallWalls.Dark;
            Wrong ??= isLarge && !Dark.IsFull ? "the ship is drawn in the middle of the room"
                : isLarge && !_isUp ? "the dark hall goes before the room"
                : isLarge && !wasThere && !wasFull ? "the room comes before the ship is hidden"
                : Steps.Walls == HallWalls.GamesRoom && _before != HallWalls.GamesRoom && Steps.Level > 0f ? "the room comes with its lamps on"
                : _before == HallWalls.GamesRoom && Steps.Walls != HallWalls.GamesRoom && _level > 0.2f && !_isDropped ? $"the room goes with its lamps on, {_level}"
                : Steps.Level is < 0f or > 1f or float.NaN ? "a strange light" : null;
            _before = Steps.Walls;
            _level = Steps.Level;
            _isDropped = false;
        }

        private float _level;
        private bool _isDropped;

        public void Alarm()
        {
            IsWanted = false;
            Steps.Drop();
            Dark.Go(false, 0f);
            _isUp = false;
            _isDropped = true;
            _before = HallWalls.None;
        }

        public float Until(Func<bool> isDone, float most = 5f)
        {
            float start = Time;
            while (!isDone() && Time - start < most)
            {
                Step();
            }
            return Time - start;
        }

        /// <summary>What has to stand there in the end.</summary>
        public HallWalls Goal => !IsWanted || Chosen == Surroundings.Cyclops ? HallWalls.None : Chosen == Surroundings.GamesRoom && IsReady ? HallWalls.GamesRoom
            : IsPool ? HallWalls.LargeDark : HallWalls.Dark;

        public bool IsThere => Steps.Walls == Goal && (Goal == HallWalls.None ? Dark.Share <= 0f : Dark.IsFull) && Steps.Level >= 1f;
    }

    private static void Rooms()
    {
        var tennis = new World { IsWanted = true };
        tennis.Step(0f);
        bool isAtOnce = tennis.Steps.IsHallUp;
        float full = tennis.Until(() => tennis.Dark.IsFull);
        tennis.Until(() => false, 1f);
        bool isDark = tennis.Steps.Walls == HallWalls.Dark && tennis.Steps.Level == 1f && tennis.Steps.Around == Surroundings.DarkHall;
        tennis.IsWanted = false;
        tennis.Step(0f);
        Check("tennis in the dark hall is as it always was", isAtOnce && Near(full, 0.5f, 0.02f) && isDark && !tennis.Steps.IsHallUp && tennis.Wrong == null, $"{full:0.00} {tennis.Wrong}");

        var ship = new World { IsWanted = true, Chosen = Surroundings.Cyclops, IsPool = true };
        ship.Until(() => false, 1f);
        Check("in the Cyclops nothing comes at all", ship.Steps.Walls == HallWalls.None && ship.Dark.Share == 0f && ship.Steps.Around == Surroundings.Cyclops);
        ship.Chosen = Surroundings.GamesRoom;
        float lit = ship.Until(() => ship.Steps.Walls == HallWalls.GamesRoom && ship.Steps.Level >= HallRoom.LitFrom);
        Check("from there the games room is light enough after a second", lit is > 0.8f and < 1.0f && ship.Steps.Around == Surroundings.GamesRoom && ship.Wrong == null, $"{lit:0.00} {ship.Wrong}");
        ship.Until(() => ship.IsThere);
        ship.Chosen = Surroundings.Cyclops;
        float away = ship.Until(() => ship.IsThere);
        Check("and back in the ship after half a second", away is > 0.5f and < 0.65f && ship.Steps.Around == Surroundings.Cyclops && ship.Wrong == null, $"{away:0.00} {ship.Wrong}");

        var pool = new World { IsWanted = true, IsPool = true };
        pool.Until(() => pool.Steps.Walls == HallWalls.LargeDark);
        Check("the pool's dark hall is there in the picture in which the small one is full", pool.Dark.IsFull && Near(pool.Time, 0.5f, 0.03f) && pool.Wrong == null, $"{pool.Time:0.00}");
        pool.IsReady = false;
        pool.Chosen = Surroundings.GamesRoom;
        pool.Until(() => false, 1f);
        Check("it stays while the games room is being loaded, or if it never comes", pool.Steps.Walls == HallWalls.LargeDark && pool.Steps.Around == Surroundings.DarkHall);
        pool.IsReady = true;
        pool.Step();
        Check("and then makes way at once", pool.Steps.Walls == HallWalls.GamesRoom && pool.Steps.Level == 0f && pool.Dark.IsFull);
        pool.Until(() => pool.IsThere);
        pool.IsPool = false;
        pool.Step();
        Check("a room that is there stays for the other game", pool.Steps.Walls == HallWalls.GamesRoom && pool.Steps.Level == 1f);
        pool.IsReady = false;
        pool.Step();
        Check("a room that breaks is gone in that picture, and the dark hall is there", pool.Steps.Walls == HallWalls.Dark && pool.Steps.IsHallUp && pool.Dark.IsFull);

        foreach (Surroundings chosen in Enum.GetValues(typeof(Surroundings)))
        {
            var alarm = new World { IsWanted = true, IsPool = true, Chosen = chosen };
            alarm.Until(() => alarm.IsThere);
            alarm.Alarm();
            bool isGone = alarm.Steps.Walls == HallWalls.None && !alarm.Steps.IsHallUp && alarm.Dark.Share == 0f;
            alarm.Step();
            Check($"an alarm shows the ship at once: {chosen}", isGone && alarm.Steps.Walls == HallWalls.None && alarm.Dark.Share == 0f);
            alarm.IsWanted = true;
            float back = alarm.Until(() => alarm.IsThere);
            Check($"and after it everything comes back: {chosen}", alarm.IsThere && back < 1.5f && alarm.Wrong == null, $"{back:0.00} {alarm.Wrong}");
        }
    }

    /// <summary>Whatever somebody presses, and whatever happens to the ship meanwhile: never half a room, and never stuck.</summary>
    private static void AnyOrder()
    {
        var random = new System.Random(41);
        string wrong = null;
        int stuck = 0, seen = 0;
        for (int round = 0; round < 400; round++)
        {
            var world = new World { IsPool = random.Next(2) == 0, IsReady = random.Next(3) > 0 };
            for (int change = 0; change < 12; change++)
            {
                switch (random.Next(7))
                {
                    case 0:
                    case 1:
                        world.Chosen = (Surroundings)random.Next(3);
                        break;
                    case 2:
                        world.IsWanted = !world.IsWanted;
                        break;
                    case 3:
                        world.IsWanted = true;
                        break;
                    case 4:
                        world.IsPool = !world.IsPool;
                        break;
                    case 5:
                        world.IsReady = true;
                        break;
                    default:
                        world.Alarm();
                        break;
                }
                for (int i = random.Next(80); i >= 0; i--)
                {
                    world.Step((float)random.NextDouble() * 0.03f);
                    seen |= 1 << (int)world.Steps.Walls;
                }
                wrong ??= world.Wrong;
            }
            world.Until(() => world.IsThere);
            stuck += world.IsThere ? 0 : 1;
        }
        Check("in any order: no ship in the room, no room without its dark door", wrong == null, wrong ?? "");
        Check("in any order: what was chosen stands there in the end", stuck == 0 && seen == 15, $"{stuck} stuck, {seen}");
    }

    // ---------- What one chooses ----------

    private static void Choice()
    {
        var walk = new List<Surroundings> { Surroundings.DarkHall };
        for (int i = 0; i < 3; i++)
        {
            walk.Add(HallRoom.After(walk[i], hasRoom: true));
        }
        Check("the button goes round all three", string.Join(" ", walk) == "DarkHall Cyclops GamesRoom DarkHall", string.Join(" ", walk));
        Check("and leaves out a room that can't be shown", HallRoom.After(Surroundings.Cyclops, false) == Surroundings.DarkHall
            && HallRoom.After(Surroundings.GamesRoom, false) == Surroundings.DarkHall);

        var there = new HashSet<string> { "pool", "tennis", "pool-dark", "tennis-ship" };
        string Light(HallKind game, Surroundings around) => HallRoom.LightFor(game, around, there.Contains);
        Check("every place has a light, and one that is missing is replaced", Light(HallKind.Pool, Surroundings.GamesRoom) == "pool"
            && Light(HallKind.Pool, Surroundings.DarkHall) == "pool-dark" && Light(HallKind.Pool, Surroundings.Cyclops) == "pool"
            && Light(HallKind.Tennis, Surroundings.GamesRoom) == "tennis" && Light(HallKind.Tennis, Surroundings.DarkHall) == "tennis"
            && Light(HallKind.Tennis, Surroundings.Cyclops) == "tennis-ship");

        // At the wall nobody knows yet which game it will be. Whoever begins, stops or gets the room must find his light read.
        string late = "";
        foreach (Surroundings chosen in Enum.GetValues(typeof(Surroundings)))
        {
            List<string> wanted = HallRoom.LightsFor(chosen).ToList();
            var steps = new RoomSteps();
            steps.Start(chosen);
            foreach (HallKind game in new[] { HallKind.Tennis, HallKind.Pool })
            {
                foreach (Surroundings around in new[] { steps.Around, chosen, Surroundings.Cyclops })
                {
                    string light = HallRoom.LightFor(game, around);
                    late += wanted.Contains(light) ? "" : $" {light} for {game} in {chosen}";
                }
            }
        }
        Check("the lights of both games are read before one of them begins", late == "", late);
        Check("the large ones only for whoever has chosen the games room", !HallRoom.LightsFor(Surroundings.DarkHall).Contains("pool")
            && !HallRoom.LightsFor(Surroundings.Cyclops).Contains("tennis"));
        Check("large tables are tight in the ship, the usual ones aren't", HallArea.IsTight(TableSize.Snooker9) && HallArea.IsTight(TableSize.Snooker12)
            && HallArea.IsTight(TableSize.Carom10) && !HallArea.IsTight(TableSize.Pool8) && !HallArea.IsTight(TableSize.Pool9) && !HallArea.IsTight(TableSize.English7));
    }

    /// <summary>What HallRoom looks for in the files. They are made in Blender, so a new one may have lost a name.</summary>
    private static void Model()
    {
        string[] all = typeof(HallRoom).Assembly.GetManifestResourceNames();
        bool IsThere(string name) => Array.IndexOf(all, "HundoBuddy." + name + ".hba") >= 0;
        string missing = "";
        foreach (HallKind game in new[] { HallKind.Tennis, HallKind.Pool })
        {
            foreach (Surroundings around in Enum.GetValues(typeof(Surroundings)))
            {
                string light = HallRoom.LightFor(game, around);
                missing += IsThere("light-" + light) ? "" : " " + light;
            }
        }
        if (!IsThere("gamesroom"))
        {
            Check("without the model nobody asks for its light", missing.Trim() == "tennis tennis tennis pool pool pool", missing);
            return;
        }
        Check("every light that a game asks for is in the plugin", missing == "", missing);
        ModelFile room = ModelFile.Read(ModelStock.Load("gamesroom"));
        string lost = string.Join(" ", new[] { "LampsOn", "PanesOn", "LampsOff", "PanesOff", "Sea" }.Where(part => !room.Nodes.Any(node => node.Name == part)));
        Check("the games room has lamps for both games, and a sea", lost == "", lost);
        ModelFile.Node sea = room.Nodes.First(node => node.Name == "Sea");
        Vector3 size = room.Shapes[sea.Shape].Size;
        // Along its own z it slides 30 cm to either side, and has to fill the windows all the time.
        Check("the sea is longer than the room by what it moves", size.z * sea.Size.z > HallRoom.Right - HallRoom.Left + 2f * HallRoom.SeaWay || size.z * sea.Size.z > HallRoom.Front - HallRoom.Back + 2f * HallRoom.SeaWay,
            $"{size} at {sea.Place}, turned {sea.Turn}, sized {sea.Size}");
    }

    private static void Setting()
    {
        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "test.cfg");
            Surroundings Start()
            {
                HallRoom.Bind(new ConfigFile(path, false));
                return HallRoom.Chosen;
            }
            bool HasOld() => File.ReadAllText(path).Contains("CalmHall");

            Check("setting: the dark hall, when nobody has chosen", Start() == Surroundings.DarkHall && !HasOld() && HallRoom.Word == "Room: dark hall");
            File.WriteAllText(path, "[TableTennis]\r\n\r\nCalmHall = true\r\n");
            Check("setting: whoever had the calm hall keeps it", Start() == Surroundings.DarkHall && !HasOld());
            File.WriteAllText(path, "[TableTennis]\r\n\r\nBestOf = Five\r\nCalmHall = false\r\n");
            Check("setting: whoever had switched it off sees his ship", Start() == Surroundings.Cyclops && !HasOld() && File.ReadAllText(path).Contains("BestOf = Five")
                && HallRoom.Word == "Room: Cyclops", File.ReadAllText(path));
            File.WriteAllText(path, File.ReadAllText(path).Replace("Surroundings = Cyclops", "Surroundings = GamesRoom"));
            Check("setting: and that happens only once", Start() == Surroundings.GamesRoom && Start() == Surroundings.GamesRoom && HallRoom.Word == "Room: games room");
            Check("setting: the tight table is only said in the Cyclops", HallRoom.TightWord(TableSize.Snooker12) == null);
            File.WriteAllText(path, "[Games]\r\n\r\nSurroundings = Cyclops\r\n");
            Start();
            Check("setting: and there once", HallRoom.TightWord(TableSize.Pool9) == null && HallRoom.TightWord(TableSize.Snooker12) != null
                && HallRoom.TightWord(TableSize.Snooker12) == null);
        }
        finally
        {
            Directory.Delete(folder, true);
            typeof(HallRoom).GetField("_chosen", WiringTests.Any).SetValue(null, null); // As for the tests before and after.
        }
    }

    // ---------- Which game ----------

    private static void Games()
    {
        Check("whoever comes second joins the game that runs", HallRules.Joins(HallKind.Pool, HallKind.Tennis) == HallKind.Pool
            && HallRules.Joins(HallKind.Tennis, HallKind.Pool) == HallKind.Tennis && HallRules.Joins(HallKind.None, HallKind.Pool) == HallKind.Pool);
        bool isSame = true;
        foreach ((ushort a, ushort b) in new (ushort, ushort)[] { (1, 2), (2, 1), (0, 65535) })
        {
            HallKind mine = HallRules.After(HallKind.Tennis, a, HallKind.Pool, b), theirs = HallRules.After(HallKind.Pool, b, HallKind.Tennis, a);
            isSame &= mine == theirs && mine == (a < b ? HallKind.Tennis : HallKind.Pool);
        }
        Check("two in the same moment: both PCs decide the same", isSame && HallRules.After(HallKind.Pool, 9, HallKind.None, 1) == HallKind.Pool);
    }

    /// <summary>One PC's side of HallGames, with conductors that only note what they are told.</summary>
    private sealed class Computer
    {
        public ushort Me;
        public HallKind Plays;
        public bool HasPool = true, HasTennis = true, IsPoolBroken, IsAsked, HasWindow;
        public int Hand = -1, Cleared, Asked;
        public string Said;
        public List<Computer> Others = new();

        /// <summary>HallGames is one for each PC, so it looks through these eyes for a moment.</summary>
        public void As(Action what)
        {
            HallGames.AskMine = () => Plays;
            HallGames.AskMe = () => Me;
            HallGames.ClearHall = () => Cleared++;
            HallGames.Say = said => Said = said;
            HallGames.AskWindow = () => HasWindow;
            HallGames.TakeBat = HasTennis ? hand => Take(HallKind.Tennis, hand) : null;
            HallGames.TakeCue = HasPool ? hand => Take(HallKind.Pool, IsPoolBroken ? -1 : hand) : null;
            HallGames.LeaveTennis = HallGames.LeavePool = () => Plays = HallKind.None;
            HallGames.IsTennisOn = () => Plays == HallKind.Tennis || Others.Any(one => one.Plays == HallKind.Tennis);
            HallGames.IsPoolOn = () => HasPool && (Plays == HallKind.Pool || Others.Any(one => one.Plays == HallKind.Pool));
            HallGames.FriendsAtTennis = ids => ids.AddRange(Others.Where(one => one.Plays == HallKind.Tennis).Select(one => one.Me));
            HallGames.FriendsAtPool = ids => ids.AddRange(Others.Where(one => one.Plays == HallKind.Pool).Select(one => one.Me));
            HallGames.KnowsPool = HasPool ? id => Others.Any(one => one.Me == id && one.HasPool) : null;
            HallGames.AskFriend = kind =>
            {
                Asked++;
                return IsAsked;
            };
            HallGames.Reset();
            what();
        }

        private void Take(HallKind kind, int hand)
        {
            if (hand >= 0)
            {
                Plays = kind;
                Hand = hand;
            }
        }
    }

    private static Computer[] Ship(int count)
    {
        var all = new Computer[count];
        for (int i = 0; i < count; i++)
        {
            all[i] = new Computer { Me = (ushort)(i + 1) };
        }
        foreach (Computer one in all)
        {
            one.Others.AddRange(all.Where(other => other != one));
        }
        return all;
    }

    private static void TwoComputers()
    {
        FieldsKept kept = new();
        try
        {
            Computer[] two = Ship(2);
            two[0].As(() => HallGames.Took(HallKind.Pool, 1));
            two[1].As(() => HallGames.Took(HallKind.Tennis, 0));
            Check("a bat while the friend plays pool is a cue", two[1].Plays == HallKind.Pool && two[1].Hand == 0);
            two[1].As(() => HallGames.Took(HallKind.Tennis, 1));
            Check("who holds something already takes nothing else", two[1].Plays == HallKind.Pool && two[1].Hand == 0);

            two = Ship(2);
            two[1].HasPool = false;
            two[1].Plays = HallKind.Tennis;
            two[0].Plays = HallKind.Pool;
            two[0].As(() => HallGames.Look(0));
            two[1].As(() => HallGames.Look(0));
            Check("a friend with an older HundoBuddy pulls nobody away from the pool", two[0].Plays == HallKind.Pool && two[1].Plays == HallKind.Tennis);
            two[1].Plays = HallKind.None;
            two[1].As(() => HallGames.Took(HallKind.Pool, 1));
            bool isNothing = two[1].Plays == HallKind.None;
            two[1].As(() => HallGames.Took(HallKind.Tennis, 1));
            Check("without a pool there are only bats, whatever the friend plays", isNothing && two[1].Plays == HallKind.Tennis);
            two[1].Plays = HallKind.None;
            two[1].HasPool = true;
            two[1].As(() =>
            {
                HallGames.TakeCue = null; // It has failed too often on this PC.
                HallGames.Took(HallKind.Tennis, 1);
            });
            Check("nor does a broken one take the bat away", two[1].Plays == HallKind.Tennis);

            // Everybody at once, in every combination, and each looks when he likes.
            var random = new System.Random(12);
            int apart = 0, rounds = 0;
            for (int count = 2; count <= 4; count++)
            {
                for (int choice = 0; choice < 1 << count; choice++, rounds++)
                {
                    Computer[] all = Ship(count);
                    for (int i = 0; i < count; i++)
                    {
                        all[i].Plays = (choice >> i & 1) == 0 ? HallKind.Tennis : HallKind.Pool;
                    }
                    HallKind first = all[0].Plays;
                    for (int look = 0; look < 60; look++)
                    {
                        all[random.Next(count)].As(() => HallGames.Look(0));
                    }
                    apart += all.All(one => one.Plays == first) ? 0 : 1;
                }
            }
            Check("whoever takes a bat and a cue in the same moment ends up at one table, the one of the lowest number", apart == 0, $"{apart} of {rounds}");

            two = Ship(2);
            two[0].Plays = HallKind.Tennis;
            two[0].IsAsked = true;
            two[0].As(() => HallGames.Want(HallKind.Pool));
            Check("with a friend at the table he is asked before the game changes", two[0].Asked == 1 && two[0].Plays == HallKind.Tennis);
            bool canCome = false, canOldCome = true;
            two[1].Plays = HallKind.Tennis;
            two[0].As(() => canCome = HallGames.CanFriendCome);
            two[1].HasPool = false;
            two[0].As(() => canOldCome = HallGames.CanFriendCome);
            two[1].HasPool = true;
            two[1].Plays = HallKind.None;
            Check("the board only says that he has to agree when his HundoBuddy has the pool", canCome && !canOldCome);
            two[0].IsAsked = false;
            two[0].As(() => HallGames.Want(HallKind.Pool));
            Check("alone it changes at once, and the hall stays", two[0].Plays == HallKind.Pool && two[0].Cleared == 0 && !HallGames.IsSwitching);
            two[0].Plays = two[1].Plays = HallKind.Tennis;
            two[0].As(() =>
            {
                HallGames.AskFriend = null;
                HallGames.Want(HallKind.Pool);
            });
            Check("a friend who can't be asked isn't left alone at the table", two[0].Plays == HallKind.Tennis);
            two[0].Plays = HallKind.Pool;
            two[1].As(() => HallGames.Look(0));
            Check("who has to change is told why", two[1].Plays == HallKind.Pool && two[1].Said != null && two[1].Said.Contains("pool") && two[0].Said == null);
            two[1].Plays = HallKind.None;
            two[0].Plays = HallKind.Tennis;
            two[0].IsPoolBroken = true;
            two[0].As(() => HallGames.Switch(HallKind.Pool));
            Check("a change that doesn't work leaves nobody in an empty hall", two[0].Plays == HallKind.None && two[0].Cleared == 1);
            two[0].As(() => HallGames.Switch(HallKind.Pool));
            Check("and there is nothing to change without a game", two[0].Plays == HallKind.None && two[0].Cleared == 1);

            two = Ship(2);
            two[0].Plays = HallKind.Tennis;
            Exception thrown = null;
            two[0].As(() =>
            {
                HallGames.TakeCue = _ => throw new InvalidOperationException("broken");
                try
                {
                    HallGames.Switch(HallKind.Pool);
                }
                catch (InvalidOperationException e)
                {
                    thrown = e;
                }
            });
            Check("not even when it fails halfway", thrown != null && two[0].Cleared == 1 && !HallGames.IsSwitching);

            // I have said yes to the pool, and the friend with the lower number hasn't heard it yet. So he still counts as somebody at the tennis.
            two = Ship(2);
            two[0].Plays = two[1].Plays = HallKind.Tennis;
            HallKind early = HallKind.None, late = HallKind.None;
            two[1].As(() =>
            {
                HallGames.Switch(HallKind.Pool);
                double now = TennisHub.Now;
                for (double t = 0; t < 4; t += 0.25)
                {
                    HallGames.Look(now + t);
                }
                early = two[1].Plays;
                HallGames.Look(now + 6);
                late = two[1].Plays;
            });
            Check("whoever goes over after a yes isn't fetched back before the friend has heard it", early == HallKind.Pool && late == HallKind.Tennis, $"{early}, later {late}");

            two = Ship(2);
            two[0].Plays = HallKind.Pool;
            two[1].Plays = HallKind.Tennis;
            two[1].HasWindow = true;
            two[1].As(() => HallGames.Look(0));
            two[1].As(() => HallGames.Switch(HallKind.Pool));
            bool isLeft = two[1].Plays == HallKind.Tennis && two[1].Cleared == 0 && two[1].Said == null;
            two[1].As(() =>
            {
                HallGames.Look(0);
                two[1].HasWindow = false;
                HallGames.Look(1.1);
            });
            Check("with a window open nobody loses his table, and a second after it he goes over", isLeft && two[1].Plays == HallKind.Pool && two[1].Said != null);

            two = Ship(2);
            two[0].Plays = HallKind.Tennis;
            two[1].Plays = HallKind.Pool;
            two[1].HasTennis = false;
            bool hasTennis = true, isAskedFor = true;
            two[1].As(() =>
            {
                hasTennis = HallGames.HasTennis;
                isAskedFor = HallGames.Want(HallKind.Tennis);
                HallGames.Look(0);
            });
            Check("without a table tennis on this PC nothing leads there, and nothing is said about it", !hasTennis && !isAskedFor && two[1].Plays == HallKind.Pool
                && two[1].Cleared == 0 && two[1].Asked == 0 && two[1].Said == null);
        }
        finally
        {
            kept.Back();
        }
    }

    /// <summary>What HallGames asks belongs to the plugin, and other tests may look at it.</summary>
    private sealed class FieldsKept
    {
        private readonly List<(System.Reflection.FieldInfo Field, object Value)> _all = typeof(HallGames).GetFields(WiringTests.Any)
            .Where(field => typeof(Delegate).IsAssignableFrom(field.FieldType)).Select(field => (field, field.GetValue(null))).ToList();

        public void Back()
        {
            _all.ForEach(one => one.Field.SetValue(null, one.Value));
            HallGames.Reset();
        }
    }

    // ---------- Standing in it ----------

    private static void Standing()
    {
        var random = new System.Random(77);
        float Any(float low, float high) => low + (float)random.NextDouble() * (high - low);
        float worstPlace = 0f, worstWay = 0f, worstTurn = 0f;
        bool isHeightKept = true;
        for (int i = 0; i < 3000; i++)
        {
            var head = new Vector3(Any(-1.5f, 1.5f), Any(-0.5f, 1.8f), Any(-1.5f, 1.5f));
            float look = Any(-180f, 180f), yaw = Any(-400f, 400f), aside = Any(-180f, 180f), height = Any(-1.5f, 0.5f);
            var spot = new Vector2(Any(-3.5f, 3.5f), Any(-4f, 1.2f));
            bool byHead = random.Next(2) == 0;
            HallSums.Put(spot, yaw, aside, byHead, head, StandSums.Turn(look), height, out Vector3 place, out Quaternion way, out float ahead);
            Vector3 stands = place + way * head;
            worstPlace = Math.Max(worstPlace, (HallSums.Ground(stands) - spot).magnitude);
            isHeightKept &= place.y == height;
            // Where the head looks now, or where the room's ahead is, has to be the way that was asked for.
            worstWay = Math.Max(worstWay, Apart(StandSums.Heading(way * StandSums.Turn(byHead ? look : aside)), yaw));
            worstWay = Math.Max(worstWay, Apart(StandSums.Heading(way * StandSums.Turn(aside)), ahead));
            // And a turn after it goes round the head.
            HallSums.Put(HallSums.Ground(stands), ahead + 30f, aside, false, head, StandSums.Turn(look), height, out Vector3 turned, out Quaternion turnedWay, out float after);
            worstTurn = Math.Max(worstTurn, Math.Max((turned + turnedWay * head - stands).magnitude * 10f, Apart(after, ahead + 30f)));
        }
        Check("standing: the head is over the spot and looks the way that was asked for", worstPlace < 1e-4f && worstWay < 0.01f && isHeightKept, $"{worstPlace} m, {worstWay} degrees");
        Check("standing: a turn goes round the head", worstTurn < 0.02f, worstTurn.ToString());
        Check("standing: ways are between 0 and 360", HallSums.Round(-90f) == 270f && HallSums.Round(725f) == 5f && HallSums.Round(0f) == 0f && HallSums.Round(360f) == 0f);

        float eyes = 1f;
        for (int i = 0; i < 40; i++)
        {
            eyes += HallSums.Lean(eyes, -0.05f);
        }
        float lowest = eyes;
        for (int i = 0; i < 40; i++)
        {
            eyes += HallSums.Lean(eyes, 0.05f);
        }
        Check("standing: a lean ends 25 cm and 1.20 m over the cloth", Near(lowest, 0.25f) && Near(eyes, 1.20f), $"{lowest} {eyes}");
        Check("standing: who is higher already can only come down", HallSums.Lean(1.5f, 0.05f) == 0f && Near(HallSums.Lean(1.5f, -0.05f), -0.05f)
            && HallSums.Lean(0.1f, -0.05f) == 0f && Near(HallSums.Lean(0.1f, 0.05f), 0.05f));

        bool isHome = true, isStill = true;
        for (float x = -5f; x <= 5f; x += 0.05f)
        {
            for (float z = -5.5f; z <= 2.5f; z += 0.05f)
            {
                var at = new Vector2(x, z);
                Vector2 home = HallArea.Home.Nearest(at);
                isHome &= home.x is >= -3.02f and <= 2.92f && home.y is >= -3.55f and <= 0.70f;
                bool wasIn = x is >= -3.02f and <= 2.92f && z is >= -3.55f and <= 0.70f;
                isStill &= !wasIn || home == at;
            }
        }
        Check("standing: nobody is left in a wall when the ship comes back, and who isn't in one isn't moved", isHome && isStill);
        HallArea room = HallArea.LargeRoom, ship = HallArea.ShipsRoom;
        Check("standing: buttons and the stick stop 20 cm before the walls", Near(room.Left, -3.55f) && Near(room.Right, 3.45f) && Near(room.Back, -4.03f) && Near(room.Front, 1.17f)
            && Near(ship.Left, -3f) && Near(ship.Right, 2.9f) && Near(ship.Back, -3.45f) && Near(ship.Front, 0.35f));
        Check("standing: without a hall, the ship's room counts", !HallRoom.IsShown && HallRoom.Inside(new Vector2(-9f, 9f)) == new Vector2(-3f, 0.35f) && HallRoom.IsLit);
        Check("standing: nobody at a table, nothing to ask", !HallStand.IsHeld && !HallStand.IsLocked && !HallStand.IsPaused && !HallStand.TryToTable(out _));
    }

    // ---------- What stops a game ----------

    private static void Watching()
    {
        var watch = new HallWatch();
        bool isQuiet = watch.MayShowHall && watch.Alarm == null && !watch.IsHeadsetOff;
        watch.WatchWindows(false, 10.0);
        watch.WatchWindows(false, 10.2);
        bool isMoment = !watch.IsWindowOpen;
        watch.WatchWindows(true, 10.25);
        watch.WatchWindows(false, 10.28);
        watch.WatchWindows(false, 10.5);
        Check("a window counts after a third of a second, and a stutter doesn't", isQuiet && isMoment && !watch.IsWindowOpen);
        watch.WatchWindows(false, 10.6);
        Check("then the hall makes way for it", watch.IsWindowOpen && !watch.MayShowHall);
        watch.WatchWindows(true, 10.7);
        Check("and comes back as soon as it is closed", !watch.IsWindowOpen && watch.MayShowHall);
        watch.WatchWindows(false, 11);
        watch.WatchWindows(false, 12);
        watch.Clear();
        Check("nothing of it is left for the next game", !watch.IsWindowOpen && watch.MayShowHall && !watch.HasAlarmChanged && !watch.HasSeenShip);
    }

    // ---------- The panel ----------

    private static void Panel()
    {
        var layout = new TennisPanelLayout();
        string wrong = "";
        for (int strip = 0; strip < TennisPanelLayout.Strips; strip++)
        {
            int first = TennisPanelLayout.BelowFirst + strip * TennisPanelLayout.OnStrip;
            TennisBoardLayout.Spot sheet = TennisPanelLayout.Strip(strip);
            for (int count = 0; count <= TennisPanelLayout.OnStrip; count++)
            {
                layout.Below[strip] = count;
                for (int i = 0; i < count; i++)
                {
                    TennisBoardLayout.Spot one = layout.BelowSpot(first + i);
                    bool isHit = layout.Hit(0, one.X, one.Y) == first + i && layout.Hit(0, one.X - one.Width / 2f, one.Y + one.Height / 2f) == first + i;
                    bool isInside = Math.Abs(one.X) + one.Width / 2f <= sheet.Width / 2f - 3f && Math.Abs(one.Y - sheet.Y) + one.Height / 2f <= sheet.Height / 2f - 3f;
                    bool isApart = i == 0 || one.X - one.Width / 2f - layout.BelowSpot(first + i - 1).X - layout.BelowSpot(first + i - 1).Width / 2f > 7f;
                    wrong += isHit && isInside && isApart ? "" : $" {strip}, {i} of {count}";
                }
                wrong += layout.Hit(0, 0f, sheet.Y) >= 0 == count > 0 ? "" : $" {strip}, {count}";
            }
            layout.Below[strip] = 0;
        }
        Check("strips: up to three buttons beside each other, each found by the finger on it", wrong == "", wrong);
        TennisBoardLayout.Spot upper = TennisPanelLayout.Strip(0), lower = TennisPanelLayout.Strip(1);
        Check("strips: they lie below the panel and apart from each other", upper.Y + upper.Height / 2f < -TennisPanelLayout.Height / 2f - 10f
            && lower.Y + lower.Height / 2f < upper.Y - upper.Height / 2f - 10f);

        Vector3 point = new(1f, 0.2f, 0f), near = new(1.05f, 0.2f, 0f), far = new(0.2f, 0.3f, 0f);
        Check("a guest's button is felt in the hand that has pressed it", HallPanel.IsLeftNearer(point, near, true, far, true) && !HallPanel.IsLeftNearer(point, far, true, near, true)
            && !HallPanel.IsLeftNearer(point, near, false, far, true) && HallPanel.IsLeftNearer(point, far, true, near, false));
    }

    // ---------- What calls what ----------

    private static void Wiring()
    {
        List<string> Names(Type type, string name) => WiringTests.Calls(WiringTests.Of(type, name)).Select(one => one.Name).ToList();
        List<string> draw = Names(typeof(TennisHub), "Draw");
        Check("wiring: a guest gets his picture after the look around and before anything of the tennis", draw.IndexOf("Check") < draw.IndexOf("Visit")
            && draw.IndexOf("Visit") < draw.IndexOf("TakePlace") && draw.IndexOf("get_HasGuest") is int asked && asked >= 0 && asked < draw.IndexOf("Visit"));
        List<string> visit = Names(typeof(TennisHub), "Visit");
        int frame = visit.IndexOf("Frame");
        Check("wiring: before a guest does anything, the rig stands and the way to the menu is watched", frame > 0 && visit.IndexOf("TakePlace") < visit.IndexOf("Nail")
            && visit.IndexOf("Nail") < frame && visit.IndexOf("ReadMenu") < frame && visit.IndexOf("set_DrawnAt") is int drawn && drawn >= 0 && drawn < frame);
        Check("wiring: a guest that fails too often is thrown out, and the tennis isn't", visit.IndexOf("Give") > frame && visit.Contains("SendAway") && !visit.Contains("Break"));
        List<string> look = Names(typeof(TennisStand), "Check"), panel = Names(typeof(PoolTable), "Panel");
        int opens = look.IndexOf("OpenMenu"), isGuests = look.IndexOf("get_HasGuest");
        Check("wiring: at a guest's table only SteamVR's own button opens the game's menu by itself", isGuests > look.IndexOf("get_MenuDown") && isGuests < opens
            && look.IndexOf("get_IsMenuButton") is int own && own > isGuests && own < opens, string.Join(" ", look));
        Check("wiring: there Y or B are the guest's business, and he hears of them once", panel.IndexOf("get_IsCalled") >= 0 && panel.IndexOf("Hold") > panel.IndexOf("IsFar")
            && panel.IndexOf("IsFar") >= 0 && panel.IndexOf("Ring") >= 0 && panel.IndexOf("OpenMenu") > panel.IndexOf("Hold") && panel.IndexOf("Bring") > panel.IndexOf("Hold"),
            string.Join(" ", panel));
        Check("wiring: a panel that he calls comes beside him, and the pool's never comes inside the table", panel.IndexOf("Aside") >= 0 && panel.IndexOf("Aside") < panel.IndexOf("Bring")
            && new[] { "Panel", "ShowPage" }.All(name => HarmonyLib.PatchProcessor.GetOriginalInstructions(WiringTests.Of(typeof(PoolTable), name))
                .Any(line => line.operand is PoolPages.LowestPanel)));
        List<string> called = Names(typeof(HallHands), "get_IsCalled");
        Check("wiring: he doesn't hear of SteamVR's own button, nor of anything while the game has its buttons",
            called.Contains("get_MenuDown") && called.Contains("get_IsMenuButton") && called.Contains("get_IsLocked"));
        Check("wiring: his tight hand is asked about while the button is held", Names(typeof(TennisHands), "CountMenu").Contains("get_IsGripTight"));
        List<string> tick = Names(typeof(HallRoom), "Tick");
        Check("wiring: the dark hall goes on before the room is looked at", tick.IndexOf("Tick") == 0 && tick.Contains("Step"));
        List<string> play = Names(typeof(TableTennis), "Play");
        Check("wiring: the tennis looks after the whole hall", play.Contains("ShowHall") && WiringTests.Calls(WiringTests.Of(typeof(TableTennis), "Play")).Any(one => one.DeclaringType == typeof(HallRoom) && one.Name == "Tick")
            && !WiringTests.Calls(WiringTests.Of(typeof(TableTennis), "Play")).Any(one => one.DeclaringType == typeof(TennisHall)));
        List<string> start = Names(typeof(CrewFeatures), "Bind");
        Check("wiring: the setting is bound and the games are known", WiringTests.Calls(WiringTests.Of(typeof(CrewFeatures), "Bind")).Any(one => one.DeclaringType == typeof(HallRoom))
            && WiringTests.Calls(WiringTests.Of(typeof(CrewFeatures), "Register")).Any(one => one.DeclaringType == typeof(HallGames)) && start.Count > 0);
        System.Reflection.MethodInfo[] steps = { WiringTests.Of(typeof(HallRoom), "Draw") };
        List<string> drawn2 = WiringTests.Calls(steps[0]).Select(one => one.Name).ToList();
        Check("wiring: you are home before the ship's own walls are drawn", drawn2.IndexOf("ComeHome") >= 0 && drawn2.IndexOf("ComeHome") < drawn2.IndexOf("Replace"));
        Check("wiring: signs of the ship are hidden with it, and only for the larger room", (QuietStep.All & QuietStep.HideSigns) == 0
            && Names(typeof(TennisQuiet), "Use").Contains("Hold") && Names(typeof(TennisQuiet), "Give").Count(name => name == "Give") >= 2);
    }
}
