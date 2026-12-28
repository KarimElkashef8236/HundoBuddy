using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Cyclops's steering wheel, by hand.
///
/// In VR the ship was steered with the thumbstick while the wheel turned by itself, and closing your hands made the
/// ship rise or dive. Now a grip that closes near the wheel takes hold of it, with one hand or both. Turning it turns
/// the ship, pulling it rises and pushing it dives. A hand that hits the middle sounds the horn.
///
/// The game reads the stick once, at the start of SubControl.Update. For that one call the wheel's own numbers are put
/// in its place, and put back afterwards whatever happens. So power use, engine sound, speed and everything Nitrox
/// sends are the game's own, and a friend without HundoBuddy sees the wheel turn as always.
///
/// See HelmWheelShape for the sums, HelmWheelGrip for who has the wheel, HelmWheelHands for your hands on it, and
/// RemoteVrHands for a friend's.
/// </summary>
internal static class HelmWheel
{
    private const int MaxFailures = 5;
    private const float ShownPerTurn = 90f / HelmWheelShape.FullTurn; // The game counts a full turn as 90.
    private const float TiltSpeed = 360f;                             // Of the drawn wheel, in the game's own degrees.
    private const float FastestHand = 6f;                             // Metres per second, seen from the ship.

    private sealed class Helm
    {
        public PilotingChair Chair;
        public SubControl Control;
        public SubRoot Sub;
        public Transform Ship, Wheel;
        public CyclopsExternalCams Cameras;
        public CyclopsHornButton Horn;
        public bool Fits;
        public bool WasHeld;
        public int LastFrame;
        public readonly WheelGrip[] Grips = { new(), new() };
        public readonly HornSlap[] Slaps = { new(), new() };
        public readonly WheelTurn Turn = new();
        public readonly float[] Spots = new float[2];
        public readonly Vector3[] Palms = new Vector3[2]; // Where they were, in the ship's axes.
    }

    private static ConfigEntry<bool> _grabWheel, _pushPull, _pushHorn;
    private static AccessTools.FieldRef<Vector3> _stick;
    private static Helm _helm; // Null while you don't sit at one.
    private static int _failures;

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        _grabWheel = config.Bind("Cyclops", "GrabWheel", true,
            "VR: at the Cyclops's helm, close your grip near the wheel to hold it, with one hand or both, and turn it to steer. " +
            "The thumbstick still drives forward and back, and steers while nobody holds the wheel.");
        _pushPull = config.Bind("Cyclops", "WheelPushPull", true,
            "VR: while you hold the Cyclops's wheel, pull it towards you to rise and push it away to dive.");
        _pushHorn = config.Bind("Cyclops", "PushHorn", true,
            "VR: hit the middle of the Cyclops's wheel with your hand to sound the horn.");
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        // Also without VR: you can see how a friend in VR holds the wheel.
        PeerEvents.Listen(PeerEvents.WheelHands, OnWheelHands);
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "SubControl", "Update", typeof(HelmWheel), prefix: nameof(Update_Prefix), finalizer: nameof(Update_Finalizer));
            Hooks.Add(Hooks.Game, "SubControl", "UpdateAnimation", typeof(HelmWheel), postfix: nameof(UpdateAnimation_Postfix));
            HelmWheelHands.Register();
            HandSync.PeerFound += TellWhereYouHold;
        }
    }

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        // You are away from the helm because the whole ship is gone, so nothing else notices.
        if (_helm != null && (Time.frameCount - _helm.LastFrame > 2 || !_helm.Chair))
        {
            Leave();
        }
    }

    /// <summary>Called when a multiplayer session ends, before the next Tick.</summary>
    public static void Reset() => Leave();

    /// <summary>Whether this hand has the wheel.</summary>
    internal static bool IsHolding(bool left) => _helm != null && _helm.Grips[left ? 0 : 1].Holding;

    /// <summary>Whether any hand has the wheel.</summary>
    internal static bool IsHeld => IsHolding(true) || IsHolding(false);

    /// <summary>What it means when this hand's trigger goes down now.</summary>
    internal static TriggerUse Trigger(bool left) =>
        _helm == null ? TriggerUse.Press : _helm.Grips[left ? 0 : 1].Trigger(Time.unscaledTime);

    /// <summary>The wheel at the helm where you sit. Null anywhere else.</summary>
    internal static Transform WheelBone => _helm?.Wheel;

    private static void Leave()
    {
        _helm = null;
        HelmWheelHands.Reset();
    }

    // ---------- Steering ----------

    // Prefix on SubControl.Update(). __state is what the stick said, when that was replaced.
    public static void Update_Prefix(SubControl __instance, out Vector3? __state)
    {
        __state = null;
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            if (!SitDown(__instance))
            {
                return;
            }
            Step();
            WheelGrip left = _helm.Grips[0], right = _helm.Grips[1];
            if (left.Claimed || right.Claimed)
            {
                float buttons = WheelGrip.Buttons(HelmWheelInput.Up(0), HelmWheelInput.Down(0), left.Claimed || HandDesk.Claims(0),
                    HelmWheelInput.Up(1), HelmWheelInput.Down(1), right.Claimed || HandDesk.Claims(1));
                buttons = Mathf.Clamp(buttons + ButtonReferee.Lift(Player.main), -1f, 1f);
                ref Vector3 stick = ref Stick();
                __state = stick;
                stick = HelmWheelShape.Drive(stick, GameInput.IsPrimaryDeviceGamepad(), buttons,
                    _helm.Turn.Hands > 0, HelmWheelShape.Steer(_helm.Turn.Turned), _helm.Turn.Lift);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // Also runs when the game's own code, or anybody else's patch, throws.
    public static void Update_Finalizer(Vector3? __state)
    {
        if (__state.HasValue)
        {
            Stick() = __state.Value;
        }
    }

    // What the game last read from the stick and the up and down buttons.
    private static ref Vector3 Stick()
    {
        _stick ??= AccessTools.StaticFieldRefAccess<Vector3>(AccessTools.Field(typeof(GameInput), "moveDirection"));
        return ref _stick();
    }

    private static void Failed(Exception e)
    {
        Leave();
        Plugin.LogOnce("helm-wheel", $"Something went wrong with holding the Cyclops's wheel. It turns itself off if this keeps happening; the stick always works. {e}");
        if (++_failures > MaxFailures)
        {
            Plugin.Log.LogWarning("Holding the Cyclops's wheel is off after repeated errors. The stick still steers.");
        }
    }

    /// <summary>Whether you sit at this ship's helm. Looks at the ship once, when you sit down.</summary>
    private static bool SitDown(SubControl control)
    {
        Player player = Player.main;
        PilotingChair chair = player && player.GetMode() == Player.Mode.Piloting ? player.GetPilotingChair() : null;
        if (!chair || !chair.subRoot || chair.subRoot.gameObject != control.gameObject)
        {
            if (_helm != null && ReferenceEquals(_helm.Control, control))
            {
                Leave(); // You got up.
            }
            return false;
        }
        if (_helm == null || !ReferenceEquals(_helm.Chair, chair))
        {
            Leave();
            _helm = LookAt(chair, control);
        }
        _helm.LastFrame = Time.frameCount;
        return true;
    }

    private static Helm LookAt(PilotingChair chair, SubControl control)
    {
        var helm = new Helm { Chair = chair, Control = control, Sub = chair.subRoot, Ship = chair.subRoot.transform };
        Transform left = chair.leftHandPlug, right = chair.rightHandPlug;
        helm.Wheel = left ? left.parent : null;
        helm.Fits = helm.Wheel && right && right.parent == helm.Wheel
            && HelmWheelShape.Fits(helm.Ship.InverseTransformPoint(helm.Wheel.position), left.localPosition, right.localPosition);
        if (!helm.Fits)
        {
            Plugin.LogOnce("helm-shape", "This Cyclops's wheel isn't where the game normally has it, maybe because of another mod, so you can't take hold of it. The stick still steers.");
        }
        helm.Cameras = helm.Sub.GetComponentInChildren<CyclopsExternalCams>(true);
        CyclopsHelmHUDManager display = helm.Sub.GetComponentInChildren<CyclopsHelmHUDManager>(true);
        helm.Horn = display && display.hornObject ? display.hornObject.GetComponentInChildren<CyclopsHornButton>(true) : null;
        return helm;
    }

    /// <summary>False when your hands are busy with something else, or shouldn't do anything.</summary>
    private static bool HandsMatter(Player player, CyclopsExternalCams cameras)
    {
        PDA pda = player.GetPDA();
        return player.IsAlive() && !WaitScreen.IsWaiting
            && !(pda && pda.isInUse)
            && !(cameras && cameras.GetActive())
            // Off while any menu is open.
            && AvatarInputHandler.main && AvatarInputHandler.main.gameObject.activeInHierarchy;
    }

    // Once per frame: who has the wheel, and where it is.
    private static void Step()
    {
        float now = Time.unscaledTime;
        bool matter = _helm.Fits && !_helm.Sub.subDestroyed && HandsMatter(Player.main, _helm.Cameras);
        bool canGrab = _helm.Fits && _grabWheel.Value && HelmWheelInput.Ready();
        WheelTurn turn = _helm.Turn;
        for (int hand = 0; hand < 2; hand++)
        {
            WheelGrip grip = _helm.Grips[hand];
            bool tracked = HelmWheelHands.IsTracked(hand, now);
            bool there = HelmWheelHands.TryWrist(hand, out Vector3 wrist, out Quaternion wristWay) && tracked && matter;
            Vector3 palm = there ? _helm.Ship.InverseTransformPoint(wrist + wristWay * HelmWheelHands.Palm(hand)) : default;
            RimPlace place = there ? HelmWheelShape.Place(palm) : default;
            // The seat was moved, or the view was made to face the bow, here or with the headset's own button.
            bool jumped = HelmSeat.Shifting || HelmWheelShape.Jumped(_helm.Palms[hand], palm, FastestHand, Time.unscaledDeltaTime);
            _helm.Palms[hand] = palm;
            float turned = turn.Hands > 0 ? turn.Turned : ShownTurn();

            bool had = grip.Holding;
            bool took = grip.Step(canGrab && HelmWheelInput.Closed(hand), canGrab && there && !HandDesk.Busy(hand) && HelmWheelShape.Near(place, turned),
                there && !HelmWheelShape.Lost(place, _helm.Spots[hand], turned), now);
            if (took)
            {
                TakeHold(hand, place, turned, wristWay);
            }
            else if (grip.Holding && jumped)
            {
                turn.CarryOn(hand, place);
            }
            else if (grip.Holding)
            {
                turn.Move(hand, place);
            }
            else if (had)
            {
                turn.LetGo(hand);
                HelmWheelHands.TakeOffWheel(hand);
            }

            if (_helm.Slaps[hand].Step(place, there && _pushHorn.Value && !grip.Claimed && !HelmSeat.Shifting, Time.deltaTime))
            {
                Honk(hand);
            }
        }
        Feel(turn.Step(_pushPull.Value, Time.deltaTime));
    }

    private static void TakeHold(int hand, RimPlace place, float turned, Quaternion wristWay)
    {
        float spot = HelmWheelShape.Spot(HelmWheelShape.Angle(place.Across, place.Up) - turned);
        _helm.Spots[hand] = spot;
        _helm.Turn.Take(hand, place, turned);

        Transform plug = hand == 0 ? _helm.Chair.leftHandPlug : _helm.Chair.rightHandPlug;
        HelmWheelShape.Hold(spot, plug.localPosition, plug.localRotation, Quaternion.Inverse(_helm.Wheel.rotation) * wristWay,
            HelmWheelHands.Palm(hand), out Vector3 position, out Quaternion rotation);
        HelmWheelHands.PutOnWheel(hand, position, rotation);
        Haptics.Buzz((Haptics.Hand)hand, 0.04f, 120f, 0.8f);
        TellWhereYouHold(hand);
    }

    private static void Feel(WheelTurn.Feel feel)
    {
        if (feel == WheelTurn.Feel.Nothing)
        {
            return;
        }
        Haptics.Hand hand = _helm.Turn.Hands > 1 ? Haptics.Hand.Both : _helm.Grips[0].Holding ? Haptics.Hand.Left : Haptics.Hand.Right;
        if ((feel & WheelTurn.Feel.Stop) != 0)
        {
            Haptics.Buzz(hand, 0.1f, 50f, 1f);
        }
        else if ((feel & WheelTurn.Feel.Lift) != 0)
        {
            Haptics.Buzz(hand, 0.05f, 60f, 0.4f);
        }
        else
        {
            Haptics.Buzz(hand, 0.02f, 150f, (feel & WheelTurn.Feel.Middle) != 0 ? 0.45f : 0.2f);
        }
    }

    private static void Honk(int hand)
    {
        // Only you, at the helm, have this button, and Nitrox plays its sound for everyone.
        if (_helm.Horn && _helm.Horn.isActiveAndEnabled)
        {
            _helm.Horn.OnPress();
            Haptics.Buzz((Haptics.Hand)hand, 0.12f, 70f, 0.9f);
        }
    }

    // ---------- The wheel you see ----------

    // Postfix on SubControl.UpdateAnimation(). The game lets the drawn wheel follow the stick slowly. A wheel in your
    // hands goes where they go, also with the engine off, and starts swinging back from there when you let go.
    //
    // Nitrox sends ___steeringWheelYaw to the others, and their games show side thrusters running as soon as it isn't
    // zero. No hand is that steady, so while you hold the wheel it only says how much the ship really steers.
    public static void UpdateAnimation_Postfix(SubControl __instance, ref float ___steeringWheelYaw, ref float ___steeringWheelPitch)
    {
        if (_helm == null || !ReferenceEquals(__instance, _helm.Control) || (_helm.Turn.Hands == 0 && !_helm.WasHeld))
        {
            return;
        }
        try
        {
            bool held = _helm.WasHeld = _helm.Turn.Hands > 0;
            float yaw = _helm.Turn.Turned * ShownPerTurn;
            float steers = __instance.appliedThrottle ? HelmWheelShape.Steer(_helm.Turn.Turned) * 90f : 0f;
            ___steeringWheelYaw = held ? steers : yaw;
            ___steeringWheelPitch = Mathf.MoveTowards(___steeringWheelPitch, _helm.Turn.Lift * 90f, TiltSpeed * Time.deltaTime);
            if (__instance.mainAnimator)
            {
                __instance.mainAnimator.SetFloat(AnimatorHashID.view_yaw, yaw);
                __instance.mainAnimator.SetFloat(AnimatorHashID.view_pitch, ___steeringWheelPitch);
                Player.main.playerAnimator.SetFloat(AnimatorHashID.cyclops_yaw, yaw);
                Player.main.playerAnimator.SetFloat(AnimatorHashID.cyclops_pitch, ___steeringWheelPitch);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // How far the wheel is turned as it is drawn.
    private static float ShownTurn() =>
        _helm.Fits ? HelmWheelShape.Shown(_helm.Wheel.InverseTransformDirection(_helm.Ship.right)) : 0f;

    /// <summary>After the animations: turns the drawn wheel to exactly where your hands have it.</summary>
    internal static void TurnDrawnWheel()
    {
        if (_helm != null && _helm.Turn.Hands > 0)
        {
            _helm.Wheel.rotation *= HelmWheelShape.Turn(_helm.Turn.Turned - ShownTurn());
        }
    }

    // ---------- What your friends see ----------

    /// <summary>
    /// Your hands while you sit at the helm, seen from the seat, for the others' picture of you. A hand on the wheel is
    /// left out: it stays on the wheel there too. False when there is nothing to show, and then both are on the wheel.
    /// </summary>
    internal static bool TryCapture(Player player, ref HandPose pose)
    {
        if (_helm == null || !_helm.Chair || !_helm.Chair.sittingPosition || !HandsMatter(player, _helm.Cameras))
        {
            return false;
        }
        Transform seat = _helm.Chair.sittingPosition;
        Quaternion toSeat = Quaternion.Inverse(seat.rotation);
        float now = Time.unscaledTime;
        if (TryFreeHand(0, now, out Vector3 at, out Quaternion way))
        {
            at = toSeat * (at - seat.position);
            way = toSeat * way;
            pose.Lx = at.x; pose.Ly = at.y; pose.Lz = at.z;
            pose.Lqx = way.x; pose.Lqy = way.y; pose.Lqz = way.z; pose.Lqw = way.w;
            if (at.magnitude < 2f) pose.Flags |= HandCodec.FlagLeft;
        }
        if (TryFreeHand(1, now, out at, out way))
        {
            at = toSeat * (at - seat.position);
            way = toSeat * way;
            pose.Rx = at.x; pose.Ry = at.y; pose.Rz = at.z;
            pose.Rqx = way.x; pose.Rqy = way.y; pose.Rqz = way.z; pose.Rqw = way.w;
            if (at.magnitude < 2f) pose.Flags |= HandCodec.FlagRight;
        }
        return pose.Flags != 0;
    }

    private static bool TryFreeHand(int hand, float now, out Vector3 position, out Quaternion rotation)
    {
        bool tracked = HelmWheelHands.IsTracked(hand, now);
        return HelmWheelHands.TryWrist(hand, out position, out rotation) && tracked && !_helm.Grips[hand].Holding;
    }

    // Someone with HundoBuddy joined while you hold the wheel.
    private static void TellWhereYouHold()
    {
        TellWhereYouHold(0);
        TellWhereYouHold(1);
    }

    private static void TellWhereYouHold(int hand)
    {
        if (Plugin.ShareMyHands.Value && HelmWheelHands.OnWheel(hand, out Vector3 position, out Quaternion rotation))
        {
            PeerEvents.Send(PeerEvents.WheelHands, (byte)hand, position, rotation);
        }
    }

    private static void OnWheelHands(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        // Without an avatar that shows hands there is nothing to do: the game's own place on the wheel is fine then.
        if (data <= 1 && HandSync.DrawnHands.TryGetValue(sender, out RemoteVrHands hands) && hands)
        {
            hands.HoldWheel(left: data == 0, position, rotation);
        }
    }
}
