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
/// The speed lever beside the wheel (see SpeedLever) is the same thing in another shape: it shows what this does, and
/// moving it sets this. With the lever there, a hand on the wheel or the stick only turns and lifts the ship. The speed
/// stays, until the stick is pushed the other way.
///
/// Nitrox only plays a friend's engine while they sit at the helm, so the others are told that it is on.
/// </summary>
internal static class ShipCruise
{
    private const float LockEvery = 0.25f;
    private const float ShowEvery = 0.5f;
    private const float NotesWithin = 60f; // Metres. Someone further off has no use for them.
    private const float FlankAlone = 3f;   // Seconds of flank speed after the pilot got up. The next one may be sitting down.
    private const float QuietAfterGiving = 8f; // Seconds in which nobody needs to hear that the cruise control changed hands.
    private const int LooksBehind = 24;    // Enough to see all the way behind the ship at once.

    private static ConfigEntry<bool> _enabled;

    // The ship this game steers, or nothing.
    private static bool _on;
    private static SubRoot _ship;
    private static SubControl _helm;
    private static Rigidbody _body;
    private static CrushDamage _hull;
    private static object _id;
    private static SeaAhead _ahead;
    private static SeaAround _behind; // Instead of the one before, while it goes astern.
    private static StuckWatch _stuck;
    private static readonly HelmStick Stick = new();
    private static readonly LeverStick Against = new();
    private static Vector3 _heading, _throttle;
    private static float _push, _depth, _tickedAt, _nextLock, _nextSend;
    private static float _turnedAt, _liftedAt, _satAt; // By hand, while the lever holds the speed.
    private static float _quietUntil;
    private static bool _slowing, _atHelm, _givenAway;
    private static CruiseEnd? _ended; // Noticed by one of the hooks. Tick then ends it.
    private static int _quietAutoMove;

    // Ships that other players have set.
    private sealed class Other
    {
        public SubRoot Ship;
        public float Until;
        public bool Slowing, Astern;
    }

    private static readonly Dictionary<ushort, Other> Others = new();
    private static readonly List<ushort> Forgotten = new();
    private static float _nextShow;

    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Cyclops", "CruiseControl", true,
            "At the helm, push the stick forward and click it (keyboard: hold W and press X, gamepad: stick and jump) to keep the Cyclops sailing while you walk around. It stops before it hits something. "
            + "Flank speed overheats the engine, so it only works with the speed lever, while somebody sits at the helm.");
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
        _quietUntil = 0f;
    }

    /// <summary>Ends it in this ship, if it is on in this game. Without it the water stops the ship.</summary>
    public static void Stop(SubRoot ship)
    {
        if (_on && ReferenceEquals(ship, _ship))
        {
            _ended ??= CruiseEnd.Switched;
        }
    }

    private static void Forget()
    {
        _on = _slowing = _givenAway = false;
        _ended = null;
        _throttle = Vector3.zero;
        _ship = null;
        _helm = null;
        _body = null;
        _hull = null;
        _id = null;
        _ahead = null;
        _behind = null;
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
        LeaveFlank(now);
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
            TellOthers(CruiseRules.PackOn(_slowing, Astern), now);
        }
    }

    private static bool Astern => _push < 0f;
    private static float Clear => Astern ? _behind.Clear : _ahead.Clear;
    private static bool Unknown => Astern ? _behind.Unknown : _ahead.Unknown;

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
        if (!CruiseRules.PushedForward(stick))
        {
            return;
        }
        // The lever has no place for half a push.
        if (Start(Player.main.currentSub, SpeedLever.On ? 1f : CruiseRules.Held(stick), now) is CruiseRefusal why)
        {
            string text = CruiseRules.Text(why, lever: false);
            if (text != null)
            {
                GameMessages.Show(text);
            }
            return;
        }
        // On a monitor nobody can take hold of the lever. With it, only steering backwards ends this.
        GameMessages.Show(!SpeedLever.On ? "Cruise control on. Steer, or press the same button at the helm, to end it."
            : Hooks.SubmersedVr ? "Cruise control on. Pull the speed lever back, or press the same button at the helm, to end it."
            : "Cruise control on. Steer backwards, or press the same button at the helm, to end it.");
        Haptics.Buzz(Haptics.Hand.Left, 0.06f, 60f, 0.5f);
    }

    /// <summary>Sets the ship going the way it points now. Says why not when it can't, and then nothing has changed.</summary>
    /// <param name="push">From 1 for full ahead to -1 for full astern.</param>
    /// <param name="mode">The motor mode it is about to get, or -1 when that stays as it is.</param>
    /// <param name="sits">You are about to sit down at the helm, so flank speed is fine.</param>
    private static CruiseRefusal? Start(SubRoot ship, float push, float now, int mode = -1, bool sits = false)
    {
        var helm = ship ? ship.GetComponent<SubControl>() : null;
        var body = ship ? ship.GetComponent<Rigidbody>() : null;
        if (!helm || !body || !ship.subAxis || ship.subDestroyed)
        {
            return CruiseRefusal.Quiet;
        }
        if (!helm.cyclopsMotorMode.engineOn || helm.powerRelay.GetPowerStatus() == PowerSystem.Status.Offline)
        {
            return CruiseRefusal.NoPower;
        }
        if ((mode < 0 ? AtFlank(helm) : mode == (int)CyclopsMotorMode.CyclopsMotorModes.Flank) && !(SpeedLever.On && (sits || AtTheHelm(ship))))
        {
            return CruiseRefusal.Flank;
        }
        object id = NitroxBridge.SharedId(ship);
        if (!NitroxBridge.Moves(id))
        {
            return CruiseRefusal.NotOurs;
        }
        var hull = ship.GetComponent<CrushDamage>();
        if (hull && hull.GetCanTakeCrushDamage() && !CruiseRules.DeepEnough(hull.GetDepth(), -body.velocity.y, hull.crushDepth))
        {
            return CruiseRefusal.Deep;
        }
        bool astern = push < 0f;
        SeaAhead ahead = astern ? null : new SeaAhead(ship);
        SeaAround behind = astern ? LookBehind(ship, now) : null;
        if ((astern ? behind.Clear : ahead.Clear) <= (astern ? CruiseRules.AsternArrived : CruiseRules.Arrived))
        {
            return (astern ? behind.Unknown : ahead.Unknown) ? CruiseRefusal.Unseen : CruiseRefusal.Blocked;
        }

        Forget();
        _ship = ship;
        _helm = helm;
        _body = body;
        _hull = hull;
        _id = id;
        _ahead = ahead;
        _behind = behind;
        _stuck = new StuckWatch();
        Stick.Restart();
        Against.Restart();
        _push = push;
        _heading = Flat(ship.subAxis.forward);
        _depth = ship.transform.position.y;
        _turnedAt = _liftedAt = -100f;
        _tickedAt = _satAt = now;
        _nextLock = now + LockEvery;
        _atHelm = AtTheHelm(ship);
        _on = true;
        Steer(now);
        TellOthers(CruiseRules.PackOn(false, Astern), now);
        return null;
    }

    private static Vector3 Flat(Vector3 way) => Vector3.ProjectOnPlane(way, Vector3.up).normalized;

    /// <summary>All of it at once, so it is never set towards a wall. After that a little each frame is enough.</summary>
    private static SeaAround LookBehind(SubRoot ship, float now)
    {
        var behind = new SeaAround(ship, OutsideWay.Astern);
        for (int i = 0; i < LooksBehind && !behind.Looked; i++)
        {
            behind.Tick(now);
        }
        return behind;
    }

    /// <summary>
    /// At flank speed the engine heats up for as long as it pushes. After a quarter of a minute it starts to set the
    /// engine room on fire, again and again, and with nobody at the helm nobody would slow down.
    /// </summary>
    private static bool AtFlank(SubControl helm) => helm.cyclopsMotorMode.cyclopsMotorMode == CyclopsMotorMode.CyclopsMotorModes.Flank;

    private static bool AtTheHelm(SubRoot ship) => HelmControls.Steering() == ship;

    // ---------- The speed lever ----------

    /// <summary>What the lever of this ship shows: what this game or another one makes the ship do.</summary>
    public static SpeedOrder Order(SubRoot ship, CyclopsMotorMode motor)
    {
        bool on = _on && _ship == ship, astern = on && Astern;
        if (!on)
        {
            foreach (KeyValuePair<ushort, Other> other in Others)
            {
                if (other.Value.Ship == ship)
                {
                    on = true;
                    astern = other.Value.Astern;
                }
            }
        }
        return LeverRules.Shown(on, astern, (int)motor.cyclopsMotorMode);
    }

    /// <summary>
    /// Somebody aboard moved the lever, and this game moves the ship. Says why not when it can't be done. A ship that can't
    /// go the other way stops, because that much was asked for in any case.
    /// </summary>
    public static CruiseRefusal? Give(SubRoot ship, SpeedOrder order)
    {
        if (!_enabled.Value || !SpeedLever.On)
        {
            return CruiseRefusal.Off;
        }
        bool going = _on && _ship == ship;
        if (order == SpeedOrder.Stop)
        {
            if (going)
            {
                End(CruiseEnd.Switched, quietly: true);
            }
            return null;
        }
        var helm = ship.GetComponent<SubControl>();
        if (!helm)
        {
            return CruiseRefusal.Quiet;
        }
        if (order == SpeedOrder.Flank && !AtTheHelm(ship))
        {
            return CruiseRefusal.Flank;
        }
        if (order == SpeedOrder.Flank && !AtFlank(helm) && EngineCooling.Heat(ship) > LeverRules.CoolAgain)
        {
            return CruiseRefusal.TooHot;
        }
        int was = (int)helm.cyclopsMotorMode.cyclopsMotorMode, mode = LeverRules.ModeFor(order, was);
        if (!going || Astern != (order == SpeedOrder.Astern))
        {
            CruiseRefusal? why = Start(ship, order == SpeedOrder.Astern ? -CruiseRules.AsternPush : 1f, Time.unscaledTime, mode);
            if (why != null)
            {
                if (going)
                {
                    End(CruiseEnd.Switched, quietly: true);
                }
                return why;
            }
        }
        if (mode >= 0 && mode != was)
        {
            SetMode(ship, helm, mode);
        }
        return null;
    }

    /// <summary>
    /// What the game's own three buttons do, and what Nitrox does after a press. The buttons themselves only work for
    /// whoever sits at the helm.
    /// </summary>
    private static void SetMode(SubRoot ship, SubControl helm, int mode)
    {
        var wanted = (CyclopsMotorMode.CyclopsMotorModes)mode;
        var button = ship.GetComponentInChildren<CyclopsMotorModeButton>(true);
        if (button && button.transform.parent)
        {
            button.transform.parent.BroadcastMessage("SetCyclopsMotorMode", wanted, SendMessageOptions.DontRequireReceiver);
        }
        if (helm.cyclopsMotorMode.cyclopsMotorMode != wanted)
        {
            helm.cyclopsMotorMode.ChangeCyclopsMotorMode(wanted);
        }
        if (NitroxBridge.SharedId(ship) is object id)
        {
            NitroxBridge.ShareShip(id);
        }
    }

    /// <summary>
    /// With the lever the ship can be set to flank speed, but only while somebody sits there and the engine takes it. A
    /// friend who sprays the engine with an extinguisher keeps it going (see EngineCooling).
    /// </summary>
    private static void LeaveFlank(float now)
    {
        if (!_ship || !_helm || !SpeedLever.On || !AtFlank(_helm))
        {
            _satAt = now;
            return;
        }
        if (AtTheHelm(_ship))
        {
            _satAt = now;
        }
        bool hot = EngineCooling.Heat(_ship) > LeverRules.TooHot;
        if (hot || now - _satAt > FlankAlone)
        {
            SetMode(_ship, _helm, (int)CyclopsMotorMode.CyclopsMotorModes.Standard);
            GameMessages.Show(hot ? "The engine is too hot: the speed lever drops to Standard."
                : "Nobody is at the helm: the speed lever drops to Standard.");
        }
    }

    // ---------- Somebody else takes the wheel ----------

    /// <summary>Whether this game keeps the ship going by itself.</summary>
    public static bool Keeps(SubRoot ship) => _on && _ship == ship;

    /// <summary>
    /// You give the wheel to a friend. The ship goes on by itself until their game moves it: as it was set, or else the way
    /// you push it now. Nothing when it isn't going anywhere.
    /// </summary>
    /// <param name="seated">You are still at the helm, so your stick drives the ship and not you.</param>
    public static Course LetGo(SubRoot ship, bool seated)
    {
        float now = Time.unscaledTime;
        if (!_on && seated && _enabled.Value && CruiseRules.PushedForward(GameInput.GetMoveDirection().z))
        {
            Start(ship, 1f, now);
        }
        if (!Keeps(ship))
        {
            return default;
        }
        _givenAway = true;
        _quietUntil = now + QuietAfterGiving;
        return new Course { Push = _push, Depth = _depth, Heading = _heading };
    }

    /// <summary>The wheel no longer changes hands.</summary>
    /// <param name="stop">Nobody sat down, and the ship only went on by itself for whoever would.</param>
    public static void Settle(bool stop)
    {
        if (_on && _givenAway && stop)
        {
            End(CruiseEnd.Switched);
        }
        _givenAway = false;
    }

    /// <summary>
    /// The ship is yours now, and goes on as your friend had it. False when it can't. On a monitor you only sit a second
    /// later. Until Settle says that you do, it counts as on its way to you.
    /// </summary>
    public static bool TakeOver(SubRoot ship, Course course)
    {
        if (_on || !_enabled.Value || Start(ship, course.Push, Time.unscaledTime, sits: true) != null)
        {
            return false;
        }
        _givenAway = true;
        _quietUntil = Time.unscaledTime + QuietAfterGiving;
        Vector3 heading = Flat(course.Heading);
        _heading = heading.sqrMagnitude > 0.5f ? heading : _heading;
        _depth = Mathf.Clamp(course.Depth, _depth - 5f, _depth + 5f);
        return true;
    }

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
        if (AtFlank(_helm) && !SpeedLever.On)
        {
            return CruiseEnd.Flank;
        }
        if (now >= _nextLock)
        {
            _nextLock = now + LockEvery;
            if (!NitroxBridge.Moves(_id))
            {
                return _givenAway ? CruiseEnd.Quiet : CruiseEnd.HelmTaken;
            }
        }
        if (_hull && _hull.GetDepth() > _hull.crushDepth - CruiseRules.Deepest && _hull.GetCanTakeCrushDamage())
        {
            return CruiseEnd.Deep;
        }
        float speed = _body.velocity.magnitude;
        if (Clear <= (Astern ? CruiseRules.AsternArrived : CruiseRules.Arrived) && speed < CruiseRules.SlowEnough)
        {
            return Astern ? Unknown ? CruiseEnd.UnseenAstern : CruiseEnd.BlockedAstern : Unknown ? CruiseEnd.Unseen : CruiseEnd.Blocked;
        }
        return _stuck.Update(now, Mathf.Abs(_throttle.z), speed) ? CruiseEnd.Stuck : null;
    }

    private static void Steer(float now)
    {
        Vector3 forward = _ship.subAxis.forward, velocity = _body.velocity;
        // All of this counts along the way it goes, also astern.
        float way = Astern ? -1f : 1f, held = Mathf.Abs(_push), speed = Vector3.Dot(velocity, forward) * way;
        if (Astern)
        {
            _behind.Tick(now);
        }
        else
        {
            _ahead.Tick(speed, Time.deltaTime, now);
        }
        FollowTheHand(now, forward, velocity);

        float allowed = CruiseRules.AllowedSpeed(Clear, Astern ? CruiseRules.AsternStopAt : CruiseRules.StopAt);
        float push = _helm.BaseForwardAccel * _helm.accelScale;
        float ahead = CruiseRules.Forward(held, speed, allowed, push);
        float off = Mathf.Atan2(Vector3.Dot(Vector3.Cross(forward, _heading), Vector3.up), Vector3.Dot(forward, _heading));
        _throttle = new Vector3(
            CruiseRules.Turn(off, _helm.BaseTurningTorque * _helm.turnScale),
            CruiseRules.Rise(_depth - _ship.transform.position.y, velocity.y, _helm.BaseVerticalAccel * _helm.accelScale),
            ahead * way);

        if (!_slowing && ahead < held * 0.5f && speed > CruiseRules.SlowEnough)
        {
            _slowing = true;
            GameMessages.Show(SlowsText(Astern));
            TellOthers(CruiseRules.PackOn(true, Astern), now);
        }
        else if (_slowing && float.IsInfinity(allowed))
        {
            _slowing = false; // Open water again.
        }
    }

    private static string SlowsText(bool astern) =>
        astern ? "Something is behind, the ship slows down." : "Something is ahead, the ship slows down.";

    /// <summary>With the lever a hand may turn and lift the ship all the time. Where that ends is its new heading and depth.</summary>
    private static void FollowTheHand(float now, Vector3 forward, Vector3 velocity)
    {
        if (LeverRules.Swings(now - _turnedAt, _body.angularVelocity.y, 0.03f))
        {
            _heading = Flat(forward);
        }
        else
        {
            _turnedAt = -100f; // Whatever turns it from now on is no longer that hand.
        }
        if (LeverRules.Swings(now - _liftedAt, velocity.y, 0.15f))
        {
            _depth = _ship.transform.position.y;
        }
        else
        {
            _liftedAt = -100f;
        }
    }

    /// <param name="quietly">Somebody pulled the lever, so they know.</param>
    private static void End(CruiseEnd why, bool quietly = false)
    {
        Forget();
        TellOthers(CruiseRules.PackOff(why), Time.unscaledTime);
        string text = quietly ? null : CruiseRules.Text(why, mine: true);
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
            Vector3 wanted = _throttle;
            if (__instance.controlMode != SubControl.Mode.DirectInput || HelmControls.Typing())
            {
                Stick.Restart(); // The game also steers by the letters you type in the chat.
                Against.Restart();
            }
            else if (SpeedLever.On ? Against.TakesOver(___throttle.z, Astern) : Stick.TakesOver(___throttle, HelmWheel.IsHeld))
            {
                _ended = CruiseEnd.Steered;
                return;
            }
            else if (SpeedLever.On)
            {
                SteerByHand(___throttle, ref wanted);
            }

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

    private static void SteerByHand(Vector3 stick, ref Vector3 wanted)
    {
        if (LeverRules.Steers(stick.x))
        {
            wanted.x = stick.x;
            _turnedAt = Time.unscaledTime;
        }
        if (LeverRules.Steers(stick.y))
        {
            wanted.y = stick.y;
            _liftedAt = Time.unscaledTime;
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

    /// <summary>You moved the lever yourself, or the wheel is changing hands. Then what the others do is no news.</summary>
    private static bool Expected => SpeedLever.Asked || Time.unscaledTime < _quietUntil;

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
                if (!Expected)
                {
                    Note(other.Ship, CruiseRules.Text(CruiseRules.EndOf(data), mine: false));
                }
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
            if (!Expected)
            {
                Note(ship, $"{NitroxBridge.NameOf(friend, sender)} set the cruise control.", "Another player set the cruise control.");
            }
        }
        other.Astern = CruiseRules.IsAstern(data);
        if (CruiseRules.IsSlowing(data) && !other.Slowing)
        {
            Note(ship, SlowsText(other.Astern));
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
