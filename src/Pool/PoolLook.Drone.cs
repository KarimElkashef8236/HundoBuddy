using System;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>The computer behind its cue. PoolDrone says where it is, and HallDrone gives it its body.</summary>
internal static partial class PoolLook
{
    // Half of the lamps over the cloth, along the table and across.
    private const double ShadesX = 0.995, ShadesY = 0.195, LongX = 1.362, LongY = 0.372;

    private static readonly HookGuard DroneGuard = new("the computer's drone at the pool table");
    private static readonly PoolDrone Flying = new();
    private static HallDrone _drone;
    private static int _droneFrame = -100, _droneJumps;

    /// <summary>The computer's drone in this picture, at the cue that <see cref="OtherCue"/> has just drawn.</summary>
    /// <param name="jumps">Changes when it is somewhere else without having flown there.</param>
    /// <param name="looksAt">In the axes of the table.</param>
    public static void Drone(in CueView view, in RobotRoom room, int jumps, V3 looksAt, DroneMood mood, float seconds)
    {
        if (!MayDraw || !DroneGuard.On)
        {
            return;
        }
        try
        {
            if (Time.frameCount - _droneFrame > 2 || jumps != _droneJumps)
            {
                Flying.Restart();
                _drone?.Hide();
            }
            _droneFrame = Time.frameCount;
            _droneJumps = jumps;
            _drone ??= new HallDrone(_root, PoolArt.LooseOrder, followsLamps: true);
            (double lampX, double lampY) = LampOver(_table, !_isAboard && PoolArt.HasLamp);
            Flying.Step(_table, view, room, lampX, lampY, looksAt, seconds);
            // Without its body, as long as that is being loaded, it is a cue that floats alone.
            _drone.Show(Flying.Task, mood, seconds, PoolArt.Light, (float)view.Solid);
            PoolThing cue = OtherCues[(int)CueKind.Usual]; // The computer has no other one.
            cue.Solid((float)view.Solid);
            cue.Place.localScale = new Vector3(1f, 1f, (float)(Flying.Length / _table.CueLength));
        }
        catch (Exception e)
        {
            DroneGuard.Failed(e);
            HideDrone(); // The computer goes on playing with a cue that floats alone.
        }
    }

    /// <summary>Half of the lamp over this table, along it and across. 0: there is none.</summary>
    internal static (double X, double Y) LampOver(TablePlan table, bool hasLamp) =>
        !hasLamp ? (0, 0) : table.Balls == BallSet.Snooker ? (LongX, LongY) : (ShadesX, ShadesY);

    // Whoever isn't drawn any more must not stay in the air, and the next cue is as long as it is.
    private static void TidyDrone()
    {
        if (_droneFrame >= 0 && Time.frameCount - _droneFrame > 2)
        {
            HideDrone();
        }
    }

    private static void HideDrone()
    {
        _droneFrame = -100;
        _drone?.Hide();
        OtherCues[(int)CueKind.Usual].Place.localScale = Vector3.one;
    }

    private static void ForgetDrone()
    {
        _drone?.Remove();
        _drone = null;
        _droneFrame = -100;
    }
}
