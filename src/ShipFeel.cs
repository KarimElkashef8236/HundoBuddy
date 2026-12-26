using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// In VR you feel the Cyclops in your hands: a soft hum when you walk up to the running engine or steer at full speed,
/// and a touch when the ship sets off, stops hard or scrapes along something. Most of the time there is nothing.
/// Hits that do damage are felt through ShipAlarm, and the engine's start through ShipFixes, so both are left out here.
/// </summary>
internal static class ShipFeel
{
    private static readonly Vector3 Engine = new(0f, 0.7f, 11.7f); // In the ship's axes.
    private const float NearEngine = 3.5f;
    private const float EngineRunsFor = 3f;    // Until then you still feel it start.
    private const float FullSpeed = 9.8f;      // Nine tenths of what flank speed gives.
    private const float HumEvery = 0.9f, HumFor = 0.8f, HumStrength = 0.07f;
    private const float QuietAfterHit = 1.5f;

    private static readonly ShipMotion Motion = new();
    private static readonly FadingHum AtEngine = new(), AtHelm = new();

    private static SubRoot _ship;
    private static CyclopsMotorMode _motor;
    private static Rigidbody _body;
    private static bool _bySteps;
    private static float _engineRuns, _nextHum, _quietUntil, _nextLook;

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "CyclopsHelmHUDManager", "OnTakeCollisionDamage", typeof(ShipFeel), postfix: nameof(Hit_Postfix));
            Hooks.Add(Hooks.Game, "CyclopsHelmHUDManager", "OnTakeCreatureDamage", typeof(ShipFeel), postfix: nameof(Hit_Postfix));
        }
    }

    // Postfix on the two messages everything aboard gets when the hull is hit, also when it happened in a friend's game.
    // You feel the hit already. A weaker buzz now would replace the strong one.
    public static void Hit_Postfix() => _quietUntil = Time.time + QuietAfterHit;

    public static void Tick()
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        SubRoot ship = ShipLife.FeelTheShip.Value ? ShipLife.Aboard() : null;
        if (ship != _ship)
        {
            _ship = ship;
            _motor = ship ? ship.GetComponentInChildren<CyclopsMotorMode>() : null;
            _body = ship ? ship.GetComponent<Rigidbody>() : null;
            _engineRuns = 0f;
            _nextLook = 0f;
            Motion.Clear();
        }
        if (!ship)
        {
            return;
        }
        if (Time.time >= _nextLook)
        {
            _nextLook = Time.time + 0.5f;
            bool bySteps = MovesBySteps(ship, _body);
            if (bySteps != _bySteps)
            {
                _bySteps = bySteps;
                Motion.Clear(); // The two clocks differ a little.
            }
        }
        // In the game that moves the ship it stands still between two steps of the physics, so its place belongs to the
        // time of the last step. Taken for the time of the frame, an even ride would seem to jerk by 2 m/s.
        Transform hull = ship.transform;
        ShipMotion.Touch touch = Motion.Tick(_bySteps ? Time.fixedTime : Time.time, hull.position, hull.right, hull.up, hull.forward);
        if (touch != ShipMotion.Touch.None && Time.time >= _quietUntil)
        {
            Feel(touch);
            _quietUntil = Time.time + 0.6f; // The hum would cut it short.
        }
        Hum(ship);
    }

    /// <summary>Whether this game moves the ship, and so only in the steps of the physics.</summary>
    internal static bool MovesBySteps(SubRoot ship, Rigidbody body) =>
        body && body.interpolation == RigidbodyInterpolation.None && !NitroxBridge.FriendMovesShip(ship);

    public static void Reset()
    {
        _ship = null;
        _motor = null;
        _body = null;
        Motion.Clear();
    }

    /// <summary>
    /// How the ship moves and groans, in both hands. Not while you play table tennis: there each touch means the ball, and
    /// a hull that scrapes along a rock was felt like a stroke. A hit still is felt, see ShipAlarm.
    /// </summary>
    internal static void Buzz(float seconds, float hertz, float strength)
    {
        if (!TennisStand.IsLocked)
        {
            Haptics.Buzz(Haptics.Hand.Both, seconds, hertz, strength);
        }
    }

    private static void Feel(ShipMotion.Touch touch)
    {
        if (touch == ShipMotion.Touch.SetOff)
        {
            Buzz(0.4f, 30f, 0.15f);
            return;
        }
        float strength = Mathf.Min(0.2f * Motion.Strength, 0.45f);
        Buzz(0.25f, touch == ShipMotion.Touch.Stop ? 40f : 60f, strength);
    }

    private static void Hum(SubRoot ship)
    {
        bool running = _motor && _motor.engineOn && ship.powerRelay && ship.powerRelay.IsPowered();
        _engineRuns = running ? _engineRuns + Time.deltaTime : 0f;
        running = _engineRuns > EngineRunsFor;
        bool atEngine = running && ShipLife.EyesIn(ship, out Vector3 eyes) && (eyes - Engine).sqrMagnitude < NearEngine * NearEngine;
        bool atHelm = running && Player.main.isPiloting && Motion.Speed > FullSpeed;
        float hum = Mathf.Max(AtEngine.Tick(atEngine, Time.deltaTime), AtHelm.Tick(atHelm, Time.deltaTime));
        if (hum < 0.1f || Time.time < _nextHum || Time.time < _quietUntil)
        {
            return;
        }
        _nextHum = Time.time + HumEvery;
        Buzz(HumFor, 30f, HumStrength * hum);
    }
}
