using System;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;
using Random = System.Random;

namespace HundoBuddyTests.Pool;

/// <summary>
/// The computer's drone at the pool table: whole visits of it and of a player who walks about, on every table and in the
/// hall and the ship. Measured is what one would see: whether it goes through anything, whether it stands in somebody's
/// way, and whether it still holds its cue.
/// </summary>
internal static partial class PoolDroneTests
{
    private const double Picture = 1.0 / 90;

    public static void Run()
    {
        foreach (bool isAboard in new[] { false, true })
        {
            // The computer doesn't play carom: that table is for practice.
            foreach (TableSize size in new[] { TableSize.Pool8, TableSize.Pool9, TableSize.English7, TableSize.Snooker9, TableSize.Snooker12 })
            {
                Evening(size, isAboard);
            }
        }
        Rooms();
        Round();
        Asks();
        Jumps();
        Begins();
        Moods();
        Match(PoolGame.EightBall);
        Match(PoolGame.Blackball);
        Soft();
        Unseen();
    }

    private static PoolRobotTable Table(PoolGame game, int seed, TableSize size)
    {
        PoolRules rules = PoolRules.Usual(game);
        rules.Table = size;
        return new PoolRobotTable(rules, PoolLevel.Easy, PoolLevel.Easy, seed);
    }

    /// <summary>Metres from a point to the box of the table, or below 0 in it.</summary>
    private static double ToTable(TablePlan table, V3 at)
    {
        double x = Math.Abs(at.x) - table.OuterLength / 2, y = Math.Abs(at.y) - table.OuterWidth / 2, z = at.z - table.RailTop;
        return x <= 0 && y <= 0 && z <= 0 ? Math.Max(x, Math.Max(y, z))
            : Math.Sqrt(Square(Math.Max(0, x)) + Square(Math.Max(0, y)) + Square(Math.Max(0, z)));
    }

    /// <summary>The same for a cue: between the cushions it may be as low as the cloth.</summary>
    private static double ToFrame(TablePlan table, V3 at) =>
        Math.Abs(at.x) < table.Length / 2 && Math.Abs(at.y) < table.Width / 2 ? at.z : ToTable(table, at);

    private static double ToBox(V3 at, double halfX, double halfY, double low)
    {
        double x = Math.Abs(at.x) - halfX, y = Math.Abs(at.y) - halfY, z = low - at.z;
        return x <= 0 && y <= 0 && z <= 0 ? Math.Max(x, Math.Max(y, z))
            : Math.Sqrt(Square(Math.Max(0, x)) + Square(Math.Max(0, y)) + Square(Math.Max(0, z)));
    }

    private static double Square(double value) => value * value;

    private static double ToLine(V3 from, V3 to, V3 at)
    {
        V3 way = to - from;
        double share = Math.Max(0, Math.Min(1, V3.Dot(at - from, way) / Math.Max(1e-9, V3.Dot(way, way))));
        return (V3.Add(from, way, share) - at).Len;
    }

    /// <summary>The lamp over a table, in half its length and width. The long one hangs over the snooker tables.</summary>
    private static (double X, double Y) Lamp(TableSize size, bool isAboard) =>
        isAboard ? (0, 0) : size is TableSize.Snooker12 or TableSize.Snooker9 ? (1.362, 0.372) : (0.995, 0.195);

    // ---------- An evening ----------

    private static void Evening(TableSize size, bool isAboard)
    {
        TablePlan table = TablePlan.Of(size);
        PoolGame game = size switch
        {
            TableSize.Snooker9 or TableSize.Snooker12 => PoolGame.Snooker,
            TableSize.English7 => PoolGame.Blackball,
            TableSize.Pool9 => PoolGame.NineBall,
            _ => PoolGame.EightBall,
        };
        (double lampX, double lampY) = Lamp(size, isAboard);
        var chance = new Random(11 + (int)size);
        double inTable = 9, cueInTable = 9, inLamp = 9, cueInLamp = 9, inWall = 9, toYou = 9, waitsFrom = 9, arm = 0, inCue = 9, goes = 0, turns = 0, hides = 9,
            shortest = 9, clock = 5, cueGoes = 0;
        string worst = "";
        int shots = 0;
        for (int visit = 0; visit < 14; visit++)
        {
            PoolRobotTable at = Table(game, 40 + visit, size);
            if (visit > 1)
            {
                at.Scatter();
            }
            PoolRobot robot = at.Player;
            var drone = new PoolDrone();
            var flight = new DroneFlight();
            var you = new Walker(table, isAboard, chance);
            Vector3 before = default, wayBefore = default;
            V3 endBefore = default;
            bool isFirst = true;
            double waited = 0;
            void See(bool isWaiting, bool isPose, double seconds)
            {
                for (double gone = 0, strikes = 0; gone < (isPose ? strikes + robot.Leaves : seconds); gone += Picture)
                {
                    clock += Picture;
                    you.Step(Picture, isWaiting, PoolAxes.ToTable(before));
                    RobotRoom room = you.Room;
                    robot.See(room);
                    CueView view;
                    if (isPose)
                    {
                        robot.Pose(gone, table, at.Layout, out view, out strikes);
                    }
                    else
                    {
                        robot.Wait(clock, table, out view);
                    }
                    drone.Step(table, view, room, lampX, lampY, isWaiting ? room.Eyes : room.Ball, (float)Picture);
                    flight.Step((float)Picture, drone.Task);
                    V3 body = PoolAxes.ToTable(flight.Place), end = V3.Add(view.Tip, view.Way, -drone.Length);
                    Least(ref inTable, ToTable(table, body) - 0.171, "in the table", body);
                    if (lampX > 0)
                    {
                        Least(ref inLamp, ToBox(body, lampX, lampY, 1.05) - 0.171, "in the lamp", body);
                    }
                    if (view.State != CueState.Planted)
                    {
                        // While it lies on the cloth it is where a cue has to be. That is the robot's own test.
                        for (double along = 0; along <= drone.Length; along += 0.05)
                        {
                            V3 piece = V3.Add(view.Tip, view.Way, -along);
                            cueInTable = Math.Min(cueInTable, ToFrame(table, piece) - 0.006);
                            cueInLamp = lampX > 0 ? Math.Min(cueInLamp, ToBox(piece, lampX, lampY, 1.05) - 0.015) : 9;
                        }
                    }
                    Least(ref inWall, Wall(body, isAboard) - 0.171, "in the wall", body);
                    // The eyes themselves and the body below them.
                    double yours = Math.Sqrt(Square(body.x - room.Eyes.x) + Square(body.y - room.Eyes.y));
                    waited = isWaiting && room.HasCue ? waited + Picture : 0;
                    toYou = Math.Min(toYou, yours);
                    if (waited > 2.2)
                    {
                        waitsFrom = Math.Min(waitsFrom, yours);
                        hides = Math.Min(hides, Math.Min(ToLine(room.Eyes, room.Ball, body), ToLine(room.Tip, V3.Add(room.Tip, room.Way, -1.4), body)));
                    }
                    Vector3 wrist = flight.WristAt - flight.ShoulderAt;
                    arm = Math.Max(arm, wrist.magnitude);
                    inCue = Math.Min(inCue, ToLine(end, view.Tip, body));
                    shortest = Math.Min(shortest, drone.Length);
                    if (!isFirst)
                    {
                        goes = Math.Max(goes, (flight.Place - before).magnitude / Picture);
                        turns = Math.Max(turns, (flight.Way * Vector3.forward - wayBefore).magnitude / Picture);
                        cueGoes = Math.Max(cueGoes, (end - endBefore).Len / Picture);
                    }
                    (before, wayBefore, endBefore, isFirst) = (flight.Place, flight.Way * Vector3.forward, end, false);
                }
            }
            void Least(ref double least, double now, string what, V3 where)
            {
                worst = now < least && now < 0.02 ? $"{what}: {now * 1000:0} mm at {where.x:0.00} {where.y:0.00} {where.z:0.00}, visit {visit}; " : worst;
                least = Math.Min(least, now);
            }
            See(true, false, 7);
            at.Think();
            robot.Start(at.Judge, at.Layout);
            See(false, false, 1.0);
            robot.Hurry();
            if (robot.Plan.Choice == PoolChoice.None)
            {
                shots++;
                See(false, true, 0);
                robot.Rest();
            }
            See(true, false, 7);
        }
        string name = $"pool drone: {size} {(isAboard ? "in the ship" : "in the hall")}";
        Check($"{name}, it never flies through the table, the lamp or a wall", inTable > 0 && inLamp > 0 && inWall > -0.015,
            $"{shots} shots, {inTable * 1000:0}, {inLamp * 1000:0} and {inWall * 1000:0} mm away {worst}");
        Check($"{name}, its cue comes in over the rail and under the lamp", cueInTable > -0.005 && cueInLamp > -0.005, $"{cueInTable * 1000:0} and {cueInLamp * 1000:0} mm");
        Check($"{name}, it waits where you don't stand and hides nothing", waitsFrom > 0.75 && hides > 0.25, $"{waitsFrom:0.00} m from you, {hides:0.00} from what you look at");
        Check($"{name}, it never comes nearer to you than this", toYou > 0.33, $"{toYou:0.00} m");
        Check($"{name}, its arm reaches and its cue isn't in its body", arm < 0.56 && inCue > 0.16, $"{arm:0.000} and {inCue:0.000} m");
        Check($"{name}, nothing jumps", goes < 8 && turns < 8 && cueGoes < 6.5, $"{goes:0.0} m/s, {turns:0.0} rad/s, the end of its cue {cueGoes:0.0} m/s");
        Check($"{name}, its cue is a cue", shortest >= PoolDrone.ShortestCue - 1e-9 && (isAboard || shortest > 1.2), $"{shortest:0.00} m");
    }

    /// <summary>Metres to the nearest wall, as measured in the ship and in the model of the hall. The launcher counts as one.</summary>
    private static double Wall(V3 at, bool isAboard)
    {
        if (!isAboard)
        {
            return Math.Min(3.63 - Math.Abs(at.x), 2.70 - Math.Abs(at.y));
        }
        double launcher = Math.Max(1.50 - at.y, Math.Abs(at.x) - 0.95);
        return Math.Min(Math.Min(3.07 - Math.Abs(at.x), 3.20 - at.y), launcher);
    }

    /// <summary>You: from shot to shot round the table, and at the ball with the cue in your hands.</summary>
    private sealed class Walker
    {
        private readonly TablePlan _table;
        private readonly bool _isAboard;
        private readonly Random _chance;
        private double _stands, _x, _y, _stuck;
        private V3 _ball, _way;

        public Walker(TablePlan table, bool isAboard, Random chance)
        {
            (_table, _isAboard, _chance) = (table, isAboard, chance);
            (_x, _y) = (-table.OuterLength / 2 - 0.55, 0);
            Next();
        }

        public RobotRoom Room { get; private set; }

        private void Next()
        {
            _stands = 2 + 3 * _chance.NextDouble();
            _ball = new V3((_chance.NextDouble() - 0.5) * (_table.Length - 0.1), (_chance.NextDouble() - 0.5) * (_table.Width - 0.1), _table.Radius);
            double angle = 2 * Math.PI * _chance.NextDouble();
            _way = new V3(Math.Cos(angle), Math.Sin(angle), -0.08);
        }

        /// <param name="drone">Nobody walks right into somebody whom he sees.</param>
        public void Step(double seconds, bool isMyTurn, V3 drone)
        {
            // My head is over the end of the cue, but not over the table.
            double x = _ball.x - 1.1 * _way.x, y = _ball.y - 1.1 * _way.y, outX = _table.OuterLength / 2 + 0.2, outY = _table.OuterWidth / 2 + 0.2;
            if (Math.Abs(x) < outX && Math.Abs(y) < outY)
            {
                bool isEnd = outX - Math.Abs(x) < outY - Math.Abs(y);
                (x, y) = isEnd ? (x < 0 ? -outX : outX, y) : (x, y < 0 ? -outY : outY);
            }
            RobotWalk.Inside(_isAboard ? 1 : 0, ref x, ref y);
            if (!isMyTurn)
            {
                (x, y) = (-outX - 0.3, -outY - 0.2); // Out of its way.
                RobotWalk.Inside(_isAboard ? 1 : 0, ref x, ref y);
            }
            // Whoever has stood face to face with somebody for a moment steps back.
            _stuck += _stuck < 0 ? seconds : 0;
            if (_stuck < 0)
            {
                (x, y) = (_x + 2 * (_x - drone.x), _y + 2 * (_y - drone.y));
                RobotWalk.Inside(_isAboard ? 1 : 0, ref x, ref y);
            }
            // Round the table, not through it.
            double goX = x - _x, goY = y - _y, far = Math.Sqrt(goX * goX + goY * goY), step = Math.Min(far, 1.3 * seconds);
            if (far > 1e-6)
            {
                double nextX = _x + goX / far * step, nextY = _y + goY / far * step;
                if (Math.Abs(nextX) < outX - 0.02 && Math.Abs(nextY) < outY - 0.02)
                {
                    bool isEnd = outX - Math.Abs(_x) < outY - Math.Abs(_y);
                    double side = isEnd ? (_y + goY >= 0 ? 1 : -1) : _x + goX >= 0 ? 1 : -1;
                    (nextX, nextY) = isEnd ? ((_x < 0 ? -1 : 1) * outX, _y + side * 1.3 * seconds) : (_x + side * 1.3 * seconds, (_y < 0 ? -1 : 1) * outY);
                }
                double now = Square(_x - drone.x) + Square(_y - drone.y), then = Square(nextX - drone.x) + Square(nextY - drone.y);
                bool isStuck = then < now && then < 0.8 * 0.8;
                (_x, _y) = isStuck ? (_x, _y) : (nextX, nextY);
                _stuck = _stuck < 0 ? _stuck : isStuck ? _stuck + seconds : 0;
                _stuck = _stuck > 1.5 ? -2 : _stuck;
            }
            bool isThere = far < 0.05;
            _stands -= isThere && isMyTurn ? seconds : 0;
            if (_stands < 0)
            {
                Next();
            }
            V3 way = _way * (1 / _way.Len);
            Room = new RobotRoom
            {
                HasEyes = true, Eyes = new V3(_x, _y, 0.75), Ball = _ball, Aboard = _isAboard ? 1 : 0, HasCue = isThere, Tip = V3.Add(_ball, way, -0.05), Way = way,
            };
        }
    }

    // ---------- Single things ----------

    private static void Round()
    {
        string wrong = "";
        double jump = 0, back = 0;
        foreach (TableSize size in Enum.GetValues(typeof(TableSize)))
        {
            TablePlan table = TablePlan.Of(size);
            var walk = new RobotWalk();
            walk.Round(table);
            double whole = 4 * (table.OuterLength + table.OuterWidth) / 2 + Math.PI;
            walk.On(0, RobotWalk.Near, out double x, out double y);
            for (double at = 0; at <= whole; at += 0.01)
            {
                walk.On(at, RobotWalk.Near, out double nextX, out double nextY);
                jump = Math.Max(jump, Math.Sqrt(Square(nextX - x) + Square(nextY - y)));
                (x, y) = (nextX, nextY);
                back = Math.Max(back, Math.Abs(walk.Shorter(walk.Nearest(x, y) - at)));
                double off = Math.Sqrt(Square(Math.Max(0, Math.Abs(x) - table.OuterLength / 2)) + Square(Math.Max(0, Math.Abs(y) - table.OuterWidth / 2)));
                wrong += Math.Abs(off - RobotWalk.Near) > 1e-6 ? $"{size} at {at:0.00}; " : "";
            }
        }
        Check("pool drone: the way round the table is one line, always as far from it", wrong == "" && jump < 0.0101, wrong + $"{jump * 1000:0.0} mm for 10");
        Check("pool drone: and from a place on it one gets back to where that is", back < 0.02, $"{back * 1000:0.0} mm");
    }

    /// <summary>You stand where it wants to play from: it waits for a moment, a step away, and plays then anyway.</summary>
    private static void Asks()
    {
        PoolRobotTable at = Table(PoolGame.EightBall, 5, TableSize.Pool8);
        PoolRobot robot = at.Player;
        double clock = 1;
        CueView view = default;
        robot.Wait(clock, at.Table, out view);
        robot.Start(at.Judge, at.Layout);
        robot.Hurry();
        V3 way = robot.Plan.Strike.Way, ball = new(at.Layout.XOf(0), at.Layout.YOf(0), 0);
        var room = new RobotRoom { HasEyes = true, Eyes = V3.Add(ball, way, -1.2), Ball = ball };
        robot.See(room);
        bool isAsked = robot.IsInWay;
        for (int i = 0; i < 400; i++)
        {
            robot.See(room);
            robot.Wait(clock += Picture, at.Table, out view);
        }
        double near = Math.Sqrt(Square(view.Grip.x - room.Eyes.x) + Square(view.Grip.y - room.Eyes.y));
        room.Eyes = V3.Add(ball, way, 2.5);
        robot.See(room);
        Check("pool drone: it sees that you stand where it has to stand", isAsked && !robot.IsInWay);
        Check("pool drone: and waits a step away from you", near > 0.7 && near < 1.6, $"{near:0.00} m");
    }

    /// <summary>You are put beside it in a blink.</summary>
    private static void Jumps()
    {
        TablePlan table = TablePlan.Of(TableSize.Pool8);
        var walk = new RobotWalk();
        walk.Round(table);
        double clock = 0;
        var room = new RobotRoom { HasEyes = true, Eyes = new V3(-1.9, 0, 0.8), Ball = new V3(-0.6, 0, 0) };
        for (int i = 0; i < 500; i++)
        {
            walk.See(room);
            walk.Step(clock += Picture);
        }
        walk.On(walk.At, walk.Away, out double x, out double y);
        int before = walk.Jumps;
        (room.Eyes, room.Jumps) = (new V3(x, y, 0.8), 1);
        walk.See(room);
        walk.On(walk.At, walk.Away, out double thenX, out double thenY);
        double far = Math.Sqrt(Square(x - thenX) + Square(y - thenY));
        room.Jumps = 2;
        room.Eyes = new V3(-x, -y, 0.8);
        walk.See(room);
        walk.On(walk.At, walk.Away, out double lastX, out double lastY);
        double fromYou = Math.Sqrt(Square(lastX - room.Eyes.x) + Square(lastY - room.Eyes.y));
        // Before the break: you are at the head, and it leaves the score board free.
        var start = new RobotWalk();
        start.Round(table);
        room = new RobotRoom { HasEyes = true, Eyes = new V3(-1.9, 0, 0.8), Ball = new V3(-0.6, 0, 0), HasBoard = true };
        room.Board = PoolBoardLayout.Place(table, 0, false, out _);
        for (int i = 0; i < 700; i++)
        {
            start.See(room);
            start.Step(clock += Picture);
        }
        start.On(start.At, start.Away, out double standsX, out double standsY);
        double fromBoard = ToLine(new V3(room.Eyes.x, room.Eyes.y, 0), new V3(room.Board.x, room.Board.y, 0), new V3(standsX, standsY, 0));
        Check("pool drone: at the break its cue isn't in front of the score board", fromBoard > 0.55 && start.Speed == 0, $"{fromBoard:0.00} m, at {standsX:0.0} {standsY:0.0}");
        Check("pool drone: where you are put, it has already gone from", before == 0 && walk.Jumps >= 1 && far > 1 && fromYou > 0.9, $"{far:0.00} and {fromYou:0.00} m");
    }

    // ---------- What it feels ----------

    private static void Moods()
    {
        const Side it = Side.B, you = Side.A;
        string wrong = "";
        void Is(string what, DroneMood wanted, Side striker, PoolSituation now, bool wasSafety = false, bool wasBreak = false)
        {
            DroneMood mood = RobotFace.Feel(now, it, striker, wasSafety, wasBreak);
            wrong += mood == wanted ? "" : $"{what}: {mood}; ";
        }
        PoolSituation Turn(Side turn, CueBallHand hand = CueBallHand.No, bool isFree = false) => new() { Phase = PoolPhase.Shot, Turn = turn, Hand = hand, IsFree = isFree };
        Is("it pots", DroneMood.Happy, it, Turn(it));
        Is("it misses", DroneMood.Sad, it, Turn(you));
        Is("its foul", DroneMood.Sad, it, Turn(you, CueBallHand.Anywhere));
        Is("its safety", DroneMood.Calm, it, Turn(you), wasSafety: true);
        Is("a foul in its safety", DroneMood.Sad, it, Turn(you, CueBallHand.Anywhere), wasSafety: true);
        Is("its break", DroneMood.Calm, it, Turn(you), wasBreak: true);
        Is("the cue ball down at its break", DroneMood.Sad, it, Turn(you, CueBallHand.Line), wasBreak: true);
        Is("you pot", DroneMood.Calm, you, Turn(you));
        Is("you miss", DroneMood.Calm, you, Turn(it));
        Is("your foul", DroneMood.Happy, you, Turn(it, CueBallHand.Anywhere));
        Is("your foul at snooker", DroneMood.Happy, you, Turn(it, isFree: true));
        Is("it wins", DroneMood.Happy, it, new PoolSituation { Phase = PoolPhase.Over, Winner = it, Turn = you });
        Is("your black goes in too early", DroneMood.Happy, you, new PoolSituation { Phase = PoolPhase.Match, Winner = it });
        Is("you win", DroneMood.Sad, you, new PoolSituation { Phase = PoolPhase.Match, Winner = you });
        Is("nobody wins", DroneMood.Calm, you, new PoolSituation { Phase = PoolPhase.Match });
        Check("pool drone: happy and sad when one would be", wrong == "", wrong);
    }

    /// <summary>You break: it is there already. And after the match it begins the next one where it is.</summary>
    private static void Begins()
    {
        PoolRules rules = PoolRules.Usual(PoolGame.EightBall);
        TablePlan table = TablePlan.Of(rules.Table);
        // Where it would begin otherwise, there you stand.
        var room = new RobotRoom { HasEyes = true, Eyes = new V3(table.OuterLength / 2 + 0.7, table.OuterWidth / 2 + 0.7, 0.75), Ball = new V3(0.6, 0, table.Radius) };
        var match = new PoolMatch(1, Side.A, Side.None, rules, Side.A, 5, null);
        var seat = new RobotSeat(PoolLevel.Normal, Side.B, rules.Table, 6);
        double shown = 50, fastest = 0, nearest = 99;
        V3 last = default;
        for (int i = 0; i < 400; i++, shown += Picture)
        {
            seat.See(room);
            seat.Step(match, shown, false);
            seat.Cue(shown, match.Layout, out CueView view);
            nearest = Math.Min(nearest, new V3(view.Grip.x - room.Eyes.x, view.Grip.y - room.Eyes.y, 0).Len);
            fastest = i > 0 ? Math.Max(fastest, (view.Grip - last).Len / Picture) : 0;
            last = view.Grip;
        }
        Check("pool drone: you break, and it stands there from the first picture on", nearest > 0.9 && fastest < 0.1, $"{nearest:0.00} m from you, {fastest:0.00} m/s");

        // Its own break, and in the middle of it you begin anew.
        match = new PoolMatch(2, Side.A, Side.None, rules, Side.B, 5, null);
        seat = new RobotSeat(PoolLevel.Normal, Side.B, rules.Table, 6);
        CueView was = default;
        for (double till = shown + 4.2; shown < till; shown += Picture)
        {
            seat.See(room);
            seat.Step(match, shown, false);
            while (!(match.Work(100) & seat.Work(100)))
            {
            }
            seat.Cue(shown, match.Layout, out was);
        }
        bool isAtWork = seat.IsAtBall;
        match = new PoolMatch(3, Side.A, Side.None, rules, Side.A, 5, null);
        seat = new RobotSeat(PoolLevel.Hard, Side.B, rules.Table, 8, seat);
        double jump = 0;
        for (int i = 0; i < 300; i++, shown += Picture)
        {
            seat.See(room);
            seat.Step(match, shown, false);
            seat.Cue(shown, match.Layout, out CueView view);
            jump = Math.Max(jump, Math.Max((view.Grip - was.Grip).Len, (view.Tip - was.Tip).Len) / Picture);
            was = view;
        }
        Check("pool drone: the next match begins where the last one has left it", isAtWork && jump < 9 && seat.Jumps == 0, $"{jump:0.0} m/s");
    }

    /// <summary>It pots so softly that everything lies still before its cue is up again, and it is its turn once more.</summary>
    private static void Soft()
    {
        double fastest = 0, soonest = 99;
        int evenings = 0;
        for (int seed = 14; soonest >= 2 && seed < 60; seed++, evenings++) // It comes once in ten evenings or so.
        {
            Soft(seed, ref fastest, ref soonest);
        }
        Check("pool drone: its next turn begins while it still lifts its cue, and that goes on softly", soonest < 2 && fastest < 8,
            $"{soonest:0.0} s after its strike, {fastest:0.0} m/s, {evenings} evenings");
    }

    private static void Soft(int seed, ref double fastest, ref double soonest)
    {
        PoolRules rules = PoolRules.Usual(PoolGame.Blackball);
        var match = new PoolMatch(1, Side.A, Side.None, rules, Side.B, 4, null);
        RobotSeat it = new(PoolLevel.Hard, Side.B, rules.Table, seed), you = new(PoolLevel.Hard, Side.A, rules.Table, 11);
        bool wasTurn = false;
        V3 tip = default;
        for (double shown = 0; shown < 60; shown += Picture)
        {
            it.Step(match, shown, false);
            you.Step(match, shown, false);
            for (int i = 0; i < 40 && !(match.Work(100) & it.Work(100) & you.Work(100)); i++)
            {
            }
            match.Step(shown);
            while (match.TryNews(out _))
            {
            }
            it.Cue(shown, match.Layout, out CueView view);
            you.Cue(shown, match.Layout, out _);
            double since = shown - it.StruckAt;
            fastest = shown > 0.1 && Math.Abs(since) > 0.4 ? Math.Max(fastest, (view.Tip - tip).Len / Picture) : fastest;
            tip = view.Tip;
            bool isTurn = match.Moment == PoolMoment.Rest && match.Now.Turn == Side.B;
            soonest = isTurn && !wasTurn ? Math.Min(soonest, since) : soonest;
            wasTurn = isTurn;
        }
    }

    /// <summary>
    /// It breaks. Seen from the first picture on it has to walk there. When no picture shows it, as in the tests of two players,
    /// where it stands in for a person, it is there already and strikes before the line counts as dead.
    /// </summary>
    private static void Unseen()
    {
        PoolRules rules = PoolRules.Usual(PoolGame.EightBall);
        double latest = 0, fastest = 0;
        for (int seed = 0; seed < 8; seed++)
        {
            foreach (bool isSeen in new[] { true, false })
            {
                var match = new PoolMatch(1, Side.A, Side.None, rules, Side.B, seed, null);
                var seat = new RobotSeat(PoolLevel.Hard, Side.B, rules.Table, seed);
                double shown = 0;
                V3 end = default;
                for (; shown < 20 && double.IsInfinity(seat.StruckAt); shown += Picture)
                {
                    seat.Step(match, shown, false);
                    while (!(match.Work(100) & seat.Work(100)))
                    {
                    }
                    if (isSeen && double.IsInfinity(seat.StruckAt) && !seat.WillStrike(0.7, shown, out _, out _)) // Its last swing is as quick as the shot.
                    {
                        seat.Cue(shown, match.Layout, out CueView view);
                        fastest = shown > 0 ? Math.Max(fastest, (view.Grip - end).Len / Picture) : fastest;
                        end = view.Grip;
                    }
                }
                latest = isSeen ? latest : Math.Max(latest, shown);
            }
        }
        Check("pool drone: unseen it doesn't have to walk to its first shot, and seen it never jumps there", latest < 5.6 && fastest is > 0.1 and < 4,
            $"unseen at most {latest:0.0} s, seen {fastest:0.0} m/s");
    }

    /// <summary>Four minutes of a real match, with another computer in your place.</summary>
    private static void Match(PoolGame game)
    {
        PoolRules rules = PoolRules.Usual(game);
        var match = new PoolMatch(1, Side.A, Side.None, rules, Side.B, 5, null);
        TablePlan table = TablePlan.Of(rules.Table);
        RobotSeat it = new(PoolLevel.Normal, Side.B, rules.Table, 6), you = new(PoolLevel.Easy, Side.A, rules.Table, 7);
        var face = new RobotFace();
        var drone = new PoolDrone();
        double moodSince = 0, longest = 0;
        int shots = 0, happy = 0, sad = 0, wrongLooks = 0;
        bool wasShot = false, isOver = false;
        double bodyGoes = 0, cueGoes = 0;
        string where = "";
        V3 body = default, end = default;
        DroneMood before = DroneMood.Calm;
        for (double shown = 0; shown < 240 && !isOver; shown += Picture)
        {
            it.Step(match, shown, false);
            you.Step(match, shown, false);
            for (int i = 0; i < 40 && !(match.Work(100) & it.Work(100) & you.Work(100)); i++)
            {
            }
            match.Step(shown);
            while (match.TryNews(out _))
            {
            }
            var ball = new V3(match.Layout.XOf(0), match.Layout.YOf(0), table.Radius);
            var room = new RobotRoom { HasEyes = true, Eyes = new V3(-table.OuterLength / 2 - 0.55, 0, 0.75), Ball = ball };
            it.See(room);
            face.Step(match, Side.B, it.IsAsking, shown);
            it.Cue(shown, match.Layout, out CueView view);
            drone.Step(table, view, room, 0, 0, face.LooksAtYou ? room.Eyes : ball, (float)Picture);
            V3 bodyNow = PoolAxes.ToTable(drone.Task.Hover), endNow = V3.Add(view.Tip, view.Way, -drone.Length);
            if (shown > 0.1)
            {
                double now = Math.Max((bodyNow - body).Len, (endNow - end).Len) / Picture;
                where = now > Math.Max(bodyGoes, cueGoes) ? $"{shown - it.StruckAt:0.00} s after its last strike" : where;
                (bodyGoes, cueGoes) = (Math.Max(bodyGoes, (bodyNow - body).Len / Picture), Math.Max(cueGoes, (endNow - end).Len / Picture));
            }
            (body, end) = (bodyNow, endNow);
            you.Cue(shown, match.Layout, out _);
            bool isShot = match.Moment == PoolMoment.Shot;
            shots += isShot && !wasShot ? 1 : 0;
            wasShot = isShot;
            isOver = match.Now.Phase is PoolPhase.Over or PoolPhase.Match;
            bool isYours = match.Moment == PoolMoment.Rest && match.Now.Turn == Side.A;
            wrongLooks += isShot && face.LooksAtYou || isYours && !face.LooksAtYou ? 1 : 0;
            if (face.Mood != before)
            {
                longest = before != DroneMood.Calm ? Math.Max(longest, shown - moodSince) : longest;
                happy += face.Mood == DroneMood.Happy ? 1 : 0;
                sad += face.Mood == DroneMood.Sad ? 1 : 0;
                (before, moodSince) = (face.Mood, shown);
            }
        }
        Check($"pool drone: {game}, a match: now and then happy or sad, soon calm again", shots > 8 && happy > 1 && happy + sad > 3 && longest < 6.1, $"{shots} shots, {happy} times happy, {sad} sad, {longest:0.0} s");
        Check($"pool drone: {game}, a match: it goes on from one shot to the next without a jump", bodyGoes < 8 && cueGoes < 7, $"its body {bodyGoes:0.0} m/s, the end of its cue {cueGoes:0.0} m/s, {where}");
        Check($"pool drone: {game}, a match: at you while you play, at the ball while it rolls", wrongLooks == 0, $"{wrongLooks} pictures");
    }
}
