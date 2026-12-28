using System;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The right trigger drives the Seaglide.
///
/// In the game only the left stick does, and nothing says so. Whoever holds a thing with a trigger pulls the trigger, and
/// all that did was switch a lamp.
///
/// The pull becomes "straight ahead" right after the game has read the sticks. Everything else follows from that by itself:
/// the motor, its sound, the propeller, the battery and what your friend sees all go by the same numbers as with the stick.
/// Which way "ahead" is, is up to GlideSteer.
/// </summary>
internal static class GlideThrottle
{
    private static readonly HookGuard Guard = new("driving the Seaglide with the trigger");
    private static readonly GlideTrigger Trigger = new();
    private static AccessTools.FieldRef<Vector3> _move;
    private static int _drivesAt = -100, _pulledAt = -100, _wantsAt = -100;
    private static float _startedAt = -100f;
    private static bool _saidEmpty;

    /// <summary>Queues the hook. Only with SubmersedVR. After ButtonReferee, which decides what the right stick is for.</summary>
    public static void Register() =>
        Hooks.Add(Hooks.Game, "GameInput", "UpdateMove", typeof(GlideThrottle), postfix: nameof(UpdateMove_Postfix), priority: Priority.Last);

    /// <summary>Whether the trigger pushes you ahead right now. Physics steps come before the frame that decides it.</summary>
    public static bool Drives => Time.frameCount - _drivesAt <= 1;

    /// <summary>The same, or it would if a friend's Seaglide didn't have you.</summary>
    public static bool Wants => Time.frameCount - _wantsAt <= 1;

    /// <summary>Whether the trigger is down with a Seaglide in that hand, whatever comes of it.</summary>
    public static bool Pulled => Time.frameCount - _pulledAt <= 1;

    /// <summary>
    /// The trigger went down together with the grip, just now: a whole fist that closed on its way to your belt. It drives
    /// for that moment, but it means to put the Seaglide away.
    /// </summary>
    public static bool PulledByFist => Pulled && IsFist(Time.unscaledTime - _startedAt, _startedAt - HandDesk.ClosedAt(1));

    /// <param name="since">Seconds since the trigger went down.</param>
    /// <param name="after">Seconds from the grip to the trigger.</param>
    internal static bool IsFist(float since, float after) => since < 0.4f && Mathf.Abs(after) < 0.15f;

    // Postfix on GameInput.UpdateMove(), which has just read the left stick.
    public static void UpdateMove_Postfix()
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            Seaglide glide = GlideTogether.Held();
            if (!glide)
            {
                Trigger.Forget();
                return;
            }
            // Asked like this, a trigger that is only part of a closing fist isn't down. See ButtonReferee.
            bool held = GameInput.GetButtonHeld(GameInput.Button.RightHand), starts = held && !Trigger.WasDown;
            Player player = Player.main;
            bool free = held && IsFree(player);
            bool counts = Trigger.Step(held, starts && free && !IsForWhatYouPointAt(player), free);
            if (starts)
            {
                _startedAt = Time.unscaledTime;
            }
            if (held)
            {
                _pulledAt = Time.frameCount;
            }
            if (counts && glide.HasEnergy() && ButtonReferee.Swims(player))
            {
                _wantsAt = Time.frameCount;
            }
            // Pulled by a friend, the trigger waits. It isn't forgotten: as soon as they let you go, it drives.
            if (counts && !GlideTow.Pulls)
            {
                Drive(glide, player, starts);
            }
            else
            {
                _saidEmpty = false;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void Drive(Seaglide glide, Player player, bool starts)
    {
        if (!glide.HasEnergy())
        {
            if (!_saidEmpty)
            {
                _saidEmpty = true;
                SayEmpty();
            }
            return;
        }
        if (!ButtonReferee.Swims(player))
        {
            if (starts)
            {
                Refuse("glide-dry", "The Seaglide only runs in the water.");
            }
            return;
        }
        _drivesAt = Time.frameCount;
        _move ??= AccessTools.StaticFieldRefAccess<Vector3>(AccessTools.Field(typeof(GameInput), "moveDirection"));
        ref Vector3 move = ref _move();
        move.z = Mathf.Max(move.z, 1f);
        // Not a grip, with which you only hold it. And at the surface, where the game says you don't swim, the stick counts too.
        move.y = ButtonReferee.StickSwims ? ButtonReferee.SwimRise() : 0f;
    }

    public static void SayEmpty() => Refuse("glide-empty", "The Seaglide's battery is empty. Press X to change it.");

    /// <summary>Something can't be done here. The hand feels that every time, and why is only said a few times.</summary>
    public static void Refuse(string key, string why)
    {
        Haptics.Buzz(Haptics.Hand.Right, 0.08f, 50f, 0.3f);
        if (HandHint.Count(key, 5))
        {
            GameMessages.Show(why);
        }
    }

    private static bool IsFree(Player player) =>
        player && player.IsAlive() && !Blackout.IsOut && player.GetMode() == Player.Mode.Normal
        && !player.currentMountedVehicle && !player.cinematicModeActive
        && !(player.GetPDA() && player.GetPDA().isInUse) && AvatarInputHandler.main && AvatarInputHandler.main.IsEnabled()
        && !WaitScreen.IsWaiting && HelmControls.HandsFree() && !HandDesk.HasBoth;

    /// <summary>A button on a screen, or a cuddlefish, which is told to stay or to follow with this trigger.</summary>
    private static bool IsForWhatYouPointAt(Player player) =>
        GlideMap.PointsAtScreen() || GlideMap.PointedAt(player.guiHand) is CuteFishHandTarget;

    public static void Reset()
    {
        Trigger.Forget();
        _drivesAt = _pulledAt = _wantsAt = -100;
        _startedAt = -100f;
        _saidEmpty = false;
    }
}

/// <summary>
/// Which pulls of the trigger are for the motor. Only one that began with the Seaglide in your hand: from the tool wheel or
/// the belt the trigger is often still down. And one that was interrupted, such as by the PDA, doesn't come back by itself.
/// </summary>
internal sealed class GlideTrigger
{
    private bool _counts;

    /// <summary>Whether it was down the last time. Until it was seen up, it counts as down.</summary>
    public bool WasDown { get; private set; } = true;

    /// <summary>Once per frame while you hold a Seaglide. True while this pull drives.</summary>
    /// <param name="mayStart">Whether a pull that begins now is for the motor.</param>
    /// <param name="mayGoOn">False when something else has come in between.</param>
    public bool Step(bool held, bool mayStart, bool mayGoOn)
    {
        _counts = held && mayGoOn && (WasDown ? _counts : mayStart);
        WasDown = held;
        return _counts;
    }

    /// <summary>There is no Seaglide in your hand.</summary>
    public void Forget()
    {
        WasDown = true;
        _counts = false;
    }
}
