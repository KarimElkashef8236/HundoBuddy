using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Whom a pull of a trigger is meant for in a Seamoth or a Prawn Suit.
///
/// The right trigger switches the Seamoth's lights and the left one uses its module, or each moves an arm of the suit.
/// But your index finger closes with the others when you take a handle (see SeamothSticks), and a trigger also presses the
/// button the laser is on (see CockpitButtons). The game doesn't hear of those pulls, from the moment the trigger goes
/// down until it is up again. Near a handle nobody can tell yet, so such a pull waits a moment, see FistTrigger.
/// </summary>
internal static class CockpitTriggers
{
    private static readonly HookGuard Guard = new("the triggers in the Seamoth and the Prawn Suit");
    private static readonly CockpitTrigger[] Hands = { new(), new() };
    private static Vehicle _vehicle; // The one you drive.
    private static bool _passing;    // A pull that waited is on its way to the game.

    /// <summary>Only with SubmersedVR.</summary>
    public static void Register()
    {
        foreach (string method in new[] { "SlotLeftDown", "SlotLeftHeld", "SlotLeftUp" })
        {
            Hooks.Add(Hooks.Game, "Vehicle", method, typeof(CockpitTriggers), prefix: nameof(Left_Prefix));
            Hooks.Add(Hooks.Game, "Exosuit", method, typeof(CockpitTriggers), prefix: nameof(Left_Prefix)); // Doesn't call the other one.
        }
        foreach (string method in new[] { "SlotRightDown", "SlotRightHeld", "SlotRightUp" })
        {
            Hooks.Add(Hooks.Game, "Exosuit", method, typeof(CockpitTriggers), prefix: nameof(Right_Prefix));
        }
        Hooks.Add(Hooks.Game, "ToggleLights", "CheckLightToggle", typeof(CockpitTriggers), prefix: nameof(Lights_Prefix));
    }

    // The game calls these for the vehicle you drive, with every step of its trigger.
    public static bool Left_Prefix(Vehicle __instance) => !Hides(__instance, 0);

    public static bool Right_Prefix(Vehicle __instance) => !Hides(__instance, 1);

    // Called every frame, and looks at the right trigger itself. The Seaglide's lamp comes by here as well.
    public static bool Lights_Prefix(ToggleLights __instance) =>
        !(_vehicle is SeaMoth seamoth && ReferenceEquals(seamoth.toggleLights, __instance)
          && (CockpitButtons.HasLights(seamoth) || Hides(seamoth, 1)));

    private static bool Hides(Vehicle vehicle, int hand)
    {
        if (_passing || !Guard.On || !ReferenceEquals(vehicle, _vehicle) || !_vehicle)
        {
            return false;
        }
        try
        {
            return Hands[hand].Hides(Down(hand), CockpitButtons.Pointed);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return false;
        }
    }

    private static bool Down(int hand) => hand == 0 ? HelmInput.LeftTriggerHeld() : HelmInput.RightTriggerHeld();

    /// <summary>Called every frame, after the handles and the buttons.</summary>
    /// <param name="vehicle">The one you drive, or null.</param>
    public static void Tick(Vehicle vehicle)
    {
        _vehicle = vehicle;
        for (int i = 0; i < Hands.Length; i++)
        {
            CockpitTrigger.Does does = Hands[i].Step(vehicle && Down(i), vehicle && SeamothSticks.JustTook(i),
                vehicle && SeamothSticks.AtHandle(i), vehicle && CockpitButtons.Pointed, Time.unscaledTime);
            if (does == CockpitTrigger.Does.PressesButton)
            {
                CockpitButtons.PressPointed(i);
            }
            else if (does != CockpitTrigger.Does.Nothing)
            {
                Pass(vehicle, i, does == CockpitTrigger.Does.GoesDown);
            }
        }
    }

    /// <summary>A pull near a handle that no grip followed: the game gets it a little late.</summary>
    private static void Pass(Vehicle vehicle, int hand, bool down)
    {
        if (!(vehicle is SeaMoth seamoth) || !HelmControls.HandsFree() || Player.main.GetPDA().isInUse)
        {
            return;
        }
        _passing = true;
        try
        {
            if (hand == 0 && down)
            {
                seamoth.SlotLeftDown();
            }
            else if (hand == 0)
            {
                seamoth.SlotLeftUp();
            }
            else if (down && !CockpitButtons.HasLights(seamoth))
            {
                seamoth.toggleLights.SetLightsActive(!seamoth.toggleLights.GetLightsActive());
            }
        }
        finally
        {
            _passing = false;
        }
    }

    public static void Reset() => Tick(null);
}

/// <summary>One hand's trigger. Every pull is for one of three: the fist, a button in the cockpit, or the game.</summary>
internal sealed class CockpitTrigger
{
    internal enum Does { Nothing, PressesButton, GoesDown, GoesUp }

    private readonly FistTrigger _fist = new();
    private readonly PointedTrigger _button = new();

    /// <summary>Once per frame. The last two answers are for the game: a pull that waited reaches it now.</summary>
    /// <param name="fist">The hand has just closed around a handle.</param>
    /// <param name="atHandle">It is open, and would get a handle if it closed.</param>
    /// <param name="pointed">The laser rests on a button.</param>
    public Does Step(bool down, bool fist, bool atHandle, bool pointed, float now)
    {
        bool buttons = _button.Taken; // Such a pull is used up, also when it was made near a handle and no grip followed.
        _fist.Step(down, fist, atHandle, now);
        if (_button.Step(down, pointed))
        {
            return fist ? Does.Nothing : Does.PressesButton;
        }
        if (buttons)
        {
            return Does.Nothing;
        }
        return _fist.GoesDown ? Does.GoesDown : _fist.GoesUp ? Does.GoesUp : Does.Nothing;
    }

    /// <summary>Whether the game may not know about it. Can be asked before the step of the same frame.</summary>
    public bool Hides(bool down, bool pointed)
    {
        bool button = _button.Hides(down, pointed); // Always asked, because it keeps to its answer.
        return button || _fist.Hides(down);
    }
}

/// <summary>A trigger that presses the button the laser is on, and nothing else until it is let go.</summary>
internal sealed class PointedTrigger
{
    private bool _down;
    private bool? _said; // What the game heard about a pull before our own step. The laser may have moved on since.

    /// <summary>The pull belongs to a button, until a step after it is over.</summary>
    public bool Taken { get; private set; }

    /// <summary>Once per frame.</summary>
    /// <param name="pointed">The laser rests on a button.</param>
    /// <returns>True in the frame in which it presses the button.</returns>
    public bool Step(bool down, bool pointed)
    {
        bool press = down && !_down && (_said ?? pointed);
        _said = null;
        // Still taken in the step in which it goes up, because the game hears "up" at about the same time.
        Taken = press || (Taken && (_down || down));
        _down = down;
        return press;
    }

    /// <summary>Whether the game may not know about it. Can be asked before the step of the same frame.</summary>
    public bool Hides(bool down, bool pointed)
    {
        if (!down || _down)
        {
            return Taken;
        }
        _said ??= pointed;
        return _said.Value;
    }
}
