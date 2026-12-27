using System;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>What the drone's eyes say.</summary>
internal enum DroneMood : byte { Calm, Happy, Sad }

/// <summary>What the drone is told in each picture. Everything in the axes of the table that it plays at. See Bat and Cue.</summary>
internal struct DroneTask
{
    /// <summary>The end of what it holds, the way from there to the other end, and out of the bat's red side. A cue has no side.</summary>
    public Vector3 End, Along, Face;

    /// <summary>
    /// The first two, but as they will be DroneFlight.Ahead seconds later. The body goes by these, so it can begin early and
    /// move softly, and the arm does the rest.
    /// </summary>
    public Vector3 EndSoon, AlongSoon;

    /// <summary>Away from the table, one metre long: there it keeps clear of a game with a bat. Zero: it holds a cue and hovers over its end.</summary>
    public Vector3 Back;

    /// <summary>What it looks at: the ball, or somebody's eyes.</summary>
    public Vector3 LooksAt;

    /// <summary>With a cue somebody may say himself where the body hovers, and which level way it more or less faces. See Told.</summary>
    public Vector3 Hover, Faces;
    public bool IsTold;

    /// <summary>Half as wide and as long as the table, and how high its top is. It never flies through that.</summary>
    public Vector3 Table;

    /// <summary>Half as thick as what it holds, across and through the face.</summary>
    public Vector2 Handle;

    /// <summary>A bat, in the axes of TennisShapes.Bat, now and a little later.</summary>
    /// <param name="end">From the middle of the blade to the end of the handle, in metres.</param>
    public static DroneTask Bat(Vector3 at, Quaternion way, Vector3 soonAt, Quaternion soonWay, float end, Vector3 back, Vector3 looksAt, Vector3 table)
    {
        Vector3 along = way * Vector3.up, soon = soonWay * Vector3.up;
        return new DroneTask
        {
            End = at - along * end, Along = along, Face = way * Vector3.forward, EndSoon = soonAt - soon * end, AlongSoon = soon,
            Back = back, LooksAt = looksAt, Table = table, Handle = new Vector2(0.0169f, 0.0119f),
        };
    }

    /// <summary>A cue that it holds by its thick end.</summary>
    /// <param name="end">The very end, now.</param>
    /// <param name="along">From there to the tip, one metre long.</param>
    /// <param name="rest">The end while it aims, without the swing of the stroke. The body hovers over this one.</param>
    public static DroneTask Cue(Vector3 end, Vector3 along, Vector3 rest, Vector3 looksAt, Vector3 table) => new()
    {
        End = end, Along = along, Face = DroneFlight.Upright(along), EndSoon = rest, AlongSoon = along,
        LooksAt = looksAt, Table = table, Handle = new Vector2(0.0145f, 0.0145f),
    };

    /// <summary>The same, but the body is right where it is told, in each picture: beside a cue that it carries upright, or out of somebody's way.</summary>
    /// <param name="hover">Near enough for the arm: at most about 0.5 m from the end of the cue. It may not jump.</param>
    /// <param name="faces">Level, and it may not jump.</param>
    public readonly DroneTask Told(Vector3 hover, Vector3 faces)
    {
        DroneTask told = this;
        (told.Hover, told.Faces, told.IsTold) = (hover, faces, true);
        return told;
    }
}

/// <summary>
/// How the drone flies, looks and stretches its arm. It holds the handle by its very end and stays behind it, so it is never
/// between you and the ball or the bat. The bat is where the computer has it, to the millimetre; everything here only
/// follows. No game objects.
/// </summary>
internal sealed class DroneFlight
{
    /// <summary>In the axes of its body: z is where it looks. As the model has them.</summary>
    internal static readonly Vector3 Shoulder = new(0f, -0.075f, 0.058f);

    /// <summary>From the end of the handle back to the joint of the wrist, and how long each half of the arm can be, in metres.</summary>
    internal const float ToWrist = 0.040f, ShortHalf = 0.165f, LongHalf = 0.285f;

    /// <summary>So many seconds late is somebody who follows as softly as the body does.</summary>
    internal static float Ahead => 2f / _follows;

    /// <summary>The body with its thrusters fits in a ball of this size.</summary>
    internal const float Size = 0.17f;

    /// <summary>How far its eyes can go in their glass, in degrees.</summary>
    internal const float EyesAside = 12f, EyesUp = 8f;

    // Where it wants to be: this far on from the end of the handle, back from the table, and up. Metres. Tried with whole
    // matches: closer, and the hand swings into the body; farther, and the arm is too short for a smash.
    private static float _behindHandle = 0.13f, _back = 0.28f, _above = 0.13f;

    // The same for a cue. It swings through under the body.
    private static float _behindButt = 0.08f, _overButt = 0.32f;

    // How fast it follows, a second: the body, the way it faces, its lean, its eyes, and its elbow.
    private static float _follows = 10f, _turns = 5f, _leans = 6f, _looks = 22f, _bends = 8f;

    private static float _reach = 0.545f;                       // From shoulder to wrist: a little less than it could.
    private static float _room = 0.24f, _pushes = 300f;         // So much room the hand wants in front of the body, and how firmly.
    private static float _mostTurned = 50f, _mostNod = 22f;     // Degrees that the body turns to what it looks at.
    private static float _leanPer = 5f, _mostLean = 14f;        // Degrees for each metre a second.
    private static float _podPer = 16f, _mostPod = 38f;
    private static float _sway = 0.007f, _swayEvery = 3.1f;     // Metres and seconds: it hangs in the air.
    private static float _bend = 0.965f;                        // Of a half: the arm never gets quite straight.
    private static float _blinkFor = 0.14f, _lookAgain = 0.5f;  // Seconds.
    private static float _overTable = 0.05f, _tooFar = 2.2f;    // Metres.

    private Vector3 _place, _speed, _lean, _elbow;
    private Vector2 _facing, _eyes, _facingSpeed;
    private double _time, _nextBlink;
    private uint _chance;
    private bool _isThere;

    /// <summary>The middle of the body, and how it is turned.</summary>
    public Vector3 Place { get; private set; }
    public Quaternion Way { get; private set; }

    public Vector3 ShoulderAt { get; private set; }
    public Vector3 ElbowAt { get; private set; }
    public Vector3 WristAt { get; private set; }

    /// <summary>Out of the bow of the elbow: something to turn the round arm by.</summary>
    public Vector3 Bow => _elbow;

    /// <summary>How far the eyes are turned in the body: to its right, and up, in degrees.</summary>
    public Vector2 Eyes => _eyes;

    /// <summary>1 open, 0 closed.</summary>
    public float Open { get; private set; } = 1f;

    /// <summary>How far the two thrusters are tilted, in degrees.</summary>
    public float Pods { get; private set; }

    /// <summary>It begins anew, wherever it has to be.</summary>
    public void Restart() => _isThere = false;

    /// <summary>One picture.</summary>
    public void Step(float seconds, in DroneTask task)
    {
        Vector3 wrist = task.End - task.Along * ToWrist, goal = Goal(task);
        // After a change of ends it is simply there. Flying right through the table would look wrong.
        bool isNew = !_isThere || !(seconds >= 0f && seconds < _lookAgain) || (goal - _place).sqrMagnitude > _tooFar * _tooFar;
        seconds = isNew ? 0f : seconds;
        _time += seconds;
        if (isNew)
        {
            _place = goal;
            _speed = _lean = Vector3.zero;
            _elbow = Vector3.down;
        }
        if (task.IsTold)
        {
            // Whoever tells it where to be has done the following already. The speed is only for its lean.
            _speed += seconds > 0f ? ((goal - _place) * (1f / seconds) - _speed) * Share(_follows, seconds) : Vector3.zero;
            _place = goal;
        }
        else
        {
            Follow(ref _place, ref _speed, goal, _follows, seconds);
        }
        Turn(task, seconds, isNew);
        Reach(wrist, seconds, task.IsTold);
        Place = _place + new Vector3(0f, _sway * (float)Math.Sin(_time * 2.0 * Math.PI / _swayEvery), 0f);
        ShoulderAt = Place + Way * Shoulder;
        WristAt = wrist;
        Bend(seconds, isNew, task.Table);
        Look(task.LooksAt, seconds, isNew);
        Blink();
        _isThere = true;
    }

    // ---------- The body ----------

    private Vector3 Goal(in DroneTask task)
    {
        if (task.IsTold)
        {
            return Clear(task.Hover, task.Table);
        }
        bool hasBat = IsBack(task.Back);
        Vector3 goal = task.EndSoon - task.AlongSoon * (hasBat ? _behindHandle : _behindButt) + task.Back * _back;
        goal.y += hasBat ? _above : _overButt;
        return Clear(goal, task.Table);
    }

    private static bool IsBack(Vector3 back) => back.sqrMagnitude > 0.01f;

    /// <summary>Not in the table: over it or beside it, whichever is nearer.</summary>
    private static Vector3 Clear(Vector3 at, Vector3 table)
    {
        float beside = Mathf.Max(Mathf.Abs(at.x) - table.x, Mathf.Abs(at.z) - table.z) - Size, over = at.y - table.y - Size - _overTable;
        // Farther from the table it may be lower, without a step in between.
        float lacks = Mathf.Min(-over, -beside * 2f);
        if (lacks > 0f)
        {
            at.y += lacks;
        }
        return at;
    }

    /// <summary>The arm is only so long. And when a swing brings the handle back to the body, that gives way softly.</summary>
    private void Reach(Vector3 wrist, float seconds, bool isTold)
    {
        Vector3 from = _place - wrist;
        float near = from.magnitude;
        if (!isTold && near < _room && near > 1e-3f)
        {
            _speed += from * ((_room - near) / near * _pushes * seconds);
        }
        Vector3 arm = _place + Way * Shoulder - wrist;
        float far = arm.magnitude;
        if (far > _reach)
        {
            Vector3 outward = arm * (1f / far);
            _place += outward * (_reach - far);
            _speed -= outward * Mathf.Max(0f, Vector3.Dot(_speed, outward)); // Or it would pull at the arm in every picture.
        }
    }

    // It turns to what it looks at, but always more or less to the table. It leans into the way it goes, as they all do.
    private void Turn(in DroneTask task, float seconds, bool isNew)
    {
        Vector3 ahead = task.IsTold ? task.Faces : IsBack(task.Back) ? -task.Back : new Vector3(task.Along.x, 0f, task.Along.z);
        ahead = ahead.sqrMagnitude > 1e-4f ? ahead.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, ahead), to = task.LooksAt - _place;
        float level = Mathf.Sqrt(Vector3.Dot(to, ahead) * Vector3.Dot(to, ahead) + Vector3.Dot(to, right) * Vector3.Dot(to, right));
        var wanted = new Vector2(Mathf.Clamp(Degrees(Vector3.Dot(to, right), Vector3.Dot(to, ahead)), -_mostTurned, _mostTurned),
            Mathf.Clamp(Degrees(to.y, level) * 0.6f, -_mostNod, _mostNod)); // The eyes do the rest.
        if (isNew)
        {
            _facing = wanted;
            _facingSpeed = Vector2.zero;
        }
        Follow(ref _facing.x, ref _facingSpeed.x, wanted.x, _turns, seconds);
        Follow(ref _facing.y, ref _facingSpeed.y, wanted.y, _turns, seconds);

        Vector3 lean = new Vector3(_speed.x, 0f, _speed.z) * _leanPer;
        float most = lean.magnitude;
        lean = most > _mostLean ? lean * (_mostLean / most) : lean;
        _lean += (lean - _lean) * Share(_leans, seconds);

        Vector3 looks = Around(ahead, right, _facing.x, _facing.y);
        Vector3 up = Vector3.up + _lean * Mathf.Deg2Rad;
        Way = Towards(looks, up);
        float forth = Vector3.Dot(_speed, looks);
        float pods = Mathf.Clamp(forth * _podPer, -_mostPod, _mostPod);
        Pods += (pods - Pods) * Share(_leans, seconds);
    }

    // ---------- The arm ----------

    /// <summary>The elbow hangs down and to the outside. It goes there slowly, so it never snaps over.</summary>
    private void Bend(float seconds, bool isNew, Vector3 table)
    {
        Vector3 arm = WristAt - ShoulderAt;
        float far = Mathf.Max(arm.magnitude, 1e-4f);
        Vector3 along = arm * (1f / far), outside = Way * new Vector3(Vector3.Dot(arm, Way * Vector3.right) < 0f ? -1f : 1f, 0f, 0f);
        Vector3 wanted = Flat(Vector3.down + outside * 0.45f, along);
        Vector3 now = Flat(_elbow, along);
        float share = isNew ? 1f : Share(_bends, seconds);
        now = now.sqrMagnitude > 1e-4f ? now.normalized : wanted;
        now += (wanted.normalized - now) * share;
        _elbow = now.sqrMagnitude > 1e-6f ? now.normalized : wanted.normalized;
        float half = Mathf.Clamp(0.5f * far / _bend, ShortHalf, LongHalf), side = Mathf.Sqrt(Mathf.Max(0f, half * half - 0.25f * far * far));
        ElbowAt = Raised(ShoulderAt + arm * 0.5f, _elbow * side, along, table);
    }

    /// <summary>Over the table it doesn't hang down as far as it could: it turns around the arm, no farther than it has to.</summary>
    /// <param name="middle">Between shoulder and wrist.</param>
    /// <param name="hangs">From there to the elbow.</param>
    private Vector3 Raised(Vector3 middle, Vector3 hangs, Vector3 along, Vector3 table)
    {
        if (OverTable.IsClear(ShoulderAt, middle + hangs, WristAt, table))
        {
            return middle + hangs;
        }
        Vector3 up = Vector3.Cross(along, hangs);
        up = up.y < 0f ? -up : up;
        Vector3 At(float turn) => middle + hangs * Mathf.Cos(turn) + up * Mathf.Sin(turn);
        const int steps = 12;
        for (int i = 1; i <= steps; i++)
        {
            float far = Mathf.PI * i / steps, near = far - Mathf.PI / steps;
            if (!OverTable.IsClear(ShoulderAt, At(far), WristAt, table))
            {
                continue;
            }
            for (int k = 0; k < 6; k++)
            {
                float half = (near + far) * 0.5f;
                if (OverTable.IsClear(ShoulderAt, At(half), WristAt, table))
                {
                    far = half;
                }
                else
                {
                    near = half;
                }
            }
            return At(far);
        }
        return middle + hangs; // There is no such place. That happens to nobody who holds a bat.
    }

    // ---------- The eyes ----------

    private void Look(Vector3 at, float seconds, bool isNew)
    {
        Vector3 to = BatGrip.Back(Way) * (at - Place);
        var wanted = new Vector2(Mathf.Clamp(Degrees(to.x, to.z), -EyesAside, EyesAside),
            Mathf.Clamp(Degrees(to.y, Mathf.Sqrt(to.x * to.x + to.z * to.z)), -EyesUp, EyesUp));
        _eyes = isNew ? wanted : _eyes + (wanted - _eyes) * Share(_looks, seconds);
    }

    private void Blink()
    {
        double since = _time - _nextBlink;
        if (since > _blinkFor)
        {
            _chance = _chance * 1664525u + 1013904223u;
            _nextBlink = _time + 2.5 + 4.0 * (_chance >> 8) / (1 << 24);
            since = -1;
        }
        Open = since < 0 ? 1f : Mathf.Abs((float)(since / _blinkFor) * 2f - 1f);
    }

    // ---------- Sums ----------

    /// <summary>+z along ahead, and +y as near to up as that allows.</summary>
    internal static Quaternion Towards(Vector3 ahead, Vector3 up)
    {
        ahead = ahead.normalized;
        Vector3 flat = Flat(up, ahead);
        return BatGrip.Facing(flat.sqrMagnitude > 1e-6f ? flat.normalized : Upright(ahead), ahead);
    }

    /// <summary>Square to this way, and as near to up as that allows.</summary>
    internal static Vector3 Upright(Vector3 along) => Flat(Mathf.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right, along).normalized;

    private static Vector3 Around(Vector3 ahead, Vector3 right, float aside, float up)
    {
        float a = aside * Mathf.Deg2Rad, b = up * Mathf.Deg2Rad;
        return (ahead * Mathf.Cos(a) + right * Mathf.Sin(a)) * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
    }

    private static Vector3 Flat(Vector3 way, Vector3 side) => way - side * Vector3.Dot(way, side);

    private static float Degrees(float up, float ahead) => (float)(Math.Atan2(up, ahead) * 180.0 / Math.PI);

    /// <summary>How much of the way is left behind in this time. The same at every rate of pictures.</summary>
    private static float Share(float rate, float seconds) => 1f - (float)Math.Exp(-rate * seconds);

    // To the goal as fast as it can be without swinging past it.
    private static void Follow(ref Vector3 place, ref Vector3 speed, Vector3 goal, float rate, float seconds)
    {
        Follow(ref place.x, ref speed.x, goal.x, rate, seconds);
        Follow(ref place.y, ref speed.y, goal.y, rate, seconds);
        Follow(ref place.z, ref speed.z, goal.z, rate, seconds);
    }

    private static void Follow(ref float place, ref float speed, float goal, float rate, float seconds)
    {
        float off = place - goal, way = (speed + rate * off) * seconds, left = (float)Math.Exp(-rate * seconds);
        place = goal + (off + way) * left;
        speed = (speed - rate * way) * left;
    }
}
