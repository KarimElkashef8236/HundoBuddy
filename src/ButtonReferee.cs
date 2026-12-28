using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// One press, one meaning.
///
/// A Quest controller has few buttons, and SubmersedVR gives most of them two or three jobs: the grips are "up", "down"
/// and "run", A takes things and works the tool, a fist pulls the trigger. HundoBuddy lets you take hold of things with
/// the same grips. So reaching for a friend and closing your hand a moment too early swam you away from him, and taking
/// something with A also set off the tool.
///
/// This looks at every press before the game does and settles what it is for, once, when it goes down:
///
/// - On foot and in the water a grip is your hand and nothing else. The right stick is "up" and "down", also in a Prawn
///   Suit and at the helm. There, and in a Seamoth, a grip that holds nothing still is as well.
/// - The right trigger works the tool in that hand. With an empty hand it takes, opens or presses what you point at, as
///   the left trigger does.
/// - A trigger that is only part of a closing fist does nothing (see FistTrigger).
/// - A takes, opens or presses what you point at. When you point at nothing, it is the second function of your tool.
/// - B puts what you carry in your hands back into your bag. The next B puts your tool away.
/// - On a screen that isn't one of the game's targets, such as the one for a docked vehicle, both triggers and A press its
///   buttons, and the tool in your hand hears nothing of it.
///
/// SubmersedVR answers the game's questions about buttons itself. The hooks here come after it, and only ever take a
/// "yes" away, or repeat one that had to wait. When something goes wrong here, its answer stays as it is.
/// </summary>
internal static class ButtonReferee
{
    public enum UpAndDown
    {
        RightStick,
        Grips,
    }

    private const float FistTime = 0.5f; // Seconds in which the index finger follows the others.
    private const float ScreenReach = 3f; // Metres. The laser goes on for ten, also through walls, and the game opens no menu from farther away either.

    private static readonly HookGuard Guard = new("what the buttons mean");
    private static readonly FistTrigger[] Triggers = { new(), new() }; // Left and right.
    private static AccessTools.FieldRef<Vector3> _move;
    private static ConfigEntry<UpAndDown> _swim;
    private static int _tickedAt = -100, _oursAt = -100;
    private static bool _free;               // On foot or in the water, with nothing in front.
    private static PressOfA _a;
    private static bool _wasA, _wasB, _bIsOurs, _rightUses;
    private static readonly bool[] WasPulled = new bool[2], IsForScreen = new bool[2]; // The triggers, left and right.
    private static readonly PressOnScreen[] OnScreen = new PressOnScreen[3]; // The triggers and A, since they went down.
    private static AccessTools.FieldRef<GUIHand, float> _far;
    private static bool? _takesApart; // What the right stick does that is down now, with the habitat builder in your hand.
    private static bool _sank; // The right stick was down with a blueprint in front. Until it comes up, it takes nothing apart.
    private static float _squeezedFor;

    public static void Bind(ConfigFile config) => _swim = config.Bind("Controls", "SwimUpAndDown", UpAndDown.RightStick,
        "VR: how you swim up and down. RightStick: push the right stick up or down, and your grips are only your hands. "
        + "Grips: as SubmersedVR does it, right grip up and left grip down. Then a grip that closes on nothing swims you away.");

    public static void Register()
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        Hooks.Add(Hooks.Game, "GameInput", "GetButtonDown", typeof(ButtonReferee), postfix: nameof(Down_Postfix));
        Hooks.Add(Hooks.Game, "GameInput", "GetButtonHeld", typeof(ButtonReferee), postfix: nameof(Held_Postfix));
        Hooks.Add(Hooks.Game, "GameInput", "GetButtonUp", typeof(ButtonReferee), postfix: nameof(Up_Postfix));
        Hooks.Add(Hooks.Game, "GameInput", "UpdateMove", typeof(ButtonReferee), postfix: nameof(UpdateMove_Postfix));
        // After SubmersedVR's own, which turns you in steps.
        Hooks.Add(Hooks.Game, "GameInput", "GetLookDelta", typeof(ButtonReferee), postfix: nameof(Look_Postfix), priority: Priority.Last);
        Hooks.Add(Hooks.Submersed, "SubmersedVR.VRQuickSlots", "Activate", typeof(ButtonReferee), prefix: nameof(Wheel_Prefix));
    }

    /// <summary>Whether the grips are only hands, and the right stick is "up" and "down".</summary>
    public static bool StickSwims => Hooks.SubmersedVr && _swim.Value == UpAndDown.RightStick;

    /// <summary>
    /// The right trigger went down for the tool, but only now that it turned out not to be part of a fist. SteamVR said so
    /// a moment ago.
    /// </summary>
    public static bool RightTriggerComesLate => Runs && Triggers[1].GoesDown;

    /// <summary>
    /// Say it in every frame in which the laser is on something of HundoBuddy's that isn't one of the game's targets: a
    /// piece of a table game, or a dot on the sonar map.
    /// </summary>
    public static void PointsAtOurs() => _oursAt = Time.frameCount;

    /// <summary>Whether somebody has just said so. The game itself thinks then that you point at nothing.</summary>
    public static bool OnOurs => Time.frameCount - _oursAt <= 1;

    // When Tick has stopped for good, every press is the game's.
    private static bool Runs => Guard.On && Time.frameCount - _tickedAt <= 1;

    /// <summary>Called every frame, after the desk has followed the hands.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        Player player = Player.main;
        if (!player || !Inventory.main || !XRSettings.enabled || WaitScreen.IsWaiting || !HandDesk.CanRead)
        {
            _free = false;
            return;
        }
        PDA pda = player.GetPDA();
        bool usesPda = pda && pda.isInUse;
        _free = OnFoot(player) && HelmControls.HandsFree() && !usesPda && !HandDesk.HasBoth;
        float now = Time.unscaledTime;
        Follow(0, HelmInput.LeftTrigger, now);
        Follow(1, HelmInput.RightTrigger, now);
        SettleScreen(0, HelmInput.LeftTrigger);
        SettleScreen(1, HelmInput.RightTrigger);
        SettleB(); // Now, because InHand puts its things away in this frame, and then nobody carries anything any more.
        _tickedAt = Time.frameCount;
        if (_sank || Builder.inputHandlerActive)
        {
            GameInput.GetButtonHeld(GameInput.Button.Deconstruct); // For Settle. Nobody else asks while there is a blueprint.
        }
        if (Triggers[1].GoesUp)
        {
            PlayerTool tool = Inventory.main.GetHeldTool();
            if (tool)
            {
                tool.OnRightHandUp();
            }
        }
        TellAboutTheStick(player);
    }

    public static void Reset()
    {
        _tickedAt = -100;
        _free = _bIsOurs = _rightUses = _sank = false;
        _takesApart = null;
        IsForScreen[0] = IsForScreen[1] = false;
        OnScreen[0] = OnScreen[1] = OnScreen[2] = PressOnScreen.None;
        _a = PressOfA.Anything;
        _squeezedFor = 0f;
    }

    private static void Follow(int hand, HelmInput.Reading trigger, float now)
    {
        bool fist = false, mayClose = false;
        if (_free)
        {
            bool climbed = LadderSpot.Resting(now), closed = climbed && HelmWheelInput.Closed(hand);
            fist = HandDesk.IsFist(hand, now, FistTime) || ShipHands.IsFist(hand, now, FistTime) || closed
                || (hand == 1 && RightFist.Closed(now, FistTime));
            mayClose = HandDesk.MayClose(hand, now) || ShipHands.MayClose(hand, now) || (climbed && !closed)
                || (hand == 1 && RightFist.MayClose);
        }
        Triggers[hand].Step(trigger.Held(), fist, mayClose, now);
    }

    /// <summary>You walk, stand or swim, and nothing carries you.</summary>
    private static bool OnFoot(Player player) =>
        player.GetMode() == Player.Mode.Normal && !player.currentMountedVehicle && !player.cinematicModeActive && player.IsAlive();

    /// <summary>In the sea or a flooded cave, also with your head out of it. The game calls that walking, but the stick still takes you down.</summary>
    internal static bool Swims(Player player) =>
        player.IsSwimming() || (player.IsUnderwaterForSwimming() && !player.currentSub && !player.currentEscapePod);

    /// <summary>Whether a grip that holds nothing is a button now. In a menu it never is: two of them would open the developers' page.</summary>
    /// <remarks>
    /// Three things take the buttons from you and still let you move: the blueprint of something you build, the outside
    /// cameras, and a camera drone of the scanner room.
    /// </remarks>
    private static bool GripsAreButtons(Player player) => !player
        || (HelmControls.HandsFree() || Builder.inputHandlerActive ? !StickSwims || Drives(player)
            : (HelmCameras.Open && HelmControls.Steering()) || (uGUI_CameraDrone.main && uGUI_CameraDrone.main.GetCamera()));

    /// <summary>You sit at the helm, in a Seamoth or in a Prawn Suit, with no menu in front.</summary>
    private static bool Drives(Player player) => HelmControls.HandsFree()
        && (player.GetMode() is Player.Mode.Piloting or Player.Mode.LockedPiloting || player.currentMountedVehicle);

    /// <summary>
    /// What the right stick asks for at the helm and in a Prawn Suit: 1 is up, -1 is down. In a Seamoth it points the nose,
    /// and with the nose up its own "up" would push you backwards.
    /// </summary>
    internal static float Lift(Player player) =>
        Runs && StickSwims && Drives(player) && player.currentMountedVehicle is not SeaMoth
        && !PointerInput.Held() && !HelmInput.RightStickPressed() // Those move the seat.
            ? ButtonRules.Rise(HelmInput.RightStick()) : 0f;

    // ---------- What the game hears ----------

    // Postfixes on GameInput.GetButtonDown, GetButtonHeld and GetButtonUp. SubmersedVR has answered already.
    public static void Down_Postfix(GameInput.Button action, ref bool __result) => Settle(action, Moment.Down, ref __result);

    public static void Held_Postfix(GameInput.Button action, ref bool __result) => Settle(action, Moment.Held, ref __result);

    public static void Up_Postfix(GameInput.Button action, ref bool __result) => Settle(action, Moment.Up, ref __result);

    private enum Moment
    {
        Down,
        Held,
        Up,
    }

    private static void Settle(GameInput.Button action, Moment moment, ref bool result)
    {
        if (!Runs)
        {
            return;
        }
        try
        {
            switch (action)
            {
                case GameInput.Button.MoveUp:
                    result = result && GripsAreButtons(Player.main) && !HandDesk.Claims(1);
                    break;
                case GameInput.Button.MoveDown:
                    result = result && GripsAreButtons(Player.main) && !HandDesk.Claims(0);
                    break;
                case GameInput.Button.Sprint: // On foot, the stick runs when you push it all the way.
                    result = result && !StickSwims && HelmControls.HandsFree() && !HandDesk.Claims(0) && !HandDesk.Claims(1);
                    break;
                case GameInput.Button.LeftHand:
                    result = IsLeftHand(moment, result);
                    break;
                case GameInput.Button.RightHand:
                    SettleScreen(1, HelmInput.RightTrigger);
                    result = !IsForScreen[1]
                        && (moment == Moment.Down && Triggers[1].GoesDown ? _free : result && !Triggers[1].Hides(HelmInput.RightTrigger.Held()));
                    break;
                case GameInput.Button.UISubmit: // SteamVR has it on the right trigger and on A.
                    if (_free && HelmInput.A.Exists && HelmInput.RightTrigger.Exists)
                    {
                        SettleA();
                        SettleScreen(1, HelmInput.RightTrigger);
                        result = (Is(HelmInput.A, moment) && OnScreen[2] != PressOnScreen.Thing)
                            || (Says(1, HelmInput.RightTrigger, moment) && OnScreen[1] != PressOnScreen.Thing); // Not when it belongs to a fist.
                    }
                    SettleScreen(0, HelmInput.LeftTrigger);
                    result |= IsForScreen[0] && Says(0, HelmInput.LeftTrigger, moment);
                    break;
                case GameInput.Button.UICancel: // B and X. With no menu open, a screen would take them for a press as well.
                case GameInput.Button.UIClear:
                    result = result && !(_free && FPSInputModule.current && !FPSInputModule.current.lastGroup);
                    break;
                case GameInput.Button.AltTool:
                    SettleA();
                    result = result && _a != PressOfA.Use;
                    break;
                case GameInput.Button.Exit:
                    SettleB();
                    result = result && !_bIsOurs;
                    break;
                case GameInput.Button.Deconstruct: // The right stick, pulled down.
                    if (moment == Moment.Held)
                    {
                        _sank = result && (_sank || Builder.inputHandlerActive);
                    }
                    result = result && !_sank;
                    break;
                case GameInput.Button.Reload: // X. With Y held, the game opens a page for its developers.
                    result = result && !(moment == Moment.Down && HelmInput.Y.Held());
                    break;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>"Take, open or press what I point at": the left trigger, A, or the right trigger of an empty hand.</summary>
    /// <param name="said">What SubmersedVR says. It can't tell the trigger from A.</param>
    private static bool IsLeftHand(Moment moment, bool said)
    {
        SettleA();
        SettleScreen(0, HelmInput.LeftTrigger);
        SettleScreen(1, HelmInput.RightTrigger);
        if (!HelmInput.LeftTrigger.Exists || !HelmInput.A.Exists)
        {
            return said; // Other controllers, or another SubmersedVR: then nobody can tell the two apart.
        }
        bool leftUses = OnScreen[0] != PressOnScreen.Screen;
        bool left = Is(HelmInput.LeftTrigger, moment) && !Triggers[0].Hides(HelmInput.LeftTrigger.Held()) && leftUses;
        bool byA = Is(HelmInput.A, moment) && _a != PressOfA.Tool && OnScreen[2] != PressOnScreen.Screen;
        if ((said && (left || byA)) || (moment == Moment.Down && Triggers[0].GoesDown && _free && leftUses))
        {
            return true;
        }
        // This asks the game about the other button, so it comes back here for that one.
        switch (moment)
        {
            case Moment.Down:
                bool pulled = _free && GameInput.GetButtonDown(GameInput.Button.RightHand);
                if (pulled || !(HelmInput.RightTrigger.Held() || HelmInput.RightTrigger.Up())) // Whoever asks next still hears that it went up.
                {
                    _rightUses = pulled && RightHandUses();
                }
                return pulled && _rightUses;
            case Moment.Held:
                return _rightUses && GameInput.GetButtonHeld(GameInput.Button.RightHand);
            default:
                return _rightUses && GameInput.GetButtonUp(GameInput.Button.RightHand);
        }
    }

    private static bool Is(HelmInput.Reading button, Moment moment) =>
        moment == Moment.Down ? button.Down() : moment == Moment.Held ? button.Held() : button.Up();

    /// <summary>
    /// The right hand is empty and points at something. A cuddlefish does something else for each trigger, so that one is
    /// left alone.
    /// </summary>
    private static bool RightHandUses()
    {
        if (OnScreen[1] == PressOnScreen.Screen || Inventory.main.GetHeld() != null || HandDesk.Busy(1) || ShipHands.IsHolding(false) || InHand.Thing(1))
        {
            return false;
        }
        IHandTarget target = GlideMap.PointedAt(Player.main.guiHand);
        return target != null && target is not CuteFishHandTarget;
    }

    private static void SettleA()
    {
        bool held = HelmInput.A.Held();
        if (held && !_wasA)
        {
            PlayerTool tool = _free ? Inventory.main.GetHeldTool() : null;
            LooksAtScreen(out OnScreen[2]);
            bool points = tool && (OnOurs || GlideMap.PointedAt(Player.main.guiHand) != null
                || (OnScreen[2] != PressOnScreen.Thing && ScreenInReach()));
            _a = InPrawn(Player.main) ? PressOfA.Tool // The left trigger is that arm. A lets go of what a cannon holds.
                : tool is BuilderTool ? PressOfA.Anything // It has no second function, and builds with the button that takes things.
                : ButtonRules.ForA(_free, tool, points, tool is PropulsionCannonWeapon cannon && cannon.propulsionCannon.IsGrabbingObject());
        }
        _wasA = held;
    }

    /// <summary>Settles, when a trigger goes down, whether that is for the screen the laser is on. A press that waits for a fist goes down later.</summary>
    private static void SettleScreen(int hand, HelmInput.Reading trigger)
    {
        bool held = trigger.Held();
        if (Triggers[hand].GoesDown || (held && !WasPulled[hand]))
        {
            // The game itself lets the right one press a screen. What you point at comes first for the left one, as for a menu's sign.
            IsForScreen[hand] = LooksAtScreen(out OnScreen[hand]) && Triggers[hand].Says(held) && (hand == 1 ? Inventory.main.GetHeldTool()
                : OnScreen[0] != PressOnScreen.None || (!OnOurs && GlideMap.PointedAt(Player.main.guiHand) == null));
        }
        WasPulled[hand] = held;
    }

    /// <summary>
    /// Whether the laser is on a button of a screen that a press would reach, on foot and in the water. The buttons around
    /// the helm look like some, but they listen for "take, open or press" like everything else of the ship.
    /// </summary>
    private static bool LooksAtScreen(out PressOnScreen on)
    {
        on = PressOnScreen.None;
        if (!_free || !GlideMap.PointsAtScreen(out float far, out GameObject part) || part.GetComponentInParent<LeftHandButton>())
        {
            return false;
        }
        GUIHand hand = Player.main.guiHand;
        if (far > ScreenReach)
        {
            // It hears a press only when nothing else does: no thing before it, and no tool.
            on = OnOurs || hand.GetActiveTarget() || Inventory.main.GetHeldTool() ? PressOnScreen.Thing : PressOnScreen.None;
            return false;
        }
        _far ??= AccessTools.FieldRefAccess<GUIHand, float>("activeHitDistance");
        on = OnOurs ? PressOnScreen.Thing : ButtonRules.OnScreen(far, hand.GetActiveTarget() ? Mathf.Max(_far(hand), 0.01f) : 0f);
        return on != PressOnScreen.Thing;
    }

    /// <summary>Whether the laser is on a button of a menu, or on one of a screen that isn't too far away. The helm's count as well.</summary>
    internal static bool ScreenInReach() => GlideMap.PointsAtScreen(out float far, out _) && far <= ScreenReach;

    private static bool Says(int hand, HelmInput.Reading trigger, Moment moment) => moment switch
    {
        Moment.Down => Triggers[hand].Says(trigger.Down()),
        Moment.Held => Triggers[hand].Says(trigger.Held()),
        _ => Triggers[hand].SaysUp(trigger.Up()),
    };

    private static bool InPrawn(Player player) => HelmControls.HandsFree() && player.currentMountedVehicle is Exosuit;

    private static void SettleB()
    {
        bool held = HelmInput.B.Held();
        if (held && !_wasB)
        {
            _bIsOurs = _free && (InHand.Carries(0) || InHand.Carries(1));
        }
        _wasB = held;
    }

    // ---------- Moving ----------

    // Postfix on GameInput.UpdateMove(), which has just read the left stick, "up" and "down".
    public static void UpdateMove_Postfix()
    {
        if (!Runs || !StickSwims)
        {
            return;
        }
        try
        {
            Player player = Player.main;
            bool places = Builder.inputHandlerActive, swims = (_free || (places && OnFoot(player))) && Swims(player);
            float rise = swims ? SwimRise() : Lift(player);
            if (!swims && rise == 0f)
            {
                return;
            }
            _move ??= AccessTools.StaticFieldRefAccess<Vector3>(AccessTools.Field(typeof(GameInput), "moveDirection"));
            // In a vehicle the grips are up and down as well.
            _move().y = !swims ? Mathf.Clamp(_move().y + rise, -1f, 1f) : TakesApart(rise, places) ? 0f : rise;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>Up or down with the right stick while you swim. Not while it holds the wheel with your tools open.</summary>
    internal static float SwimRise() => Cockpits.WheelIsOpen ? 0f : ButtonRules.Rise(HelmInput.RightStick());

    /// <summary>
    /// With the habitat builder in your hand, "down" takes apart what you point at. On nothing of that kind you dive, and
    /// what comes before the laser on the way stays whole. That is settled when the stick goes down.
    /// </summary>
    private static bool TakesApart(float rise, bool places)
    {
        if (rise >= 0f || places || Inventory.main.GetHeldTool() is not BuilderTool)
        {
            _takesApart = null;
            return false;
        }
        _takesApart ??= IsOnBuilt();
        _sank |= !_takesApart.Value;
        return _takesApart.Value;
    }

    /// <summary>The laser is on something that was built, near enough for the habitat builder. The same as in BuilderTool.HandleInput().</summary>
    private static bool IsOnBuilt()
    {
        if (!Targeting.GetTarget(Player.main.gameObject, 30f, out GameObject target, out float far) || !target)
        {
            return false;
        }
        Constructable thing = target.GetComponentInParent<Constructable>();
        return (thing && far <= thing.placeMaxDistance)
            || (far <= 11f && (target.GetComponentInParent<BaseDeconstructable>() || target.GetComponentInParent<BaseExplicitFace>()));
    }

    // Postfix on GameInput.GetLookDelta(). A thumb that pushes the stick up also moves it a little to the side.
    public static void Look_Postfix(ref Vector2 __result)
    {
        if (!Runs || !(_free || Builder.isPlacing) || __result.x == 0f)
        {
            return;
        }
        try
        {
            // While you place something that can be turned, the stick turns that and not you. The game doesn't count your hands as free then.
            if ((Builder.isPlacing && Builder.canRotate) || (StickSwims && Swims(Player.main) && !ButtonRules.Turns(HelmInput.RightStick())))
            {
                __result.x = 0f;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Prefix on SubmersedVR.VRQuickSlots.Activate(): the right stick was pressed in, for the tool wheel. Not with a hand
    // that holds on to something, and not by a thumb that pushes the stick up or down as hard as it can.
    public static bool Wheel_Prefix()
    {
        if (!Runs || !_free)
        {
            return true;
        }
        try
        {
            return !HandDesk.Holds(1) && !ShipHands.IsHolding(false)
                && !(StickSwims && Swims(Player.main) && ButtonRules.Rise(HelmInput.RightStick()) != 0f);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }

    /// <summary>
    /// Who is used to SubmersedVR squeezes a grip to swim up, and nothing happens. So it is said when that goes on for a
    /// while, a few times.
    /// </summary>
    private static void TellAboutTheStick(Player player)
    {
        bool squeezes = _free && StickSwims && Swims(player)
            && ((HelmWheelInput.Closed(0) && !HandDesk.Busy(0)) || (HelmWheelInput.Closed(1) && !HandDesk.Busy(1)));
        _squeezedFor = squeezes ? _squeezedFor + Time.unscaledDeltaTime : 0f;
        if (_squeezedFor > 1.2f)
        {
            _squeezedFor = -60f;
            if (HandHint.Count("swim-stick", 4))
            {
                GameMessages.Show("Push the right stick up or down to swim up or down. Your grips are your hands.");
            }
        }
    }
}
