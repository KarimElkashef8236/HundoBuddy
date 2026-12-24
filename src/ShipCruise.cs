using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Cruise control for the Cyclops. At the helm, push the stick forward and press the jump button (in VR that is a click
/// on the left stick): the ship keeps its speed, heading and depth, so whoever drives can get up, cook and craft.
///
/// It steers through the game's own throttle, so power, noise, engine, propeller and wake are as when driving. Only the
/// game that moves the ship can do this. In Nitrox that is the last one who sat at the helm, also after they get up, for
/// as long as nobody else sits down there. See SeaAhead for how it keeps clear of the ground.
///
/// Nitrox only plays a friend's engine while they sit at the helm, so the others are told that it is on.
/// </summary>
internal static class ShipCruise
{
    private const float LockEvery = 0.25f;
    private const float ShowEvery = 0.5f;
    private const float NotesWithin = 60f; // Metres. Someone further off has no use for them.

    private static ConfigEntry<bool> _enabled;

    // The ship this game steers, or nothing.
    private static bool _on;
    private static SubRoot _ship;
    private static SubControl _helm;
    private static Rigidbody _body;
    private static CrushDamage _hull;
    private static object _id;
    private static SeaAhead _ahead;
    private static StuckWatch _stuck;
    private static readonly HelmStick Stick = new();
    private static Vector3 _heading, _throttle;
    private static float _push, _depth, _tickedAt, _nextLock, _nextSend;
    private static bool _slowing, _atHelm;
    private static CruiseEnd? _ended; // Noticed by one of the hooks. Tick then ends it.
    private static int _quietAutoMove;

    // Ships that other players have set.
    private sealed class Other
    {
        public SubRoot Ship;
        public float Until;
        public bool Slowing;
    }

    private static readonly Dictionary<ushort, Other> Others = new();
    private static readonly List<ushort> Forgotten = new();
    private static float _nextShow;

    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Cyclops", "CruiseControl", true,
            "At the helm, push the stick forward and click it (keyboard: hold W and press X, gamepad: stick and jump) to keep the Cyclops sailing while you walk around. It stops before it hits something. Not at flank speed, which would overheat the engine.");
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "SubControl", "Update", typeof(ShipCruise), postfix: nameof(Update_Postfix));
        Hooks.Add(Hooks.Game, "SubFire", "OnTakeDamage", typeof(ShipCruise), postfix: nameof(OnTakeDamage_Postfix));
        PeerEvents.Listen(PeerEvents.Cruise, Received);
    }

    public static void Reset()
    {
        Forget();
        Others.Clear();
    }

    private static void Forget()
    {
        _on = _slowing = false;
        _ended = null;
        _throttle = Vector3.zero;
        _ship = null;
        _helm = null;
        _body = null;
        _hull = null;
        _id = null;
        _ahead = null;
    }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (Others.Count > 0 && now >= _nextShow)
        {
            _nextShow = now + ShowEvery;
            ShowOthers(now);
        }
        bool pressed = Pressed();
        if (_quietAutoMove > 0)
        {
            // The same key also makes the game push the stick by itself, in this frame or the last.
            _quietAutoMove--;
            GameInput.AutoMove = false;
        }
        if (!_on)
        {
            if (pressed)
            {
                TrySet(now);
            }
            return;
        }
        _tickedAt = now;
        CruiseEnd? why = pressed ? CruiseEnd.Switched : WhyEnd(now);
        if (why != null)
        {
            End(why.Value);
            return;
        }
        Steer(now);
        // Again right after getting up from the helm: that makes Nitrox stop the engine for the others.
        bool atHelm = Player.main.GetMode() == Player.Mode.Piloting;
        if (atHelm != _atHelm)
        {
            _atHelm = atHelm;
            _nextSend = Mathf.Min(_nextSend, now + 0.5f);
        }
        if (now >= _nextSend)
        {
            TellOthers(CruiseRules.PackOn(_slowing), now);
        }
    }

    // ---------- Setting it ----------

    /// <summary>
    /// The jump button, at the helm. On a keyboard that is the space bar, which also makes the ship rise, so there it is
    /// the key for walking by itself (X).
    /// </summary>
    private static bool Pressed()
    {
        Player player = Player.main;
        if (!_enabled.Value || !player || player.GetMode() != Player.Mode.Piloting || !player.currentSub || !player.currentSub.isCyclops
            || !AvatarInputHandler.main || !AvatarInputHandler.main.IsEnabled())
        {
            return false;
        }
        if (Hooks.SubmersedVr)
        {
            // Asking for a button costs a little in VR, so only when it can mean something.
            return (_on || CruiseRules.PushedForward(GameInput.GetMoveDirection().z)) && GameInput.GetButtonDown(GameInput.Button.Jump);
        }
        if (GameInput.GetButtonDown(GameInput.Button.AutoMove) && (_on || GameInput.GetButtonHeld(GameInput.Button.MoveForward)))
        {
            _quietAutoMove = 2;
            return true;
        }
        return GameInput.GetButtonDown(GameInput.Button.Jump) && !GameInput.GetButtonHeld(GameInput.Button.MoveUp);
    }

    private static void TrySet(float now)
    {
        float stick = GameInput.GetMoveDirection().z;
        SubRoot ship = Player.main.currentSub;
        var helm = ship.GetComponent<SubControl>();
        var body = ship.GetComponent<Rigidbody>();
        if (!CruiseRules.PushedForward(stick) || !helm || !body || !ship.subAxis || ship.subDestroyed)
        {
            return;
        }
        if (!helm.cyclopsMotorMode.engineOn || helm.powerRelay.GetPowerStatus() == PowerSystem.Status.Offline)
        {
            GameMessages.Show("Cruise control needs the engine and power.");
            return;
        }
        if (AtFlank(helm))
        {
            GameMessages.Show("No cruise control at flank speed: the engine would overheat.");
            return;
        }
        object id = NitroxBridge.SharedId(ship);
        if (!NitroxBridge.Moves(id))
        {
            return; // Nitrox is still handing over the ship.
        }
        var hull = ship.GetComponent<CrushDamage>();
        if (hull && hull.GetCanTakeCrushDamage() && !CruiseRules.DeepEnough(hull.GetDepth(), -body.velocity.y, hull.crushDepth))
        {
            GameMessages.Show("No cruise control this close to crush depth.");
            return;
        }
        var ahead = new SeaAhead(ship);
        if (ahead.Clear <= CruiseRules.Arrived)
        {
            GameMessages.Show(ahead.Unknown ? "No cruise control: the sea ahead hasn't loaded yet." : "No cruise control: something is right ahead.");
            return;
        }

        Forget();
        _ship = ship;
        _helm = helm;
        _body = body;
        _hull = hull;
        _id = id;
        _ahead = ahead;
        _stuck = new StuckWatch();
        Stick.Restart();
        _push = CruiseRules.Held(stick);
        _heading = Vector3.ProjectOnPlane(ship.subAxis.forward, Vector3.up).normalized;
        _depth = ship.transform.position.y;
        _tickedAt = now;
        _nextLock = now + LockEvery;
        _atHelm = true;
        _on = true;
        Steer(now);
        GameMessages.Show("Cruise control on. Steer, or press the same button at the helm, to end it.");
        Haptics.Buzz(Haptics.Hand.Left, 0.06f, 60f, 0.5f);
        TellOthers(CruiseRules.PackOn(false), now);
    }

    /// <summary>
    /// At flank speed the engine heats up for as long as it pushes. After a quarter of a minute it starts to set the
    /// engine room on fire, again and again, and with nobody at the helm nobody would slow down.
    /// </summary>
    private static bool AtFlank(SubControl helm) => helm.cyclopsMotorMode.cyclopsMotorMode == CyclopsMotorMode.CyclopsMotorModes.Flank;

    // ---------- Under way ----------

    private static CruiseEnd? WhyEnd(float now)
    {
        if (!_ship || !_helm || !_body || _ship.subDestroyed)
        {
            return CruiseEnd.Quiet;
        }
        if (!_enabled.Value)
        {
            return CruiseEnd.Switched;
        }
        Player player = Player.main;
        if (!player || player.currentSub != _ship || !player.liveMixin || !player.liveMixin.IsAlive())
        {
            return CruiseEnd.Left;
        }
        if (_ended != null)
        {
            return _ended;
        }
        if (!_helm.cyclopsMotorMode.engineOn)
        {
            return CruiseEnd.EngineOff;
        }
        if (_helm.powerRelay.GetPowerStatus() == PowerSystem.Status.Offline)
        {
            return CruiseEnd.NoPower;
        }
        if (AtFlank(_helm))
        {
            return CruiseEnd.Flank;
        }
        if (now >= _nextLock)
        {
            _nextLock = now + LockEvery;
            if (!NitroxBridge.Moves(_id))
            {
                return CruiseEnd.HelmTaken;
            }
        }
        if (_hull && _hull.GetDepth() > _hull.crushDepth - CruiseRules.Deepest && _hull.GetCanTakeCrushDamage())
        {
            return CruiseEnd.Deep;
        }
        float speed = _body.velocity.magnitude;
        if (_ahead.Clear <= CruiseRules.Arrived && speed < CruiseRules.SlowEnough)
        {
            return _ahead.Unknown ? CruiseEnd.Unseen : CruiseEnd.Blocked;
        }
        return _stuck.Update(now, _throttle.z, speed) ? CruiseEnd.Stuck : null;
    }

    private static void Steer(float now)
    {
        Vector3 forward = _ship.subAxis.forward, velocity = _body.velocity;
        float speed = Vector3.Dot(velocity, forward);
        _ahead.Tick(speed, Time.deltaTime, now);

        float allowed = CruiseRules.AllowedSpeed(_ahead.Clear);
        float push = _helm.BaseForwardAccel * _helm.accelScale;
        float ahead = CruiseRules.Forward(_push, speed, allowed, push);
        float off = Mathf.Atan2(Vector3.Dot(Vector3.Cross(forward, _heading), Vector3.up), Vector3.Dot(forward, _heading));
        _throttle = new Vector3(
            CruiseRules.Turn(off, _helm.BaseTurningTorque * _helm.turnScale),
            CruiseRules.Rise(_depth - _ship.transform.position.y, velocity.y, _helm.BaseVerticalAccel * _helm.accelScale),
            ahead);

        if (!_slowing && ahead < _push * 0.5f && speed > CruiseRules.SlowEnough)
        {
            _slowing = true;
            GameMessages.Show("Something is ahead, the ship slows down.");
            TellOthers(CruiseRules.PackOn(true), now);
        }
        else if (_slowing && float.IsInfinity(allowed))
        {
            _slowing = false; // Open water again.
        }
    }

    private static void End(CruiseEnd why)
    {
        Forget();
        TellOthers(CruiseRules.PackOff(why), Time.unscaledTime);
        string text = CruiseRules.Text(why, mine: true);
        if (text != null)
        {
            GameMessages.Show(text);
            Haptics.Buzz(Haptics.Hand.Both, 0.12f, 40f, 0.5f);
        }
    }

    // ---------- In the game's own steering ----------

    // The game asks the stick, or clears the throttle when nobody sits at the helm. What it does with a throttle comes
    // right after: it takes the power, and tells the engine, propeller and wake. So the same is done here, in the same
    // place. It then pushes the ship with this throttle in its next FixedUpdate.
    public static void Update_Postfix(SubControl __instance, ref Vector3 ___throttle, ISubThrottleHandler[] ___throttleHandlers, SubRoot ___sub)
    {
        if (!_on || __instance != _helm || _ended != null)
        {
            return;
        }
        try
        {
            if (!__instance.LOD.IsFull() || Time.unscaledTime - _tickedAt > 1f)
            {
                return; // Never sail on when nothing looks where it goes.
            }
            if (__instance.controlMode != SubControl.Mode.DirectInput || HelmControls.Typing())
            {
                Stick.Restart(); // The game also steers by the letters you type in the chat.
            }
            else if (Stick.TakesOver(___throttle, HelmWheel.IsHeld))
            {
                _ended = CruiseEnd.Steered;
                return;
            }

            Vector3 wanted = _throttle;
            if (wanted.magnitude <= 0.0001f)
            {
                return;
            }
            float paid = __instance.appliedThrottle ? ___throttle.magnitude : 0f;
            float power = Mathf.Max(0f, wanted.magnitude - paid) * __instance.cyclopsMotorMode.GetPowerConsumption() * Time.deltaTime / ___sub.GetPowerRating();
            if (GameModeUtils.RequiresPower() && !__instance.powerRelay.ConsumeEnergy(power, out _))
            {
                _ended = CruiseEnd.NoPower;
                return;
            }
            ___throttle = wanted;
            if (!__instance.appliedThrottle)
            {
                __instance.appliedThrottle = true;
                __instance.engineRPMManager.AccelerateInput(__instance.useThrottleIndex switch { 0 => 0.33f, 1 => 0.66f, _ => 1f });
                foreach (ISubThrottleHandler handler in ___throttleHandlers)
                {
                    handler.OnSubAppliedThrottle();
                }
            }
        }
        catch (Exception e)
        {
            _ended = CruiseEnd.Switched;
            ___throttle = Vector3.zero;
            Plugin.LogOnce("cruise-steer", $"The cruise control failed, and is off again: {e}");
        }
    }

    public static void OnTakeDamage_Postfix(SubRoot ___subRoot, DamageInfo __0)
    {
        if (_on && ___subRoot == _ship && __0.type == DamageType.Collide && __0.damage > 0f)
        {
            _ended ??= CruiseEnd.Hit;
        }
    }

    // ---------- The other players ----------

    private static void TellOthers(byte data, float now)
    {
        _nextSend = now + CruiseRules.RepeatEvery;
        PeerEvents.Send(PeerEvents.Cruise, data, _ship ? _ship.transform.position : Vector3.zero, Quaternion.identity);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Others.TryGetValue(sender, out Other other);
        if (!CruiseRules.IsOn(data))
        {
            if (other != null)
            {
                Others.Remove(sender);
                NitroxBridge.ShowEngine(other.Ship, false);
                Note(other.Ship, CruiseRules.Text(CruiseRules.EndOf(data), mine: false));
            }
            return;
        }

        // It only works while they are aboard, so their ship is the one.
        object friend = NitroxBridge.FindRemote(sender);
        SubRoot ship = NitroxBridge.SubRootOf(friend);
        if (!ship || !ship.isCyclops)
        {
            return;
        }
        if (other == null || other.Ship != ship)
        {
            Others[sender] = other = new Other { Ship = ship };
            _nextShow = 0f;
            Note(ship, $"{NitroxBridge.NameOf(friend, sender)} set the cruise control.", "Another player set the cruise control.");
        }
        if (CruiseRules.IsSlowing(data) && !other.Slowing)
        {
            Note(ship, "Something is ahead, the ship slows down.");
        }
        other.Slowing = CruiseRules.IsSlowing(data);
        other.Until = Time.unscaledTime + CruiseRules.ForgetAfter;
    }

    /// <summary>Keeps the engine of their ships running here, until they say it is off or fall silent.</summary>
    private static void ShowOthers(float now)
    {
        foreach (KeyValuePair<ushort, Other> other in Others)
        {
            bool runs = other.Value.Ship && now < other.Value.Until;
            NitroxBridge.ShowEngine(other.Value.Ship, runs);
            if (!runs)
            {
                Forgotten.Add(other.Key);
            }
        }
        foreach (ushort player in Forgotten)
        {
            SubRoot ship = Others[player].Ship;
            Others.Remove(player);
            Note(ship, CruiseRules.Text(CruiseEnd.Switched, mine: false));
        }
        Forgotten.Clear();
    }

    private static void Note(SubRoot ship, string text, string logged = null)
    {
        if (text != null && ship && Player.main && Vector3.Distance(Player.main.transform.position, ship.transform.position) < NotesWithin)
        {
            GameMessages.Show(text, logged);
        }
    }
}
