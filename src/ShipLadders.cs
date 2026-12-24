using System;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Ladders and hatches of the Cyclops in VR.
///
/// The game skips their animations in VR and puts you at the other end. While doing that it also resets the camera and
/// recentres the headset, plays no sound, and turns you: with Nitrox, every ladder left you facing the stern. If you
/// were leaning or had turned in your chair, "forward" was wrong afterwards. The dive hatch let go of your direction too.
///
/// This does the move itself: a blink of black, only your place changes, and the ladder's own sound is played, which
/// Nitrox passes on to friends. Aboard, your body always has the ship's rotation and the camera's yaw is counted from
/// there, so the yaw is only worked out anew when you change between the ship and the sea.
///
/// The game also puts away what you hold before every ladder and never gives it back. That is done here as well.
/// </summary>
internal static class ShipLadders
{
    /// <summary>What was true just before a ladder or hatch was used.</summary>
    internal struct Before
    {
        public bool Ours;
        public int Slot;
        public Vector3 Facing;
    }

    // Names of the player's animations, which say what a controller is for.
    private const string Ladder = "cyclops_ladder", Hatch = "cyclops_outerhatch", HatchIn = "cyclops_outerhatch_in";
    private const float LongestWayOut = 2f;
    private const int MaxFailures = 5;

    private static int _failures;
    private static CinematicModeTriggerBase _leaving; // The dive hatch, while its short animation plays.
    private static float _leavingSince;
    private static Before _before;

    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "PlayerCinematicController", "SkipCinematic", typeof(ShipLadders), prefix: nameof(Skip_Prefix));
            Hooks.Add(Hooks.Game, "CinematicModeTriggerBase", "StartCinematicMode", typeof(ShipLadders),
                prefix: nameof(Start_Prefix), postfix: nameof(Start_Postfix));
            Hooks.Add(Hooks.Game, "CinematicModeTriggerBase", "OnPlayerCinematicModeEnd", typeof(ShipLadders), postfix: nameof(End_Postfix));
        }
    }

    // Not with SubmersedVR's "cinematics" option on, which plays these animations in full.
    private static bool On =>
        _failures <= MaxFailures && ShipInterior.SmoothLadders.Value && XRSettings.enabled && GameOptions.GetVrAnimationMode();

    /// <summary>Not the helm, benches, beds or the docking bay, which have animations of their own.</summary>
    internal static bool IsOurs(string animation) =>
        IsLadder(animation) || (animation != null && animation.StartsWith(Hatch, StringComparison.Ordinal));

    /// <summary>Not the hatches either.</summary>
    internal static bool IsLadder(string animation) => animation != null && animation.StartsWith(Ladder, StringComparison.Ordinal);

    /// <summary>Which way a direction points, in degrees to the right of straight ahead.</summary>
    internal static float Yaw(Vector3 direction) => (float)(Math.Atan2(direction.x, direction.z) * 180 / Math.PI);

    // Prefix on PlayerCinematicController.SkipCinematic(player). The original does the move if this can't.
    public static bool Skip_Prefix(PlayerCinematicController __instance, Player __0)
    {
        if (!__0 || !IsOurs(__instance.playerViewAnimationName) || !__instance.endTransform || !On)
        {
            return true;
        }
        try
        {
            bool boarding = __instance.playerViewAnimationName == HatchIn;
            SubRoot ship = __instance.GetComponentInParent<SubRoot>();
            if (!ship)
            {
                return true;
            }
            Move(__instance, __0, boarding ? ship.transform : null);
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
        // The rest is the game's own: whoever started this wants to know that it is over.
        if (__instance.informGameObject)
        {
            __instance.informGameObject.SendMessage("OnPlayerCinematicModeEnd", __instance, SendMessageOptions.DontRequireReceiver);
        }
        return false;
    }

    /// <param name="boarded">The ship when you come from the sea, or null when you were aboard already.</param>
    private static void Move(PlayerCinematicController ladder, Player player, Transform boarded)
    {
        MainCameraControl view = MainCameraControl.main;
        Vector3 facing = view.transform.forward;
        ViewFade.Dark(stay: false);
        ladder.SetPlayer(player);
        // Off and on again around the move: that is when Nitrox takes over a new place aboard.
        player.playerController.SetEnabled(false);
        player.transform.position = ladder.endTransform.position;
        if (boarded)
        {
            player.transform.rotation = boarded.rotation;
            view.rotationX = Yaw(boarded.InverseTransformDirection(facing));
        }
        player.playerController.SetEnabled(true);
        player.cinematicModeActive = false;
        if (ladder.interruptAutoMove)
        {
            GameInput.AutoMove = false;
        }
        Utils.PlayFMODAsset(ladder.sound, player.transform.position);
    }

    // Around CinematicModeTriggerBase.StartCinematicMode(player), which puts your tool away and starts the ladder.
    public static void Start_Prefix(CinematicModeTriggerBase __instance, out Before __state)
    {
        __state = default;
        try
        {
            if (__instance.cinematicController && IsOurs(__instance.cinematicController.playerViewAnimationName) && On)
            {
                __state = new Before
                {
                    Ours = true,
                    Slot = Inventory.main.quickSlots.activeSlot,
                    Facing = MainCameraControl.main.transform.forward,
                };
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    public static void Start_Postfix(CinematicModeTriggerBase __instance, bool __result, Before __state)
    {
        if (!__state.Ours || !__result)
        {
            return;
        }
        try
        {
            if (__instance.cinematicController.cinematicModeActive)
            {
                // The way out into the sea still plays: a moment's animation that turns you to the stern.
                _leaving = __instance;
                _leavingSince = Time.unscaledTime;
                _before = __state;
                ViewFade.Dark(stay: true);
            }
            else
            {
                GiveBack(__state.Slot);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // Postfix on CinematicModeTriggerBase.OnPlayerCinematicModeEnd: you are in the sea now, and Nitrox has let go of you.
    public static void End_Postfix(CinematicModeTriggerBase __instance)
    {
        if (!_leaving || !ReferenceEquals(__instance, _leaving))
        {
            return;
        }
        _leaving = null;
        try
        {
            MainCameraControl view = MainCameraControl.main;
            view.rotationX = Yaw(Player.main.transform.InverseTransformDirection(_before.Facing));
            view.rotationY = 0f; // The animation may end looking down, and in VR nothing would level that again.
            GiveBack(_before.Slot);
        }
        catch (Exception e)
        {
            Failed(e);
        }
        ViewFade.Lift();
    }

    /// <summary>Takes the tool in hand again, unless there is something else in it by now.</summary>
    private static void GiveBack(int slot)
    {
        QuickSlots slots = Inventory.main ? Inventory.main.quickSlots : null;
        // Selecting the slot that is selected already would put it away.
        if (slots != null && slot >= 0 && slots.GetActiveSlotID() < 0 && slots.GetSlotItem(slot) != null)
        {
            slots.Select(slot);
        }
    }

    public static void Tick()
    {
        if (_leaving && Time.unscaledTime - _leavingSince > LongestWayOut)
        {
            _leaving = null; // It never ended, as when you die in the hatch.
        }
        ViewFade.Tick();
    }

    public static void Reset()
    {
        _leaving = null;
        ViewFade.Clear();
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("ladders", $"A ladder or hatch couldn't be made smooth, so it works the game's own way: {e}");
    }
}
