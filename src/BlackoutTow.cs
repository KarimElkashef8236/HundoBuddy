using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// You have passed out, and a friend has you by the arm. Your own game moves you, because in Nitrox nobody else can.
///
/// In the water you go where their hand goes, see FriendHeld. An older HundoBuddy doesn't say where its player's hand is.
/// Then you are pulled in the way GlideTow does it: only the speed of your swimming changes, once per physics step, so
/// rocks and hulls still stop you. Indoors that would leave you at the first corner, as walking needs a
/// direction and a free way. So there you follow the very path your friend has walked, a step behind. Where they went
/// through a hatch or changed the ship, you are put next to them: in the dark, with nothing to see.
///
/// Whoever sits in a vehicle or at the helm is taken out of the seat first.
/// </summary>
internal static class BlackoutTow
{
    internal const float TooFar = 10f;       // Metres. When they turn round with a Seaglide it can be 7 for a moment.
    private const float Silence = 3f;        // Seconds without a word from them: their game is gone.
    private const float ApartFor = 0.6f;     // Seconds in different places, so a step over a threshold doesn't count.
    private const float SteadyTime = 0.1f;   // Seconds, for the friend's speed.
    private const float Jump = 30f;          // Metres per second. Faster, they were moved.
    private const float Under = 0.4f;        // Metres below the surface. There is air from one metre on.
    private const float Step = 0.25f;        // Metres between two points of their path.
    private const int LongestPath = 80;

    private static readonly HookGuard Guard = new("being pulled along by a friend");

    // Not constants, so they can be tried out while the game runs.
    private static float _behind = 1.5f;     // Metres you trail behind them in the water,
    private static float _behindInside = 1f; // and on foot.
    private static float _walk = 4f;         // Metres per second at most, on their path.

    private static readonly List<Vector3> Path = new(); // In the axes of the ship or base. The last one is where they are.
    private static Transform _pathIn;
    private static bool _held, _had;
    private static ushort _by;
    private static float _heardAt, _apartSince, _nextTry;
    private static object _remote;
    private static GameObject _body;
    private static Vector3 _place, _speed, _ahead;
    private static bool _pulls; // In the water, and Tick found everything in order.

    /// <summary>Who has you. Only makes sense while somebody does.</summary>
    public static ushort By => _by;

    /// <summary>Whether this friend had you last, in this blackout.</summary>
    public static bool Had(ushort id) => _had && _by == id;

    public static void Register() => Hooks.Add(Hooks.Game, "UnderwaterMotor", "UpdateMove", typeof(BlackoutTow),
        postfix: nameof(Move_Postfix), priority: Priority.Last);

    /// <summary>A friend says that they have you. They repeat it every second.</summary>
    public static void HeldBy(ushort sender, float now)
    {
        if (_held && _by != sender)
        {
            return; // The first one keeps you. Two would only tear at you.
        }
        if (!_held)
        {
            _remote = NitroxBridge.FindRemote(sender);
            _body = NitroxBridge.BodyOf(_remote);
            if (!_body || !Player.main)
            {
                return;
            }
            _held = _had = true;
            _by = sender;
            _place = _body.transform.position;
            _speed = Vector3.zero;
            Vector3 way = _place - Player.main.transform.position;
            _ahead = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.up;
            _apartSince = now;
            Path.Clear();
            Haptics.Buzz(Haptics.Hand.Both, 0.15f, 45f, 0.7f);
        }
        _heardAt = now;
    }

    public static void LetGoBy(ushort sender)
    {
        if (_held && _by == sender)
        {
            LetGo();
        }
    }

    public static void Reset()
    {
        LetGo();
        _had = false;
    }

    private static void LetGo()
    {
        _held = _pulls = false;
        _remote = null;
        _body = null;
        _pathIn = null;
        Path.Clear();
    }

    /// <summary>Called every frame while you are out.</summary>
    /// <returns>Whether somebody has you.</returns>
    public static bool Tick(Player me, float now)
    {
        _pulls = false;
        if (!_held)
        {
            return false;
        }
        if (now - _heardAt > Silence || !_body)
        {
            LetGo();
            return false;
        }
        Follow(Time.deltaTime);
        if (!me.cinematicModeActive && Guard.On)
        {
            try
            {
                ComeAlong(me, now);
            }
            catch (Exception e)
            {
                Guard.Failed(e);
            }
        }
        return true;
    }

    /// <summary>How fast they go. Their place comes from Nitrox, so it is smoothed a little.</summary>
    private static void Follow(float time)
    {
        Vector3 place = _body.transform.position;
        if (time > 0f)
        {
            Vector3 speed = (place - _place) / time;
            if (speed.sqrMagnitude < Jump * Jump)
            {
                _speed = Vector3.Lerp(_speed, speed, 1f - Mathf.Exp(-time / SteadyTime));
            }
        }
        _place = place;
    }

    private static void ComeAlong(Player me, float now)
    {
        if (me.isPiloting)
        {
            if (now >= _nextTry && !(me.currentMountedVehicle && me.currentMountedVehicle.docked))
            {
                _nextTry = now + 1f;
                me.ToNormalMode(!me.IsInSub()); // As when you get up yourself.
            }
            return;
        }
        SubRoot ship = NitroxBridge.SubRootOf(_remote);
        EscapePod pod = NitroxBridge.Rescues.PodOf(_remote);
        if (ship == me.currentSub && pod == me.currentEscapePod)
        {
            _apartSince = now;
            if (!ship && !pod)
            {
                _pulls = me.motorMode is Player.MotorMode.Dive or Player.MotorMode.Seaglide;
                Path.Clear();
            }
            else
            {
                Walk(me, ship ? ship.transform : pod.transform);
            }
        }
        else if (now - _apartSince > ApartFor && !NitroxBridge.InVehicleOrChair(_remote))
        {
            _apartSince = now;
            GoWhereTheyAre(me, ship, pod);
        }
    }

    /// <summary>They went in or out. You are put next to them, in the way the game's own hatches do it.</summary>
    private static void GoWhereTheyAre(Player me, SubRoot ship, EscapePod pod)
    {
        Path.Clear();
        if (me.currentEscapePod)
        {
            EnterExitHelper.Exit(me.transform, me, isForEscapePod: true, isForWaterPark: false);
        }
        if (pod)
        {
            EnterExitHelper.Enter(pod.gameObject, me, isForEscapePod: true, setCurrentSubForced: true);
        }
        else if (me.currentSub != ship)
        {
            me.SetCurrentSub(ship, forced: true); // Nitrox tells the others.
        }
        me.playerController.ForceControllerSize(); // As the game does behind each hatch. See ShipPlaces.PutAboard.
        Vector3 place = _body.transform.position;
        if (ship && ship.isCyclops)
        {
            Vector3 aboard = ShipPlaces.JoinAt(ship.transform.InverseTransformPoint(place)); // Not in a wall or over the open bay.
            NitroxBridge.Systems.MoveMyPawn(aboard);
            place = ship.transform.TransformPoint(aboard);
        }
        me.SetPosition(place);
        Plugin.Log.LogInfo(ship || pod ? "A friend pulled you inside." : "A friend pulled you outside.");
    }

    private static void Walk(Player me, Transform inside)
    {
        if (_pathIn != inside)
        {
            _pathIn = inside;
            Path.Clear();
        }
        Note(Path, inside.InverseTransformPoint(_place));
        Vector3 mine = inside.InverseTransformPoint(me.transform.position);
        Vector3 next = Along(Path, mine, _behindInside, _walk * Time.deltaTime);
        if (next == mine)
        {
            return;
        }
        NitroxBridge.Systems.MoveMyPawn(next); // Aboard a Cyclops you are where your stand-in is.
        me.SetPosition(inside.TransformPoint(next));
    }

    /// <summary>Adds where they are now to their path. The last point goes along with them until it is a step away.</summary>
    internal static void Note(List<Vector3> path, Vector3 place)
    {
        int last = path.Count - 1;
        if (last >= 1 && (path[last] - path[last - 1]).sqrMagnitude < Step * Step)
        {
            path[last] = place;
            return;
        }
        path.Add(place);
        if (path.Count > LongestPath)
        {
            path.RemoveAt(0);
        }
    }

    /// <summary>One step along their path, until no more than the gap is left. Points you have passed are taken out.</summary>
    internal static Vector3 Along(List<Vector3> path, Vector3 me, float gap, float step)
    {
        float left = -gap;
        Vector3 from = me;
        foreach (Vector3 point in path)
        {
            left += Vector3.Distance(from, point);
            from = point;
        }
        step = Mathf.Min(step, left);
        while (step > 0f && path.Count > 0)
        {
            Vector3 way = path[0] - me;
            float length = way.magnitude;
            if (length > step)
            {
                return me + way * (step / length);
            }
            me = path[0];
            step -= length;
            path.RemoveAt(0);
        }
        return me;
    }

    /// <summary>
    /// Where the rope is tied. It is shorter than the way you trail behind, so the rest is taken off here. Never above
    /// the water: with your head out you would stop swimming.
    /// </summary>
    internal static Vector3 Spot(Vector3 friend, Vector3 ahead, float water)
    {
        Vector3 spot = friend - ahead * (_behind - GlideRope.Length);
        spot.y = Mathf.Min(spot.y, water - Under);
        return spot;
    }

    // Postfix on UnderwaterMotor.UpdateMove(), one physics step of your own swimming, after everything else that changes it.
    public static void Move_Postfix(UnderwaterMotor __instance, ref Vector3 __result)
    {
        if (!_pulls || !_body || !Guard.On || FriendHoldMotor.Moves)
        {
            return;
        }
        try
        {
            Rigidbody body = __instance.rb;
            Vector3 me = body.position;
            float water = Player.main.GetWaterLevel();
            Vector3 way = _body.transform.position - me;
            if (body.isKinematic || way.sqrMagnitude > TooFar * TooFar)
            {
                return;
            }
            _ahead = GlideRope.Swing(_ahead, _speed, Time.deltaTime);
            Vector3 speed = GlideRope.Pull(body.velocity, _speed, Spot(_body.transform.position, _ahead, water) - me, _ahead, Time.deltaTime);
            if (speed.y > 0f)
            {
                speed.y *= GlideRope.Rise(me.y, water);
            }
            body.velocity = speed;
            body.drag = 0f; // The game sets this anew in its next step.
            __instance.vel = __result = speed;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
