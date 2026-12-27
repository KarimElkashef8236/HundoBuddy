using System;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// The computer's body at the pool table, from nothing but its cue: beside the cue while it carries that upright, over the
/// end of it while it plays. It keeps out of the lamp, the table, the walls and you, and still holds the cue. It moves as
/// the end of the cue does, and only the way from there to its body is soft, so it is never late. DroneFlight does the
/// rest: how it bends its arm, leans and looks. Pure.
/// </summary>
internal sealed class PoolDrone
{
    // Metres. Over the end of the cue and behind it: as DroneFlight has it for a cue, and when it carries one.
    private const double OverButt = 0.32, BehindButt = 0.08, OverCarried = 0.42;

    /// <summary>The body and a little air, and the farthest from the end of the cue at which the arm still bends.</summary>
    internal const double Body = 0.20, Arm = 0.46;

    // From the cue, and from your eyes, seen from above.
    private const double FromCue = 0.21, FromYou = 0.62;

    // Where a hand can be, from the middle: up to the walls of the hall, and of the ship. There the launcher, as high as a
    // man, stands in the middle of one side. And how low the lamp hangs over the cloth.
    private const double HallX = 3.60, HallY = 2.66, AboardX = 3.02, AboardY = 3.10, Launcher = 1.50, LauncherHalf = 0.95, LampLow = 1.05;

    /// <summary>The shortest cue, and how far behind the ball a stroke goes at most.</summary>
    internal const double ShortestCue = 0.80, Swing = 0.38;

    private static float _turns = 5f, _gives = 12f, _rounds = 6f, _slides = 5f, _slips = 5f;

    private V3 _off, _offSpeed; // From the end of the cue to the body.
    private double _facing, _facingSpeed;
    private double _swing, _slip; // How far the cue is out of its place by a stroke, and what is left of that when it is lifted.
    private bool _isThere, _isPlanted;

    /// <summary>For HallDrone.Show.</summary>
    public DroneTask Task { get; private set; }

    public V3 Where;
    public void Restart() => _isThere = false;

    /// <summary>
    /// How long its cue is now. Where a wall is near behind the ball it takes a shorter one, as they lie ready in every
    /// small pool room. Only it can do that on its way to the table.
    /// </summary>
    public double Length { get; private set; }

    /// <summary>One picture.</summary>
    /// <param name="lampX">Half of the lamp. 0: there is none.</param>
    public void Step(TablePlan table, in CueView view, in RobotRoom room, double lampX, double lampY, V3 looksAt, float seconds)
    {
        V3 tip = view.Tip, way = view.Way;
        double upright = PoolLookSums.Eased((way.z - 0.35) / 0.5);
        bool isLost = !_isThere || !(seconds >= 0f && seconds < 0.5f);
        double swing = (1 - upright) * Swung(view, isLost, seconds);
        V3 ball = V3.Add(tip, way, swing);
        double free = Behind(ball, way, room.Aboard, lampX, lampY), fits = Math.Max(ShortestCue, Math.Min(table.CueLength, free - Swing));
        double wanted = table.CueLength + (fits - table.CueLength) * (1 - upright);
        Length = isLost ? wanted : Length + (wanted - Length) * (1 - Math.Exp(-_slides * seconds));
        // The hand slips up a cue whose end is in the wall all the same.
        double held = Math.Min(Length, Math.Max(0.4 * Length, free));
        V3 end = V3.Add(tip, way, -held), rest = V3.Add(ball, way, -held), over = V3.Add(rest, way, -BehindButt);
        over.z += OverButt;
        RobotWalk.Body(0.5 * table.OuterLength, 0.5 * table.OuterWidth, room.Aboard, rest.x, rest.y, out double besideX, out double besideY);
        // The cue begins to lean over to its side: then it goes to the other one, before the cue comes there.
        double level = way.x * way.x + way.y * way.y, there = (besideX - rest.x) * way.x + (besideY - rest.y) * way.y;
        double other = there > 0 ? 2 * there / Math.Max(1e-6, level) * PoolLookSums.Eased((Math.Sqrt(level) - 0.05) / 0.3) : 0;
        V3 hover = V3.Add(over, new V3(besideX - other * way.x, besideY - other * way.y, rest.z + OverCarried) - over, upright);
        Clear(table, ref hover, rest, way, room, lampX, lampY);
        Give(hover - rest, way, isLost ? 0 : seconds, isLost);
        hover = rest + _off;
        OutOfCue(ref hover, rest, way, FromCue);
        double inX = hover.x, inY = hover.y;
        Walls(room.Aboard, ref inX, ref inY);
        (hover.x, hover.y) = (inX, inY);
        OutOfCue(ref hover, rest, way, 0.85 * FromCue); // Rather a little nearer to the wall than to that.
        double outX = Math.Max(0, Math.Abs(hover.x) - table.OuterLength / 2), outY = Math.Max(0, Math.Abs(hover.y) - table.OuterWidth / 2);
        double lift = Math.Min(table.RailTop + Body - hover.z, 3 * (Body - Math.Sqrt(outX * outX + outY * outY)));
        hover.z += Math.Max(0, lift);
        Where = hover;
        _off = hover - rest; // So it goes round the cue when it has to be on its other side.

        Vector3 hand = PoolAxes.ToUnity(end), along = PoolAxes.ToUnity(way);
        Face(looksAt - hover, way, upright, seconds, isLost);
        var size = new Vector3((float)table.OuterLength / 2, (float)table.RailTop, (float)table.OuterWidth / 2);
        Task = DroneTask.Cue(hand, along, hand, PoolAxes.ToUnity(looksAt), size)
            .Told(PoolAxes.ToUnity(hover), new Vector3((float)Math.Cos(_facing), 0f, (float)Math.Sin(_facing)));
        _isThere = true;
    }

    /// <summary>
    /// How far its tip is behind the ball by the strokes: the body doesn't go along with them. When the cue is lifted after a
    /// strike that is still up to 20 cm beyond the ball, and the body gets there softly.
    /// </summary>
    private double Swung(in CueView view, bool isNew, double seconds)
    {
        bool isPlanted = view.State == CueState.Planted;
        double swing = isPlanted ? view.Behind : 0;
        _slip = isNew ? 0 : (isPlanted != _isPlanted ? _swing - swing : _slip) * Math.Exp(-_slips * seconds);
        _isPlanted = isPlanted;
        return _swing = swing + _slip;
    }

    /// <summary>How long a cue can be from its tip back to the wall, to the launcher or up to the lamp.</summary>
    /// <param name="aboard">As RobotRoom.Aboard.</param>
    internal static double Behind(V3 tip, V3 way, double aboard, double lampX, double lampY)
    {
        double backX = -way.x, backY = -way.y, free = 99, front = RobotWalk.Between(AboardY, Launcher, aboard);
        free = Math.Min(free, To(tip.x, backX, RobotWalk.Between(HallX, AboardX, aboard)));
        free = Math.Min(free, To(tip.y, backY, RobotWalk.Between(HallY, AboardY, aboard)));
        if (backY > 1e-6 && tip.y < front) // In the hall that is far behind the wall.
        {
            double there = (front - tip.y) / backY;
            // At its corner it is a slope, or the cue would be of two lengths there from one picture to the next.
            free = Math.Min(free, there + 4 * Math.Max(0, Math.Abs(tip.x + backX * there) - LauncherHalf));
        }
        if (lampX > 0 && way.z < -0.1)
        {
            double under = Math.Max(0, (LampLow - 0.03 - tip.z) / -way.z);
            V3 there = V3.Add(tip, way, -under);
            // Beside it on a slope as well.
            double beside = Math.Max(0, Math.Max(Math.Abs(there.x) - lampX - 0.03, Math.Abs(there.y) - lampY - 0.03));
            free = Math.Min(free, under + 4 * beside);
        }
        return Math.Max(0, free);
    }

    private static double To(double at, double way, double wall) => way > 1e-6 ? (wall - at) / way : way < -1e-6 ? (wall + at) / -way : 99;

    /// <summary>To this side of the cue's end, as fast as it can be without swinging past it.</summary>
    private void Give(V3 wanted, V3 way, double seconds, bool isNew)
    {
        if (isNew)
        {
            (_off, _offSpeed) = (wanted, default);
            return;
        }
        // To the other side of the cue it goes round that, not through it.
        double turned = V3.Dot(_off, wanted) - V3.Dot(_off, way) * V3.Dot(wanted, way);
        if (turned < 0)
        {
            V3 round = V3.Cross(way, _off);
            _off = V3.Add(_off, round, (V3.Dot(round, wanted) < 0 ? -1 : 1) * _rounds * seconds);
        }
        V3 off = _off - wanted, step = (_offSpeed + off * _gives) * seconds;
        double left = Math.Exp(-_gives * seconds);
        _off = wanted + (off + step) * left;
        _offSpeed = (_offSpeed - step * _gives) * left;
    }

    // To what it looks at while it waits, and along its cue while it plays: then only its eyes and a turn of the body follow the ball.
    private void Face(V3 look, V3 way, double upright, float seconds, bool isNew)
    {
        double wanted = Math.Atan2(look.y, look.x);
        if (upright < 1 && way.x * way.x + way.y * way.y > 1e-4)
        {
            double along = Math.Atan2(way.y, way.x);
            wanted = along + Around(wanted - along) * upright;
        }
        if (isNew)
        {
            _facing = wanted;
            _facingSpeed = 0;
            return;
        }
        double off = Around(_facing - wanted), step = (_facingSpeed + _turns * off) * seconds, left = Math.Exp(-_turns * seconds);
        _facing = wanted + (off + step) * left;
        _facingSpeed = (_facingSpeed - _turns * step) * left;
    }

    private static double Around(double angle) => Math.Atan2(Math.Sin(angle), Math.Cos(angle));

    // ---------- Out of everybody's way ----------

    private static void Clear(TablePlan table, ref V3 at, V3 end, V3 way, in RobotRoom room, double lampX, double lampY)
    {
        for (int i = 0; i < 6; i++)
        {
            V3 before = at;
            OutOfLamp(ref at, lampX, lampY);
            if (room.HasEyes)
            {
                // You are a post as high as you stand.
                double x = at.x - room.Eyes.x, y = at.y - room.Eyes.y, far = Math.Sqrt(x * x + y * y);
                if (far < FromYou && at.z < room.Eyes.z + 0.35)
                {
                    (x, y) = far > 1e-6 ? (x / far, y / far) : (way.x, way.y);
                    at.x += x * (FromYou - far);
                    at.y += y * (FromYou - far);
                }
            }
            OutOfCue(ref at, end, way, FromCue);
            double inX = at.x, inY = at.y;
            Walls(room.Aboard, ref inX, ref inY);
            (at.x, at.y) = (inX, inY);
            double least = Math.Abs(at.x) < table.OuterLength / 2 + Body && Math.Abs(at.y) < table.OuterWidth / 2 + Body ? table.RailTop + Body : 0.30 - table.BedHeight;
            at.z = Math.Max(at.z, least);
            V3 arm = at - end;
            at = arm.Len > Arm ? V3.Add(end, arm, Arm / arm.Len) : at;
            if ((at - before).Len < 1e-4)
            {
                return;
            }
        }
    }

    /// <summary>The way out that is the shortest: below it, or to one of its sides.</summary>
    private static void OutOfLamp(ref V3 at, double halfX, double halfY)
    {
        double inX = halfX + Body - Math.Abs(at.x), inY = halfY + Body - Math.Abs(at.y), inZ = at.z - (LampLow - Body);
        if (halfX <= 0 || inX <= 0 || inY <= 0 || inZ <= 0)
        {
            return;
        }
        if (inZ <= inX && inZ <= inY)
        {
            at.z -= inZ;
        }
        else if (inY <= inX)
        {
            at.y += at.y < 0 ? -inY : inY;
        }
        else
        {
            at.x += at.x < 0 ? -inX : inX;
        }
    }

    private static void OutOfCue(ref V3 at, V3 end, V3 way, double least)
    {
        V3 from = at - end;
        double along = from.x * way.x + from.y * way.y + from.z * way.z;
        if (along <= 0)
        {
            return;
        }
        V3 beside = V3.Add(from, way, -along);
        double far = beside.Len;
        if (far < least && far > 1e-6)
        {
            at = V3.Add(at, beside, (least - far) / far);
        }
    }

    // Lower than the walls themselves: this one is as big as its body.
    private static void Walls(double aboard, ref double x, ref double y)
    {
        double wallX = RobotWalk.Between(HallX, AboardX, aboard) - Body, wallY = RobotWalk.Between(HallY, AboardY, aboard) - Body;
        x = Math.Max(-wallX, Math.Min(wallX, x));
        y = Math.Max(-wallY, Math.Min(wallY, y));
        double front = Launcher - Body + 0.3 * Math.Max(0, Math.Abs(x) - LauncherHalf - 0.15);
        y = Math.Min(y, RobotWalk.Between(Math.Max(front, wallY), front, aboard));
    }
}
