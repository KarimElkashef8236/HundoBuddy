using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Small copies of the helm's nine buttons beside the wheel, pressed with a fingertip.
///
/// The Cyclops's own buttons hang more than a metre and a half from the pilot's seat, so in a headset you can only point
/// at them with the laser. These are within reach. They are drawn with the pictures of the real buttons and show the
/// same state, and pressing one presses the real one, so Nitrox shares it with your friend like any other press.
///
/// They only exist while you sit at the helm. They have no raycaster, so the laser goes through them.
/// </summary>
internal static class HelmPad
{
    private const float StartsWithin = 8f;

    private static readonly FingerPad Pad = new("HundoBuddyHelmPad");
    private static readonly List<FingerPlate> Speeds = new();

    // Whether a hand is on the steering wheel or on the speed lever, where its fingers sweep past the buttons.
    private static readonly Func<Haptics.Hand, bool> HoldsWheel =
        hand => HelmWheel.IsHolding(hand == Haptics.Hand.Left) || (hand != Haptics.Hand.Both && HandDesk.Has((int)hand));

    private static ConfigEntry<bool> _on;
    private static AccessTools.FieldRef<CyclopsEngineChangeState, bool> _starting, _justPressed;
    private static CyclopsMotorMode _motor;
    private static CyclopsEngineChangeState _engine;
    private static FingerPlate _engineButton;
    private static float _startingSince;
    private static bool _failed;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "HelmPad", true,
            "In VR, show small copies of the helm's buttons beside the Cyclops's wheel, which you press with a fingertip. "
            + "The big ones keep working.");

    public static void Tick()
    {
        SubRoot ship = HelmControls.Ship;
        if (!ship || !_on.Value)
        {
            Remove();
            _failed = false;
            return;
        }
        if (_failed)
        {
            return;
        }
        if (!Pad.Exists)
        {
            Remove();
            if (!Build(ship))
            {
                _failed = true; // Until you sit down again.
                Remove();
                return;
            }
        }
        Refresh();
        if (HelmCameras.Open || HelmSeat.Shifting || !HelmControls.HandsFree() || Player.main.GetPDA().isInUse)
        {
            Pad.Lost();
            return;
        }
        Pad.Follow(Time.unscaledTime, HoldsWheel);
    }

    // ---------- Showing the real buttons' state ----------

    private static void Refresh()
    {
        float now = Time.unscaledTime;
        foreach (FingerPanel panel in Pad.Panels)
        {
            foreach (FingerPlate plate in panel.Plates)
            {
                if (!plate.Real || !plate.Button)
                {
                    continue; // The ship is falling apart.
                }
                bool engine = ReferenceEquals(plate, _engineButton), starting = engine && Starting(now);
                bool works = plate.Button.enabled && (_motor.engineOn || !Speeds.Contains(plate)) && !starting
                             && !(engine && _justPressed(_engine));
                FingerPlate.Look look = plate.IsMissing ? FingerPlate.Look.Missing : works ? FingerPlate.Look.Ready : FingerPlate.Look.Off;
                plate.Sound = !engine ? SoundStock.Button : _motor.engineOn ? SoundStock.SwitchOff : SoundStock.SwitchOn;
                FingerPad.Show(plate, look, starting ? 0.35f + 0.65f * Mathf.PingPong(now * 2f, 1f) : FingerPad.Alpha(look), now);
            }
        }
    }

    /// <summary>
    /// The engine takes five seconds to start. Another press in that time would start it a second time, so the button
    /// blinks and waits. Not for ever, in case it never starts.
    /// </summary>
    private static bool Starting(float now)
    {
        if (!_starting(_engine) || _motor.engineOn)
        {
            _startingSince = now;
            return false;
        }
        return now - _startingSince < StartsWithin;
    }

    // ---------- Building ----------

    private static bool Build(SubRoot ship)
    {
        CyclopsHelmHUDManager helm = ship.GetComponentInChildren<CyclopsHelmHUDManager>(true);
        PilotingChair chair = Player.main.GetPilotingChair();
        if (!helm || !helm.motorMode || !chair || !chair.sittingPosition)
        {
            Plugin.LogOnce("helm-pad", "This Cyclops's helm isn't as expected, so there are no finger buttons.");
            return false;
        }
        Resolve();
        _motor = helm.motorMode;
        _startingSince = Time.unscaledTime;
        Pad.Open(ship);

        Transform seat = chair.sittingPosition;
        FingerPanel left = AddPanel(seat, HelmPadLayout.LeftCentre), right = AddPanel(seat, HelmPadLayout.RightCentre);
        _engine = helm.GetComponentInChildren<CyclopsEngineChangeState>(true);
        _engineButton = FingerPad.Add(left, _engine, HelmPadLayout.Engine);
        if (_engineButton != null)
        {
            FingerPad.AddIcon(_engineButton, _engine.screwIcon);
        }
        foreach (CyclopsMotorModeButton speed in helm.GetComponentsInChildren<CyclopsMotorModeButton>(true))
        {
            FingerPlate plate = FingerPad.Add(left, speed,
                HelmPadLayout.Speeds[Mathf.Clamp((int)speed.motorModeIndex, 0, HelmPadLayout.Speeds.Length - 1)]);
            if (plate != null)
            {
                Speeds.Add(plate); // They do nothing while the engine is off.
            }
        }
        AddAbilities(right, helm, default);
        return true;
    }

    /// <summary>The five buttons on the right of the helm, which the copilot has too.</summary>
    /// <param name="shift">How far to move them all on the panel, in its own units.</param>
    internal static void AddAbilities(FingerPanel panel, CyclopsHelmHUDManager helm, Vector2 shift)
    {
        FingerPad.Add(panel, helm.GetComponentInChildren<CyclopsExternalCamsButton>(true), HelmPadLayout.Cameras.Moved(shift));
        FingerPad.Add(panel, helm.GetComponentInChildren<CyclopsSilentRunningAbilityButton>(true), HelmPadLayout.Silent.Moved(shift));
        CyclopsDecoyLaunchButton decoy = helm.GetComponentInChildren<CyclopsDecoyLaunchButton>(true);
        FingerPlate plate = FingerPad.Add(panel, decoy, HelmPadLayout.Decoy.Moved(shift));
        if (plate != null)
        {
            FingerPad.AddCount(plate, decoy.decoyCountText);
        }
        foreach (FingerPlate upgrade in new[]
                 {
                     FingerPad.Add(panel, helm.GetComponentInChildren<CyclopsSonarButton>(true), HelmPadLayout.Sonar.Moved(shift)),
                     FingerPad.Add(panel, helm.GetComponentInChildren<CyclopsShieldButton>(true), HelmPadLayout.Shield.Moved(shift)),
                 })
        {
            if (upgrade != null)
            {
                upgrade.Upgrade = upgrade.Button.gameObject;
            }
        }
    }

    /// <summary>What the engine button knows but keeps to itself.</summary>
    internal static bool Resolve()
    {
        _starting ??= AccessTools.FieldRefAccess<CyclopsEngineChangeState, bool>("startEngine");
        _justPressed ??= AccessTools.FieldRefAccess<CyclopsEngineChangeState, bool>("invalidButton");
        return _starting != null && _justPressed != null;
    }

    // Measured from the seat, then fixed to the ship: the seat itself is moved a little by the wheel's animation.
    private static FingerPanel AddPanel(Transform seat, Vector3 centre) =>
        Pad.AddPanel(seat.position + seat.rotation * centre, seat.rotation * Quaternion.LookRotation(centre - HelmPadLayout.Eyes, Vector3.up));

    public static void Remove()
    {
        Pad.Remove();
        Speeds.Clear();
        _motor = null;
        _engine = null;
        _engineButton = null;
    }
}

/// <summary>
/// Where the finger buttons are. Plain numbers, so they can be tested.
///
/// The places on a panel are those of the real displays, in their own units of a millimetre, drawn at two fifths of
/// their size. They are written down here because the game slides the real speed buttons about while the engine starts.
/// </summary>
internal static class HelmPadLayout
{
    /// <summary>One button on its panel: its middle and its size.</summary>
    internal readonly struct Spot
    {
        public readonly float X, Y, Width, Height;

        public Spot(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public Spot Moved(Vector2 shift) => new(X + shift.x, Y + shift.y, Width, Height);

        public bool Contains(float x, float y) => Math.Abs(x - X) <= Width * 0.5f && Math.Abs(y - Y) <= Height * 0.5f;
    }

    /// <summary>Metres per unit.</summary>
    internal const float UnitSize = 0.0004f;

    // From the pilot's seat, in its own axes: right, up, towards the bow. Just below the real displays, without covering them.
    internal static readonly Vector3 Eyes = new(0f, 0.063f, -0.15f);
    internal static readonly Vector3 LeftCentre = new(-0.5f, -0.205f, 0.33f);
    internal static readonly Vector3 RightCentre = new(0.5f, -0.2f, 0.34f);

    internal static readonly Spot Engine = new(-92f, 270f, 200f, 200f);
    internal static readonly Spot[] Speeds = { new(10f, 72f, 290f, 160f), new(38f, -100f, 277f, 161f), new(51f, -271f, 258f, 160f) };
    internal static readonly Spot Cameras = new(83f, 354f, 322f, 163f);
    internal static readonly Spot Silent = new(30f, 183f, 319f, 164f);
    internal static readonly Spot Decoy = new(-31f, -9f, 300f, 165f);
    internal static readonly Spot Sonar = new(-63f, -180f, 293f, 164f);
    internal static readonly Spot Shield = new(-83f, -353f, 274f, 164f);
}
