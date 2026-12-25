using System;
using System.Reflection;
using HarmonyLib;

namespace HundoBuddy;

/// <summary>
/// One press of A does one thing while you hold the propulsion cannon.
///
/// On a monitor, picking things up and letting go of what the cannon holds are two buttons. SubmersedVR gives both to A,
/// and the game first lets go and then picks up what you point at, which is the very thing you let go of. So it always
/// ended up in your bag. The other way round, picking something up with an empty cannon in your hand also loaded the
/// cannon with the next best thing out of your bag.
///
/// Now A lets go when the cannon holds something. When it doesn't, A first takes, opens or presses what you point at, and
/// only loads the cannon when there is nothing. The Seaglide goes by the same rule, see GlideMap.
/// </summary>
internal static class CannonPress
{
    private static readonly HookGuard Guard = new("what A does with the propulsion cannon");
    private static MethodInfo _use;
    private static object _pressed;

    public static void Register() =>
        Hooks.Add(Hooks.Game, "PropulsionCannonWeapon", "OnAltDown", typeof(CannonPress), prefix: nameof(Alt_Prefix), postfix: nameof(Alt_Postfix));

    // Around PropulsionCannonWeapon.OnAltDown(), which GUIHand.OnUpdate() calls after finding out what you point at, and
    // before it sends that a click.
    public static bool Alt_Prefix(PropulsionCannonWeapon __instance, ref bool __result, out bool __state)
    {
        __state = false;
        if (!Guard.On || !GameInput.GetButtonDown(GameInput.Button.LeftHand)) // On another button there is nothing to settle.
        {
            return true;
        }
        try
        {
            __state = __instance.propulsionCannon.IsGrabbingObject();
            if (!__state && Player.main && (GlideMap.PointedAt(Player.main.guiHand) != null || GlideMap.PointsAtScreen()))
            {
                __result = false; // As if the cannon had no use for the button.
                return false;
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
        return true;
    }

    public static void Alt_Postfix(bool __result, bool __state)
    {
        if (!__state || !__result)
        {
            return;
        }
        try
        {
            if (Resolve())
            {
                _use.Invoke(Player.main.guiHand, new[] { GameInput.Button.LeftHand, _pressed });
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>GUIHand.UseInput(button, state): how the game itself says that a press has been used up.</summary>
    internal static bool Resolve()
    {
        if (_use == null)
        {
            _use = AccessTools.Method(typeof(GUIHand), "UseInput") ?? throw new MissingMethodException("GUIHand.UseInput");
            _pressed = Enum.ToObject(_use.GetParameters()[1].ParameterType, 1 | 2 | 4); // Down, held and up.
        }
        return true;
    }
}
