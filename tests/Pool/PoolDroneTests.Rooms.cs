using System;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;
using Random = System.Random;

namespace HundoBuddyTests.Pool;

/// <summary>The drone and somebody who is in its way, and the drone in a room that becomes another one.</summary>
internal static partial class PoolDroneTests
{
    private const int Visits = 40, Looks = 60; // Of the computer to the table, and of you at the board, for each size and each room.

    private static void Rooms()
    {
        foreach (TableSize size in new[] { TableSize.Pool8, TableSize.English7, TableSize.Snooker12 })
        {
            Still(size, false);
            Still(size, true);
            Calm(size, false);
            Calm(size, true);
            Boards(size, false);
            Boards(size, true);
            Chased(size, size == TableSize.Pool8);
            Changed(size, true);
            Changed(size, false);
        }
    }

    private static PoolGame GameOn(TableSize size) => size switch
    {
        TableSize.Snooker9 or TableSize.Snooker12 => PoolGame.Snooker,
        TableSize.English7 => PoolGame.Blackball,
        TableSize.Pool9 => PoolGame.NineBall,
        _ => PoolGame.EightBall,
    };

    /// <summary>One turn of the computer with its drone, in small pieces, and what one would see of it.</summary>
    private sealed class Turn
    {
        public readonly TablePlan Table;
        public readonly PoolRobotTable At;
        public readonly PoolRobot Robot;
        public readonly PoolDrone Drone = new();
        public RobotRoom Room;
        public CueView View;
        public V3 Body, End;
        public double Strikes, Gone, Clock = 5; // Of the shot, and of everything.
        public double LampX, LampY;
        private readonly DroneFlight _flight = new();

        public Turn(TableSize size, int seed)
        {
            Table = TablePlan.Of(size);
            At = PoolDroneTests.Table(GameOn(size), seed, size);
            At.Scatter();
            Robot = At.Player;
            Robot.Enter(Table, null);
            Room.Ball = new V3(At.Layout.XOf(0), At.Layout.YOf(0), Table.Radius);
        }

        /// <summary>One picture.</summary>
        public void Step(bool isShot)
        {
            Clock += Picture;
            Robot.See(Room);
            int jumps = Robot.Jumps;
            if (isShot)
            {
                Robot.Pose(Gone, Table, At.Layout, out View, out Strikes);
                Gone += Picture;
            }
            else
            {
                Robot.Wait(Clock, Table, out View);
            }
            if (Robot.Jumps != jumps)
            {
                Drone.Restart();
                _flight.Restart();
            }
            Drone.Step(Table, View, Room, LampX, LampY, Room.Ball, (float)Picture);
            _flight.Step((float)Picture, Drone.Task);
            Body = PoolAxes.ToTable(_flight.Place);
            End = V3.Add(View.Tip, View.Way, -Drone.Length);
        }

        /// <summary>It waits, and then it knows its shot. False: it has chosen something instead.</summary>
        public bool Think(double waits, double thinks)
        {
            for (double gone = 0; gone < waits; gone += Picture)
            {
                Step(false);
            }
            At.Think();
            Robot.Start(At.Judge, At.Layout);
            for (double gone = 0; gone < thinks; gone += Picture)
            {
                Step(false);
            }
            Robot.Hurry();
            return Robot.Plan.Choice == PoolChoice.None;
        }

        /// <summary>From your middle to its body and to its cue, as far as that isn't over your head.</summary>
        public double ToYou()
        {
            double least = Beside(Body);
            for (double along = 0; along <= Drone.Length; along += 0.05)
            {
                V3 piece = V3.Add(View.Tip, View.Way, -along);
                least = piece.z < Room.Eyes.z + 0.1 ? Math.Min(least, Beside(piece)) : least;
            }
            return least;
        }

        private double Beside(V3 at) => Math.Sqrt(Square(at.x - Room.Eyes.x) + Square(at.y - Room.Eyes.y));
    }

    /// <summary>
    /// You stand close to the table and stay there. It never waits for you in silence, and never goes through you. Where it
    /// has to play from where you stand it has asked before, and then doesn't wait for a second time.
    /// </summary>
    private static void Still(TableSize size, bool isAboard)
    {
        var chance = new Random(5 + (int)size);
        int shots = 0, asked = 0;
        double longest = 0, nearest = 9;
        string where = "";
        for (int visit = 0; visit < Visits; visit++)
        {
            var turn = new Turn(size, 900 + visit);
            (turn.LampX, turn.LampY) = Lamp(size, isAboard);
            var walk = new RobotWalk();
            walk.Round(turn.Table);
            walk.On(chance.NextDouble() * 20, 0.3 + 0.3 * chance.NextDouble(), out double x, out double y);
            turn.Room.Aboard = isAboard ? 1 : 0;
            RobotWalk.Inside(turn.Room.Aboard, ref x, ref y);
            (turn.Room.HasEyes, turn.Room.Eyes) = (true, new V3(x, y, 0.75));
            if (!turn.Think(4, 1))
            {
                continue;
            }
            shots++;
            bool isAsked = turn.Robot.IsInWay;
            asked += isAsked ? 1 : 0;
            if (isAsked)
            {
                turn.Robot.Crowd();
            }
            double first = 0;
            do
            {
                turn.Step(true);
                first = first == 0 ? turn.Strikes : first;
                double near = isAsked ? 9 : turn.ToYou();
                (nearest, where) = near < nearest ? (near, $"visit {visit}, {turn.Gone:0.0} s, you at {x:0.00} {y:0.00}") : (nearest, where);
            }
            while (turn.Gone < turn.Strikes + turn.Robot.Leaves);
            longest = Math.Max(longest, turn.Strikes - first);
        }
        string name = $"pool drone: {size} {(isAboard ? "in the ship" : "in the hall")}, you stand still close to the table";
        Check($"{name}, it goes round you", nearest > 0.28, $"{shots} shots, {nearest:0.00} m from your middle, {where}");
        Check($"{name}, it never waits without a word", longest < 0.3 && asked > 0 && asked < 0.15 * shots, $"{longest:0.0} s, and {asked} times it asks");
    }

    /// <summary>It lowers its cue and lifts it again. The body has to go along with the end of that, and doesn't whip.</summary>
    private static void Calm(TableSize size, bool isAboard)
    {
        double before = 0, after = 0;
        int shots = 0;
        for (int visit = 0; visit < Visits; visit++)
        {
            var turn = new Turn(size, 900 + visit);
            (turn.LampX, turn.LampY) = Lamp(size, isAboard);
            turn.Room.Aboard = isAboard ? 1 : 0;
            (turn.Room.HasEyes, turn.Room.Eyes) = (true, new V3(-turn.Table.OuterLength / 2 - 0.6, 0, 0.75));
            if (!turn.Think(3, 1) || turn.Robot.IsInWay)
            {
                continue;
            }
            shots++;
            V3 body = turn.Body;
            do
            {
                turn.Step(true);
                double goes = (turn.Body - body).Len / Picture;
                body = turn.Body;
                (before, after) = turn.Gone < turn.Strikes ? (Math.Max(before, goes), after) : (before, Math.Max(after, goes));
            }
            while (turn.Gone < turn.Strikes + turn.Robot.Leaves);
        }
        // In the ship the longest table leaves it hardly any room beside the launcher, and there it has to get round its cue.
        bool isTight = isAboard && size == TableSize.Snooker12;
        Check($"pool drone: {size} {(isAboard ? "in the ship" : "in the hall")}, it lowers and lifts its cue calmly", shots > 20 && before < (isTight ? 10 : 7) && after < (isTight ? 10 : 4.5),
            $"{shots} shots, {before:0.0} m/s before the strike, {after:0.0} after it");
    }

    /// <summary>You go somewhere else and look at the score. Its cue may be in front of that for a moment, but it doesn't stay there.</summary>
    private static void Boards(TableSize size, bool isAboard)
    {
        var chance = new Random(9 + (int)size);
        int begins = 0, stays = 0;
        double fastest = 0;
        for (int visit = 0; visit < Looks; visit++)
        {
            var turn = new Turn(size, 3900 + visit);
            var walk = new RobotWalk();
            walk.Round(turn.Table);
            turn.Room.Aboard = isAboard ? 1 : 0;
            double hidden = 0;
            bool wasThere = false;
            V3 grip = default;
            for (double gone = 0; gone < 9; gone += Picture)
            {
                if (gone == 0 || gone >= 1 && !wasThere)
                {
                    walk.On(chance.NextDouble() * 20, 0.4 + 0.5 * chance.NextDouble(), out double x, out double y);
                    RobotWalk.Inside(turn.Room.Aboard, ref x, ref y);
                    (turn.Room.HasEyes, turn.Room.Eyes, turn.Room.HasBoard) = (true, new V3(x, y, 0.75), true);
                    turn.Room.Board = PoolBoardLayout.Place(turn.Table, x < 0 ? 0 : 1, isAboard, out _);
                    (hidden, wasThere) = (0, gone > 0);
                }
                turn.Step(false);
                V3 board = turn.Room.Board - turn.Room.Eyes, cue = turn.View.Grip - turn.Room.Eyes;
                double far = Math.Sqrt(Square(board.x) + Square(board.y)), share = (cue.x * board.x + cue.y * board.y) / (far * far);
                double beside = Math.Abs(cue.x * board.y - cue.y * board.x) / far;
                bool isHidden = share is > 0 and < 1 && beside < 0.6 * share;
                begins += isHidden && wasThere && hidden <= 0.5 && hidden + Picture > 0.5 ? 1 : 0;
                hidden = isHidden ? hidden + Picture : 0;
                fastest = gone > 1 ? Math.Max(fastest, (turn.View.Grip - grip).Len / Picture) : fastest;
                grip = turn.View.Grip;
            }
            stays += hidden > 4 ? 1 : 0;
        }
        Check($"pool drone: {size} {(isAboard ? "in the ship" : "in the hall")}, its cue doesn't stay in front of the score board", begins > 0 && stays == 0 && fastest < 5,
            $"for a moment {begins} times of {Looks}, and for more than 4 s {stays} times, {fastest:0.0} m/s");
    }

    /// <summary>You step into its way again and again. It says so, and at last it vanishes softly and is at the place of its shot.</summary>
    private static void Chased(TableSize size, bool isAboard)
    {
        int shots = 0, silent = 0, jumps = 0, hard = 0;
        double longest = 0, nearest = 9, fastest = 0;
        for (int visit = 0; visit < Visits / 2; visit++)
        {
            var turn = new Turn(size, 1900 + visit);
            turn.Room.Aboard = isAboard ? 1 : 0;
            (turn.Room.HasEyes, turn.Room.Eyes) = (true, new V3(-turn.Table.OuterLength / 2 - 0.6, 0, 0.75));
            if (!turn.Think(2, 0.2) || turn.Robot.IsInWay)
            {
                continue;
            }
            shots++;
            double first = 0;
            bool hasSaid = false;
            int start = turn.Robot.Jumps;
            V3 before = default, bodyBefore = default, way = default;
            do
            {
                // Right in front of it, wherever it goes. Nobody is that fast, but then he would be the worst of all.
                V3 goes = new(turn.View.Grip.x - before.x, turn.View.Grip.y - before.y, 0);
                bool isOnWay = first > 0 && turn.View.Way.z > 0.99 && !(turn.View.Solid < 1) && turn.Robot.Jumps == start;
                way = isOnWay && goes.Len > 0.3 * Picture ? goes * (1 / goes.Len) : way;
                turn.Room.Eyes = isOnWay && way.Len > 0 ? new V3(before.x + 0.75 * way.x, before.y + 0.75 * way.y, 0.75) : turn.Room.Eyes;
                before = turn.View.Grip;
                int had = turn.Robot.Jumps;
                turn.Step(true);
                first = first == 0 ? turn.Strikes : first;
                hasSaid |= turn.Robot.IsHeld;
                if (turn.Robot.Jumps != had)
                {
                    jumps++;
                    hard += turn.View.Solid > 0.05 ? 1 : 0;
                }
                else if (bodyBefore.Len > 0)
                {
                    fastest = Math.Max(fastest, (turn.Body - bodyBefore).Len / Picture);
                }
                bodyBefore = turn.Body;
                nearest = isOnWay && turn.Robot.Jumps == start ? Math.Min(nearest, turn.ToYou()) : nearest;
            }
            while (turn.Gone < turn.Strikes);
            longest = Math.Max(longest, turn.Strikes - first);
            silent += turn.Strikes - first > 1.5 && !hasSaid ? 1 : 0;
        }
        string name = $"pool drone: {size} {(isAboard ? "in the ship" : "in the hall")}, you always step into its way";
        Check($"{name}, it says so and gets there all the same", shots > 10 && silent == 0 && longest is > 1 and < 9 && jumps > 0,
            $"{shots} shots, at most {longest:0.0} s longer, {jumps} times it vanishes");
        Check($"{name}, it never jumps while one sees it, nor goes through you", hard == 0 && fastest < 8 && nearest > 0.3, $"{fastest:0.0} m/s, {nearest:0.00} m from you");
    }

    /// <summary>The surroundings are changed at any moment, while it waits, walks, aims or carries its cue away.</summary>
    private static void Changed(TableSize size, bool isToShip)
    {
        var chance = new Random(3 + (int)size);
        double fastest = 0, wall = 9;
        string where = "";
        for (int visit = 0; visit < Visits; visit++)
        {
            var turn = new Turn(size, 2900 + visit);
            var shift = new RoomShift();
            bool isAboard = !isToShip;
            turn.Room.Aboard = shift.Step(isAboard, -1);
            (turn.Room.HasEyes, turn.Room.Eyes) = (true, new V3(-turn.Table.OuterLength / 2 - 0.6, 0, 0.75));
            (turn.LampX, turn.LampY) = Lamp(size, isAboard);
            double at = visit % 4 == 0 ? 2 + chance.NextDouble() : 4 + 7 * chance.NextDouble(), since = -9;
            V3 body = default, end = default, tip = default;
            bool isShot = false;
            for (double clock = 0; !isShot || turn.Gone < turn.Strikes + turn.Robot.Leaves; clock += Picture)
            {
                if (clock > at && isAboard != isToShip)
                {
                    isAboard = isToShip;
                    (turn.LampX, turn.LampY) = Lamp(size, isAboard);
                    since = clock;
                }
                turn.Room.Aboard = shift.Step(isAboard, Picture);
                if (clock > 4 && !isShot)
                {
                    turn.At.Think();
                    turn.Robot.Start(turn.At.Judge, turn.At.Layout);
                    turn.Robot.Hurry();
                    if (turn.Robot.Plan.Choice != PoolChoice.None)
                    {
                        break;
                    }
                    isShot = true;
                }
                turn.Step(isShot);
                double goes = Math.Max((turn.Body - body).Len, Math.Max((turn.End - end).Len, (turn.View.Tip - tip).Len)) / Picture;
                (body, end, tip) = (turn.Body, turn.End, turn.View.Tip);
                if (clock > 1 && goes > fastest)
                {
                    fastest = goes;
                    where = $"visit {visit}, {clock - since:0.00} s after the change, {(isShot ? $"{turn.Gone - turn.Strikes:0.0} s from the strike" : "waiting")}";
                }
                wall = clock - since > 1 && since > 0 ? Math.Min(wall, Wall(turn.Body, isAboard) - 0.171) : wall;
            }
        }
        string name = $"pool drone: {size}, {(isToShip ? "the hall becomes the ship" : "the ship becomes the hall")}";
        Check($"{name}, and it doesn't jump", fastest < 9.5, $"{fastest:0.0} m/s, {where}");
        Check($"{name}, and then it keeps out of the new walls", wall > -0.015, $"{wall * 1000:0} mm");
    }
}
