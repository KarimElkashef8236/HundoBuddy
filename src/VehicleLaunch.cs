using System;
using System.Collections;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>How far the hatch has come since a vehicle was let go, and how fast it goes. Pure code, for testing.</summary>
internal sealed class LaunchRide
{
    private const float EvenOut = 0.12f; // Seconds. A ship that a friend steers never moves quite evenly.
    private const float TooFast = 25f;   // Metres a second. Then it was put back in its place, not sailed there.
    private const float Slow = 0.5f;

    private readonly Vector3 _start;
    private Vector3 _hatch;
    private bool _known;

    public LaunchRide(Vector3 hatch)
    {
        _start = _hatch = hatch;
    }

    /// <summary>In metres a second.</summary>
    public Vector3 Speed { get; private set; }

    /// <summary>Whether the ship really goes somewhere. One that lies still always moves a little.</summary>
    public bool Sails => Speed.sqrMagnitude > Slow * Slow;

    /// <summary>Called every frame with the place of the hatch. Returns the way it has come since the start.</summary>
    public Vector3 Tick(Vector3 hatch, float seconds)
    {
        Vector3 moved = hatch - _hatch;
        _hatch = hatch;
        if (seconds > 0f && moved.sqrMagnitude < TooFast * TooFast * seconds * seconds)
        {
            Vector3 speed = moved / seconds;
            Speed = _known ? Vector3.Lerp(Speed, speed, 1f - Mathf.Exp(-seconds / EvenOut)) : speed;
            _known = true;
        }
        return hatch - _start;
    }
}

/// <summary>How long a friend's launch goes on in this game. Pure code, for testing.</summary>
internal sealed class FriendLaunch
{
    internal const float Longest = 30f; // Seconds in the hatch. Then he has left the game or something else went wrong.
    internal const float Behind = 2f;   // The drop itself, and that it is seen late.

    private float _inHatch, _dropping;

    /// <summary>Every frame, until it says no.</summary>
    /// <param name="docked">Whether the vehicle still hangs in the ship.</param>
    public bool Goes(bool docked, float seconds)
    {
        if (docked && _dropping == 0f)
        {
            _inHatch += seconds;
            return _inHatch < Longest;
        }
        _dropping += seconds;
        return _dropping < VehicleLaunch.ClearAfter + Behind;
    }
}

/// <summary>
/// Drops the Seamoth or Prawn Suit out of a sailing Cyclops along with the ship, instead of leaving it standing in the
/// water behind the hatch.
///
/// The game lowers a launching vehicle between two fixed points in the world and then only gives it a push downwards.
/// The ship's own speed is never added, so at full speed the edge of the hatch and the hull run into you. Now the two
/// points sail along with the ship, and you leave with the ship's speed. The view only goes along. It never turns.
///
/// In the Cyclops the arms of the hatch have already brought it below the lower of the two points, so it is let go in the
/// very frame the drop starts. Nobody knows the ship's speed then: in the game that doesn't steer it, its body has none.
/// So it is found from how the hatch moves in the next moments, and given to the vehicle bit by bit.
///
/// Damage from bumping into things counts how fast each one goes by itself, not how fast they come together. Touching
/// the hull at the same speed would be a crash for both, so for the drop and a moment after, those two don't count.
///
/// The others are shown wherever the game of the one who launches says the vehicle is, but a moment late. With the ship
/// under way they see it sink through the hull behind the hatch. What happens to the ship is decided in the game of the one
/// who steers it, so every other game also keeps the two from hurting each other for that time.
/// </summary>
internal static class VehicleLaunch
{
    internal const float ClearAfter = 3f; // Seconds until the vehicle and the ship can hurt each other again.
    private const float CatchUp = 0.25f;  // Seconds in which it still learns how fast the ship goes.
    private const int MaxFailures = 5;
    private const string QuickHatch = "vr_active", HatchReady = "prepare"; // What the game's own animation listens to.
    private const float HatchLongest = 8f;

    private static ConfigEntry<bool> _say;
    private static int _failures;

    public static void Bind(ConfigFile config)
    {
        _say = config.Bind("Vehicles", "SayWhoLaunches", true,
            "Show a short note when another player launches the Seamoth or Prawn Suit from the Cyclops you are in.");
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Vehicle", "Undock", typeof(VehicleLaunch), postfix: nameof(Undock_Postfix));
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.VehicleUndockingProcessor", "StartVehicleUndocking",
            typeof(VehicleLaunch), postfix: nameof(FriendLaunches_Postfix));
    }

    // Postfix on Vehicle.Undock(Player player, float yUndockedPosition), which the Prawn Suit's own version calls too.
    // It runs before the first step of the drop, while the vehicle still hangs in the ship.
    public static void Undock_Postfix(Vehicle __instance, Player __0, ref IEnumerator __result)
    {
        if (_failures > MaxFailures || __result == null || !__instance || !__0 || __0 != Player.main)
        {
            return;
        }
        SubRoot ship = __instance.GetComponentInParent<SubRoot>();
        if (ship && ship.isCyclops)
        {
            __result = Drop(__result, new Launch(__instance, ship));
        }
    }

    private static IEnumerator Drop(IEnumerator game, Launch launch)
    {
        while (game.MoveNext())
        {
            launch.Tick(placed: true);
            yield return game.Current;
        }
        launch.Tick(placed: false);
        launch.LetGo();
        for (float since = 0f; since < ClearAfter && (since < CatchUp || launch.Peace != null); since += Time.deltaTime)
        {
            yield return null;
            if (since < CatchUp)
            {
                launch.Follow();
            }
        }
        launch.Peace?.End();
    }

    private static IEnumerator KeepPeace(Vehicle vehicle, SubRoot ship)
    {
        var peace = new ShipPeace(vehicle, ship);
        var launch = new FriendLaunch();
        while (vehicle && ship && launch.Goes(vehicle.docked, Time.deltaTime))
        {
            yield return null;
        }
        peace.End();
    }

    /// <summary>From its making to its end, bumping into each other hurts neither the vehicle nor the ship.</summary>
    private sealed class ShipPeace
    {
        private readonly Vehicle _vehicle;
        private readonly SubRoot _ship;
        private readonly DealDamageOnImpact _vehicleBumps, _shipBumps;

        public ShipPeace(Vehicle vehicle, SubRoot ship)
        {
            _vehicle = vehicle;
            _ship = ship;
            _vehicleBumps = vehicle.GetComponent<DealDamageOnImpact>();
            _shipBumps = ship.GetComponent<DealDamageOnImpact>();
            if (_vehicleBumps)
            {
                _vehicleBumps.AddException(ship.gameObject);
            }
            if (_shipBumps)
            {
                _shipBumps.AddException(vehicle.gameObject);
            }
        }

        public void End()
        {
            if (_vehicleBumps && _ship)
            {
                _vehicleBumps.RemoveException(_ship.gameObject);
            }
            if (_shipBumps && _vehicle)
            {
                _shipBumps.RemoveException(_vehicle.gameObject);
            }
        }
    }

    private sealed class Launch
    {
        private readonly Vehicle _vehicle;
        private readonly SubRoot _ship;
        private readonly Vector3 _hatch; // In the ship's axes.
        private LaunchRide _ride;
        private Vector3 _along, _given;
        private bool _pushed;

        public Launch(Vehicle vehicle, SubRoot ship)
        {
            _vehicle = vehicle;
            _ship = ship;
            _hatch = ship.transform.InverseTransformPoint(vehicle.transform.position);
        }

        /// <summary>Between the two, once the ship turned out to be under way.</summary>
        public ShipPeace Peace { get; private set; }

        /// <param name="placed">Whether the game has just put the vehicle where it would be with the ship lying still.</param>
        public void Tick(bool placed)
        {
            if (_failures > MaxFailures || !_vehicle || !_ship)
            {
                return;
            }
            try
            {
                Vector3 hatch = _ship.transform.TransformPoint(_hatch);
                if (_ride == null)
                {
                    _ride = new LaunchRide(hatch); // The first step, in the frame it starts.
                    return;
                }
                Vector3 along = _ride.Tick(hatch, Time.deltaTime);
                // In the last step the game doesn't place it any more. If it already has the speed, it came along by itself.
                Vector3 step = placed ? along : _pushed ? Vector3.zero : along - _along;
                _along = along;
                if (step != Vector3.zero)
                {
                    _vehicle.transform.position += step;
                }
                if (!_ride.Sails)
                {
                    return;
                }
                Peace ??= new ShipPeace(_vehicle, _ship);
                // For the steps of the physics in between, and so that it already has the speed when the game lets go.
                Rigidbody body = _vehicle.useRigidbody;
                if (body && !body.isKinematic && placed)
                {
                    body.velocity = _ride.Speed;
                    _pushed = true;
                }
            }
            catch (Exception e)
            {
                Failed(e);
            }
        }

        /// <summary>The game has just let go, with its push downwards.</summary>
        public void LetGo()
        {
            if (_pushed)
            {
                return;
            }
            if (_ride != null && _ride.Sails && _vehicle && _vehicle.useRigidbody)
            {
                Give(_ride.Speed);
            }
        }

        /// <summary>In the frames after that: what it still lacks of the ship's speed.</summary>
        public void Follow()
        {
            if (_pushed || _failures > MaxFailures || _ride == null || !_vehicle || !_ship || _vehicle.docked)
            {
                return;
            }
            try
            {
                _ride.Tick(_ship.transform.TransformPoint(_hatch), Time.deltaTime);
                Rigidbody body = _vehicle.useRigidbody;
                if (!_ride.Sails || !body || body.isKinematic)
                {
                    return;
                }
                Peace ??= new ShipPeace(_vehicle, _ship);
                Give(_ride.Speed);
            }
            catch (Exception e)
            {
                Failed(e);
            }
        }

        private void Give(Vector3 speed)
        {
            _vehicle.useRigidbody.AddForce(speed - _given, ForceMode.VelocityChange);
            _given = speed;
        }
    }

    /// <summary>
    /// Shows how the hatch opens and its arms let a friend's vehicle down. The game only plays that for the one who gets
    /// in, and Nitrox doesn't pass it on, so for you it hung there for three seconds and then jumped 8 m down.
    /// </summary>
    /// <param name="quick">Whether he wears a headset. The game has a shorter version for that.</param>
    private static IEnumerator OpenHatch(Vehicle vehicle, VehicleDockingBay bay, bool quick)
    {
        Animator arms = bay.animator;
        if (!arms || !bay.dockingEndPos)
        {
            yield break;
        }
        string launch = vehicle is Exosuit ? "exosuit_launch" : "seamoth_launch";
        bool usual = arms.GetBool(QuickHatch);
        arms.SetBool(QuickHatch, usual || quick);
        // After a docking of your own, the game leaves the arms standing still whenever you look away.
        if (arms.cullingMode == AnimatorCullingMode.CullCompletely)
        {
            arms.cullingMode = AnimatorCullingMode.CullUpdateTransforms; // As in a new ship: time goes on, unseen.
        }
        // In two steps, as the game does it. Without the first one it stays shut.
        arms.SetBool(HatchReady, true);
        for (int i = 0; i < 2; i++)
        {
            yield return null;
        }
        arms.SetBool(launch, true);
        arms.SetBool(HatchReady, false);
        for (float since = 0f; since < HatchLongest && vehicle && vehicle.docked && bay.GetDockedVehicle() == vehicle; since += Time.deltaTime)
        {
            yield return null;
        }
        arms.SetBool(launch, false);
        arms.SetBool(QuickHatch, usual);
    }

    // Postfix on Nitrox's VehicleUndockingProcessor.StartVehicleUndocking(packet, GameObject, Vehicle, VehicleDockingBay).
    public static void FriendLaunches_Postfix(object __0, Vehicle __2, VehicleDockingBay __3)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            SubRoot ship = __3 ? __3.GetSubRoot() : null;
            if (!ship || !ship.isCyclops || !__2)
            {
                return;
            }
            ship.StartCoroutine(KeepPeace(__2, ship));
            ushort id = NitroxBridge.Vehicles.LauncherOf(__0);
            __3.StartCoroutine(OpenHatch(__2, __3, HandSync.DrawnHands.ContainsKey(id)));
            if (!_say.Value || !Player.main || Player.main.currentSub != ship)
            {
                return;
            }
            string what = __2 is Exosuit ? "Prawn Suit" : "Seamoth";
            string who = NitroxBridge.NameOf(NitroxBridge.FindRemote(id), id);
            GameMessages.Show($"{who} is launching the {what}.", $"Another player is launching the {what}.");
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("vehicle-launch", $"Couldn't follow a vehicle that leaves the Cyclops: {e}");
    }
}
