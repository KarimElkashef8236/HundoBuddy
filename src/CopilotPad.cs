using System;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Finger buttons for whoever stands at the sonar map while another player steers: cameras, silent running, decoy, sonar,
/// shield and fire suppression.
///
/// The ship's own buttons hang on the other side of the map, out of reach, and the one for the fire suppression is behind
/// the pilot's seat. These hang to the right of the map, below your eyes. They press the real ones like the pilot's
/// (HelmPad), and only you can see them.
///
/// The sonar only pings while somebody steers. The game switches it off again at once otherwise, so then it is dimmed.
/// </summary>
internal static class CopilotPad
{
    private const float LookEvery = 0.5f;

    private static readonly FingerPad Pad = new("HundoBuddyCopilotPad");

    // A hand that carries something, holds on to something or has a tool only passes by.
    private static readonly Func<Haptics.Hand, bool> IsBusy = hand =>
        (hand == Haptics.Hand.Right && Inventory.main && Inventory.main.GetHeld() != null)
        || HandDesk.Busy((int)hand) || ShipHands.IsHolding(hand == Haptics.Hand.Left);

    private static ConfigEntry<bool> _on;
    private static SubRoot _ship;
    private static FingerPlate _sonar, _fire;
    private static bool _failed, _steered;
    private static float _nextLook;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "CopilotPad", true,
            "In VR, show small copies of the ship's ability buttons next to the sonar map, for whoever isn't steering.");

    public static void Tick()
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        if (_on.Value && Pad.Exists && CameraStand.Open)
        {
            Pad.Lost(); // You still stand there. Only your eyes are outside.
            return;
        }
        SubRoot ship = _on.Value && XRSettings.enabled ? ShipLife.Aboard() : null;
        if (!ship || !IsStanding(Player.main) || !ShipLife.EyesIn(ship, out Vector3 eyes)
            || !CopilotLayout.IsThere(eyes, stays: ReferenceEquals(ship, _ship)))
        {
            Reset();
            return;
        }
        if (!ReferenceEquals(ship, _ship))
        {
            Reset();
            _ship = ship;
            _failed = true; // Until you come back. Also when building it throws.
            _failed = !Build(ship, eyes.y);
        }
        if (_failed || !Pad.Exists)
        {
            Pad.Remove();
            return;
        }
        float now = Time.unscaledTime;
        Refresh(ship, now);
        if (!HelmControls.HandsFree() || Player.main.GetPDA().isInUse)
        {
            Pad.Lost();
            return;
        }
        Pad.Follow(now, IsBusy);
    }

    public static void Reset()
    {
        if (_ship is null)
        {
            return;
        }
        Pad.Remove();
        _ship = null;
        _sonar = _fire = null;
        _failed = false;
        _nextLook = 0f;
    }

    private static bool IsStanding(Player player) =>
        player.GetMode() == Player.Mode.Normal && !player.cinematicModeActive && !player.isPiloting;

    private static void Refresh(SubRoot ship, float now)
    {
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            _steered = NitroxBridge.FriendMovesShip(ship);
        }
        foreach (FingerPanel panel in Pad.Panels)
        {
            foreach (FingerPlate plate in panel.Plates)
            {
                if (!plate.Real || !plate.Button)
                {
                    continue; // The ship is falling apart.
                }
                bool works = plate.Button.enabled && (_steered || !ReferenceEquals(plate, _sonar));
                FingerPlate.Look look = plate.IsMissing ? FingerPlate.Look.Missing : works ? FingerPlate.Look.Ready : FingerPlate.Look.Off;
                FingerPad.Show(plate, look, FingerPad.Alpha(look), now);
            }
        }
        if (_fire != null && _fire.Real)
        {
            _fire.Copy.fillAmount = _fire.Real.fillAmount; // It fills up again while the system reloads.
        }
    }

    private static bool Build(SubRoot ship, float eyes)
    {
        CyclopsHelmHUDManager helm = ship.GetComponentInChildren<CyclopsHelmHUDManager>(true);
        if (!helm)
        {
            Plugin.LogOnce("copilot-pad", "This Cyclops's helm isn't as expected, so there are no finger buttons next to the sonar map.");
            return false;
        }
        Pad.Open(ship);
        Transform hull = ship.transform;
        Vector3 centre = CopilotLayout.Centre(eyes);
        FingerPanel panel = Pad.AddPanel(hull.TransformPoint(centre),
            hull.rotation * Quaternion.LookRotation(centre - CopilotLayout.Eyes(eyes), Vector3.up));
        HelmPad.AddAbilities(panel, helm, CopilotLayout.Shift);
        _sonar = panel.Plates.Find(plate => plate.Button.GetComponent<CyclopsSonarButton>());
        AddFire(panel, ship.GetComponentInChildren<CyclopsHolographicHUD>(true));
        return true;
    }

    private static void AddFire(FingerPanel panel, CyclopsHolographicHUD hologram)
    {
        GameObject upgrade = hologram ? hologram.fireSuppressionSystem : null;
        var real = upgrade ? upgrade.GetComponentInChildren<CyclopsFireSuppressionSystemButton>(true) : null;
        Button button = real ? real.button : null;
        _fire = FingerPad.Add(panel, real, button, button ? button.onClick : null, CopilotLayout.Fire);
        if (_fire != null)
        {
            _fire.Upgrade = upgrade;
            _fire.Copy.sprite = _fire.Real.sprite; // Without a picture Unity doesn't fill anything.
            _fire.Copy.type = Image.Type.Filled;
            _fire.Copy.fillMethod = _fire.Real.fillMethod;
            _fire.Copy.fillOrigin = _fire.Real.fillOrigin;
            _fire.Copy.fillClockwise = _fire.Real.fillClockwise;
        }
    }
}

/// <summary>
/// Where the copilot's finger buttons are, in the ship's axes: the bow is at negative z and starboard at negative x.
///
/// You stand behind the sonar map and look at the bow. The buttons hang to your right, just behind the edge of the map
/// and well below your eyes, with the window behind them. So they hide neither the map nor the ship's own buttons ahead.
/// </summary>
internal static class CopilotLayout
{
    private const float StandX = -1.35f, StandZ = -23.55f;
    private const float Near = 1.2f, StillNear = 1.6f; // Metres. The pilot's seat is 1.3 metres away.
    private const float Lowest = -0.2f, Highest = 1.8f; // For your eyes, on the upper deck. Its floor is at -0.81.

    /// <summary>The pilot's five buttons, moved up on the panel to make room for a sixth.</summary>
    internal static readonly Vector2 Shift = new(0f, 90f);
    internal static readonly HelmPadLayout.Spot Fire = new(-90f, -430f, 235f, 153f);

    internal static bool IsThere(Vector3 eyes, bool stays)
    {
        float x = eyes.x - StandX, z = eyes.z - StandZ, near = stays ? StillNear : Near;
        return x * x + z * z <= near * near && eyes.y > Lowest && eyes.y < Highest;
    }

    /// <summary>Your eyes when you stand where one stands. Only their height is yours, and only as you come: buttons
    /// that follow your head can't be pressed.</summary>
    internal static Vector3 Eyes(float height) => new(StandX, Mathf.Clamp(height, 0.45f, 0.95f), StandZ);

    internal static Vector3 Centre(float height) => Eyes(height) + new Vector3(-0.56f, -0.45f, -0.22f);
}
