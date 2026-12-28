using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// "Here, catch!": hold the trigger, swing your arm, let go, and what you held flies the way your arm moved.
///
/// The game lets go of a thing at a fixed moment of an arm animation. Here that moment waits while the trigger is held,
/// and comes when you open your finger. Without a swing it is the game's own drop, along your pointer. So a plain press
/// does what it always did.
///
/// Your friend needs nothing for this. Nitrox tells them about every dropped thing and then sends its place four times a
/// second, wherever it goes. They pick it up like anything else.
/// </summary>
internal static class ToolThrow
{
    private const float Tip = 0.1f;         // Metres in front of the pointer's start that are measured, so that a flick of the wrist counts.
    private const float LateUse = 1.5f;     // Seconds in which the arm animation of a throw can still ask for a drop.
    private const float PassTime = 1f;      // Seconds in which a thrown thing doesn't bump into you.
    private const float LostTrigger = 0.5f; // Nobody has looked at the trigger for this long: don't wait for it.

    // Metres per second. Below the first it isn't a throw but the game's own drop. From there on the thing goes with the hand,
    // and from the second on with all the help: an arm in a chair has less room than the sea.
    private static float _slowestSwing = 0.4f, _realSwing = 1.3f, _help = 2.2f, _fastest = 14f;

    private static readonly HookGuard Guard = new("throwing things with your arm");
    private static readonly SwingTrail Trail = new();
    private static ConfigEntry<bool> _enabled;
    private static Action<Flare> _throwFlare;
    private static AccessTools.FieldRef<Flare, bool> _isThrowing;
    private static AccessTools.FieldRef<Flare, Sequence> _countdown;
    private static AccessTools.FieldRef<PlayerTool, bool> _isInUse;

    private static PlayerTool _tool;      // What you hold with the trigger down.
    private static bool _holding, _due;   // The trigger is down, and the game wanted to let go already.
    private static float _lookedAt;       // When the trigger was last looked at.
    private static float _ignoreUseUntil;
    private static Collider _passing;
    private static float _passUntil;

    public static void Bind(ConfigFile config) =>
        _enabled = config.Bind("Tools", "ThrowByHand", true,
            "VR: hold the trigger, swing your arm and let go to throw flares, floaters, gravity traps and live fish. "
            + "They fly the way your arm moved. A plain press still just drops them.");

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "GUIHand", "OnUpdate", typeof(ToolThrow), postfix: nameof(OnUpdate_Postfix));
        Hooks.Add(Hooks.Game, "GUIHand", "OnToolUseAnim", typeof(ToolThrow), prefix: nameof(LateUse_Prefix));
        Hooks.Add(Hooks.Game, "Flare", "Throw", typeof(ToolThrow), prefix: nameof(Use_Prefix));
        Hooks.Add(Hooks.Game, "Floater", "OnToolUseAnim", typeof(ToolThrow), prefix: nameof(Use_Prefix));
        Hooks.Add(Hooks.Game, "DropTool", "OnToolUseAnim", typeof(ToolThrow), prefix: nameof(Use_Prefix));
    }

    /// <summary>Whether this version of the game has what's needed.</summary>
    internal static bool Resolve()
    {
        _throwFlare ??= AccessTools.MethodDelegate<Action<Flare>>(AccessTools.Method(typeof(Flare), "Throw"));
        _isThrowing ??= AccessTools.FieldRefAccess<Flare, bool>("isThrowing");
        _countdown ??= AccessTools.FieldRefAccess<Flare, Sequence>("sequence");
        _isInUse ??= AccessTools.FieldRefAccess<PlayerTool, bool>("_isInUse");
        return _throwFlare != null && _isThrowing != null && _countdown != null && _isInUse != null;
    }

    // ---------- Following the trigger ----------

    // Postfix on GUIHand.OnUpdate, which handles the buttons for your hands once per frame. The flag says that the right
    // trigger went down this frame and the tool in your hand took it.
    public static void OnUpdate_Postfix(GUIHand __instance, bool ___usedToolThisFrame)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            float now = Time.unscaledTime;
            if (_passing != null && now > _passUntil)
            {
                StopPassing();
            }
            if (___usedToolThisFrame)
            {
                PlayerTool tool = __instance.GetTool();
                _ignoreUseUntil = 0f;
                if (_enabled.Value && IsThrowable(tool) && MayThrow(tool))
                {
                    _tool = tool;
                    _holding = true;
                    _due = false;
                    Trail.Clear(); // A swing counts from the press on.
                }
            }
            if (_holding)
            {
                Follow(__instance, now);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            Forget();
        }
    }

    /// <summary>
    /// Gravity traps and live fish are DropTools. So is a pipe's floater, but that one has to end up at the surface.
    /// Beacons and lockers are placed rather than thrown.
    /// </summary>
    private static bool IsThrowable(PlayerTool tool) =>
        tool is Flare || tool is Floater || (tool is DropTool && !(tool is PipeSurfaceFloater));

    /// <summary>Only out in the water or on land. Indoors the game keeps things where they are dropped.</summary>
    private static bool MayThrow(PlayerTool tool)
    {
        Player player = Player.main;
        return player && !player.IsBleederAttached() && !player.currentWaterPark && Inventory.CanDropItemHere(tool.pickupable) && Resolve();
    }

    private static void Follow(GUIHand hand, float now)
    {
        _lookedAt = now;
        if (!_tool || !IsHeld(_tool) || !Player.main || !Player.main.IsAlive())
        {
            Forget();
            return;
        }
        Transform aim = ToolAim.Aim();
        Transform controller = aim ? aim.parent : null;
        Transform rig = controller ? controller.parent : null;
        if (rig)
        {
            // Measured inside the rig: turning, swimming and leaning are no swing of the arm.
            Trail.Add(now, rig.InverseTransformPoint(aim.position + aim.forward * Tip));
        }
        if (GameInput.GetButtonHeld(GameInput.Button.RightHand))
        {
            return;
        }
        PlayerTool tool = _tool;
        bool due = _due;
        _holding = false;
        _tool = null;
        Vector3 swing = rig ? rig.TransformDirection(Trail.Fastest(now)) : Vector3.zero;
        if (swing.sqrMagnitude >= _slowestSwing * _slowestSwing && MayThrow(tool))
        {
            Throw(hand, tool, Speed(swing, HelpFor(swing.magnitude, _slowestSwing, _realSwing, _help), _fastest) + Player.main.playerController.velocity, due, now);
        }
        else if (due)
        {
            LetGo(hand, tool);
        }
    }

    private static bool IsHeld(PlayerTool tool) => Inventory.main && Inventory.main.GetHeld() == tool.pickupable;

    /// <summary>
    /// How much faster a thing leaves than the hand moves. A gentle push isn't made any stronger, and there is no speed at
    /// which it suddenly jumps ahead.
    /// </summary>
    internal static float HelpFor(float swing, float slowest, float real, float help) =>
        Mathf.Lerp(1f, help, (swing - slowest) / (real - slowest));

    /// <summary>The speed a thing leaves with, for the speed of the hand.</summary>
    internal static Vector3 Speed(Vector3 swing, float help, float fastest) => Vector3.ClampMagnitude(swing * help, fastest);

    // ---------- Letting go ----------

    /// <summary>
    /// Throws what your right hand holds without the trigger, when the grip has let go of it (see ThrowHands). False when it
    /// isn't one of these things, or not here. Then nothing has happened.
    /// </summary>
    internal static bool ThrowNow(Pickupable item, Vector3 speed, float now)
    {
        PlayerTool tool = item.GetComponent<PlayerTool>();
        if (!Guard.On || !IsThrowable(tool) || !MayThrow(tool))
        {
            return false;
        }
        _holding = false;
        _tool = null;
        Throw(Player.main.guiHand, tool, speed, false, now);
        _ignoreUseUntil = 0f; // Nobody has pulled the trigger, so no animation is on its way.
        return true;
    }

    private static void Throw(GUIHand hand, PlayerTool tool, Vector3 speed, bool due, float now)
    {
        ToolAim.Thrown = speed;
        try
        {
            if (tool is Flare flare)
            {
                if (!due)
                {
                    flare.OnToolUseAnim(hand); // Lights it, unless the animation got that far already.
                    _countdown(flare).Reset(); // Or it would be thrown a second time, from wherever it is by then.
                }
                _throwFlare(flare);
            }
            else
            {
                ToolAim.Drop(tool.pickupable, tool.transform.position, speed, true);
            }
        }
        finally
        {
            ToolAim.Thrown = null;
        }
        if (!due)
        {
            _ignoreUseUntil = now + LateUse;
        }
        PassThrough(tool.mainCollider, now);
        Haptics.Buzz(Haptics.Hand.Right, 0.05f, 120f, 0.5f);
    }

    /// <summary>What the game wanted to do while the trigger was still down.</summary>
    private static void LetGo(GUIHand hand, PlayerTool tool)
    {
        if (tool is Flare flare)
        {
            _throwFlare(flare);
        }
        else if (tool is DropTool || Inventory.CanDropItemHere(tool.pickupable, notify: true)) // A DropTool asks by itself.
        {
            tool.OnToolUseAnim(hand);
        }
    }

    /// <summary>Lets a thrown thing fly past your own body, which is as wide as your arm is long.</summary>
    private static void PassThrough(Collider thing, float now)
    {
        StopPassing();
        if (thing && thing.enabled && thing.gameObject.activeInHierarchy)
        {
            Player.main.playerController.IgnoreCollisions(thing, ignore: true);
            _passing = thing;
            _passUntil = now + PassTime;
        }
    }

    private static void StopPassing()
    {
        if (_passing && Player.main)
        {
            Player.main.playerController.IgnoreCollisions(_passing, ignore: false);
        }
        _passing = null;
    }

    // ---------- What the game wants to do ----------

    // Prefix on Floater.OnToolUseAnim and DropTool.OnToolUseAnim, the moment in the animation at which they leave, and on
    // Flare.Throw, the end of the countdown after it was lit.
    public static bool Use_Prefix(PlayerTool __instance) => !Waits(__instance);


    /// <summary>Whether the trigger is still down on this thing. Then it leaves when you let go of that.</summary>
    private static bool Waits(PlayerTool tool)
    {
        if (!Guard.On || !_holding || !ReferenceEquals(tool, _tool) || Time.unscaledTime - _lookedAt > LostTrigger)
        {
            return false;
        }
        _due = true;
        return true;
    }

    // Prefix on GUIHand.OnToolUseAnim. After a quick throw the animation still comes to the moment of letting go, and by
    // then the next flare is in your hand.
    public static bool LateUse_Prefix()
    {
        bool late = Time.unscaledTime < _ignoreUseUntil;
        _ignoreUseUntil = 0f;
        return !late;
    }

    /// <summary>
    /// The thing left your hand in another way. A flare that was waiting to be thrown believes it still is, and could
    /// never be thrown again.
    /// </summary>
    private static void Forget()
    {
        bool waited = _holding && _due;
        PlayerTool tool = _tool;
        _holding = false;
        _tool = null;
        if (waited && tool && Player.main && tool is Flare flare)
        {
            _isThrowing(flare) = false;
            _isInUse(flare) = false;
            if (!IsHeld(flare))
            {
                flare.OnHolster(); // Puts it out, which it doesn't do in the middle of a throw.
            }
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        _holding = false;
        _tool = null;
        _ignoreUseUntil = 0f;
        _passing = null;
        Trail.Clear();
    }
}
