using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// "Press again to do it anyway". The second press counts for ten seconds, but not at once: a finger that slips twice
/// isn't an answer. Pure code, for testing.
/// </summary>
internal sealed class PressTwice
{
    public enum Answer { Ask, Slipped, Sure }

    private const float NotBefore = 0.7f, Until = 10f;

    private float _asked = float.NegativeInfinity;

    public Answer Press(float now)
    {
        float since = now - _asked;
        if (since < NotBefore)
        {
            return Answer.Slipped;
        }
        bool sure = since <= Until;
        _asked = sure ? float.NegativeInfinity : now;
        return sure ? Answer.Sure : Answer.Ask;
    }

    public void Forget() => _asked = float.NegativeInfinity;
}

/// <summary>
/// Nobody is left on the planet by accident when the Neptune takes off.
///
/// When one of you starts the rocket, Nitrox takes along whoever stands within 5.55 metres of the middle of the cockpit
/// and isn't in the water or in a ship. For everyone else nothing happens and nothing is said: one flies off to the end
/// of the game, and the other is still in the lift. And you only see that end once per world.
///
/// So the first press now looks who is there. If somebody is missing, the rocket waits, and both of you are told. A
/// second press starts it anyway. The one who is missing only gets the message with HundoBuddy.
/// </summary>
internal static class RocketCrew
{
    private const float Cockpit = 5.55f; // As in Nitrox.
    private const float Margin = 0.5f;   // His game has the last word, and he may be a step further than it looks here.
    private const int MaxFailures = 5;

    private static readonly List<ushort> Friends = new();
    private static readonly PressTwice Button = new();
    private static ConfigEntry<bool> _wait;
    private static MethodInfo _isReady;
    private static AccessTools.FieldRef<LaunchRocket, bool> _forced;
    private static int _failures;

    public static void Bind(ConfigFile config)
    {
        _wait = config.Bind("Vehicles", "RocketWaitsForEveryone", true,
            "When you start the Neptune while another player isn't in its cockpit, it says so first, because they would be left behind. "
            + "Press again within ten seconds to start it anyway.");
    }

    public static void Register()
    {
        try
        {
            _isReady = AccessTools.Method(typeof(LaunchRocket), "IsRocketReady") ?? throw new MissingMethodException("LaunchRocket.IsRocketReady");
            _forced = AccessTools.FieldRefAccess<LaunchRocket, bool>("forcedRocketReady");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"The rocket doesn't wait for everyone in this version of the game: {e.Message}");
            return;
        }
        Hooks.Add(Hooks.Game, "LaunchRocket", "OnHandClick", typeof(RocketCrew), prefix: nameof(Click_Prefix), priority: Priority.First);
    }

    // Prefix on LaunchRocket.OnHandClick(GUIHand hand). Nitrox changes the inside of it, so skipping it skips Nitrox's part, too.
    public static bool Click_Prefix(LaunchRocket __instance)
    {
        if (!_wait.Value || _failures > MaxFailures)
        {
            return true;
        }
        try
        {
            if (!WouldLaunch(__instance) || !NitroxBridge.InSession(out _) || !TryFindCockpit(__instance, out Vector3 cockpit))
            {
                return true;
            }
            string missing = Missing(cockpit);
            if (missing == null)
            {
                Button.Forget();
                return true;
            }
            PressTwice.Answer answer = Button.Press(Time.unscaledTime);
            if (answer != PressTwice.Answer.Ask)
            {
                return answer == PressTwice.Answer.Sure;
            }
            GameMessages.Show($"Not in the cockpit: {missing}. They would be left behind. Press again to start anyway.",
                "Somebody isn't in the rocket's cockpit and would be left behind. Press again to start anyway.");
            PeerEvents.Send(PeerEvents.VehicleWork, VehiclesTogether.Rocket, cockpit, Quaternion.identity);
            return false;
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("rocket-crew", $"Couldn't look who is in the rocket: {e}");
            return true;
        }
    }

    /// <summary>Whether the press would really start it. If not, the game says why.</summary>
    private static bool WouldLaunch(LaunchRocket rocket) =>
        !LaunchRocket.isLaunching && (bool)_isReady.Invoke(rocket, null)
        && (_forced(rocket) || (StoryGoalCustomEventHandler.main && StoryGoalCustomEventHandler.main.gunDisabled));

    /// <summary>The same point that Nitrox measures from.</summary>
    private static bool TryFindCockpit(LaunchRocket button, out Vector3 cockpit)
    {
        Rocket rocket = button.GetComponentInParent<Rocket>();
        Transform middle = rocket ? rocket.transform.Find("AtmosphereVolume") : null;
        cockpit = middle ? middle.position : default;
        return middle;
    }

    /// <summary>The names of those who would stay behind, or null when everyone is there.</summary>
    private static string Missing(Vector3 cockpit)
    {
        string names = null;
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            object friend = NitroxBridge.FindRemote(id);
            GameObject body = NitroxBridge.BodyOf(friend);
            bool aboard = body && IsInside(body.transform.position, cockpit, Cockpit - Margin)
                          && !NitroxBridge.SubRootOf(friend) && !NitroxBridge.InVehicleOrChair(friend);
            if (!aboard)
            {
                string name = NitroxBridge.NameOf(friend, id);
                names = names == null ? name : names + ", " + name;
            }
        }
        return names;
    }

    internal static bool IsInside(Vector3 place, Vector3 cockpit, float within) => (place - cockpit).sqrMagnitude <= within * within;

    public static void Received(ushort sender, Vector3 cockpit)
    {
        if (!Player.main || (IsInside(Player.main.transform.position, cockpit, Cockpit) && !Player.main.currentSub))
        {
            return;
        }
        string name = NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender);
        GameMessages.ShowUrgent($"{name} wants to start the rocket. Come up to the cockpit, or you will be left behind.");
        Haptics.Buzz(Haptics.Hand.Both, 0.3f, 60f, 0.6f);
        Haptics.Buzz(Haptics.Hand.Both, 0.3f, 60f, 0.6f, delay: 0.5f);
    }

    public static void Reset() => Button.Forget();
}
