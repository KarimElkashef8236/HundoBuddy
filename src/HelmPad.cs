using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
    private enum Look { Missing, Off, Ready }

    private sealed class Plate
    {
        public LeftHandButton Button;
        public Image Real, Copy;
        public HelmPadLayout.Spot Spot;
        public CyclopsEngineChangeState Engine;  // Only for the engine button.
        public bool NeedsEngine, CanBeMissing;
        public Image RealIcon, Icon;             // The turning screw on the engine button.
        public TextMeshProUGUI RealCount, Count; // The number of decoys.
        public Look Look;
        public float BlockedUntil, LitUntil;
    }

    private sealed class Panel
    {
        public Transform Root;
        public readonly List<Plate> Plates = new();
        public readonly FingerPress[] Fingers = { new(), new() }; // Left and right hand.
    }

    private sealed class Finger
    {
        public Haptics.Hand Hand;
        public Transform Middle, Tip;
        public GameObject Controller;
        public readonly ControllerTracking Tracking = new();
    }

    private const float TipBeyondJoint = 0.02f;
    private const float BlockFor = 0.5f, LightFor = 0.15f, StartsWithin = 8f, LookAgain = 1f;
    private const string Click = "event:/sub/cyclops/interface_select"; // Nitrox doesn't pass this one on.

    private static readonly Panel[] Panels = { new(), new() };
    private static readonly Finger[] Fingers = { new() { Hand = Haptics.Hand.Left }, new() { Hand = Haptics.Hand.Right } };

    private static ConfigEntry<bool> _on;
    private static AccessTools.FieldRef<CyclopsEngineChangeState, bool> _starting, _justPressed;
    private static FMODAsset _click;
    private static GameObject _root;
    private static SubRoot _ship;
    private static CyclopsMotorMode _motor;
    private static float _startingSince, _lookAt;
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
        if (!_root)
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
            foreach (Panel panel in Panels)
            {
                foreach (FingerPress press in panel.Fingers)
                {
                    press.Lost();
                }
            }
            return;
        }
        float now = Time.unscaledTime;
        if (now >= _lookAt)
        {
            _lookAt = now + LookAgain;
            FindControllers();
        }
        foreach (Finger finger in Fingers)
        {
            bool free = finger.Tip && finger.Middle && finger.Controller && finger.Tracking.IsTracked(finger.Controller, now)
                        && !HoldsWheel(finger.Hand);
            Vector3 joint = free ? finger.Tip.position : default;
            Vector3 tip = free ? joint + (joint - finger.Middle.position).normalized * TipBeyondJoint : default;
            foreach (Panel panel in Panels)
            {
                Touch(panel, finger, free, tip, now);
            }
        }
    }

    /// <summary>Whether a hand is on the steering wheel, where its fingers sweep past the buttons.</summary>
    private static bool HoldsWheel(Haptics.Hand hand) => HelmWheel.IsHolding(hand == Haptics.Hand.Left);

    // ---------- Pressing ----------

    private static void Touch(Panel panel, Finger finger, bool free, Vector3 tip, float now)
    {
        FingerPress press = panel.Fingers[(int)finger.Hand];
        if (!free)
        {
            press.Lost();
            return;
        }
        // In the panel's own axes, which move with the ship: x and y along it, z through it. Your hand hangs from the
        // ship as well, so its place from the last frame still fits.
        Vector3 at = panel.Root.InverseTransformPoint(tip);
        bool through = press.Step(now, at.z * HelmPadLayout.UnitSize);
        Plate plate = null;
        foreach (Plate candidate in panel.Plates)
        {
            if (candidate.Spot.Contains(at.x, at.y))
            {
                plate = candidate;
                break;
            }
        }
        if (plate == null)
        {
            return;
        }
        if (press.Near)
        {
            plate.LitUntil = Mathf.Max(plate.LitUntil, now + 0.05f);
        }
        if (through && now >= plate.BlockedUntil)
        {
            plate.BlockedUntil = now + BlockFor;
            Press(plate, finger.Hand, now);
        }
    }

    private static void Press(Plate plate, Haptics.Hand hand, float now)
    {
        if (plate.Look != Look.Ready || !plate.Button || !plate.Button.enabled || !plate.Button.gameObject.activeInHierarchy)
        {
            Haptics.Buzz(hand, 0.02f, 40f, 0.15f); // Felt, but it does nothing now.
            return;
        }
        plate.LitUntil = now + LightFor;
        Haptics.Buzz(hand, 0.05f, 120f, 0.6f);
        if (!_click)
        {
            _click = ScriptableObject.CreateInstance<FMODAsset>();
            _click.path = Click;
        }
        FMODUWE.PlayOneShot(_click, plate.Copy.transform.position);
        // Last, because it can do anything, such as open the cameras. This is what the game's own click runs.
        plate.Button.onClick.Invoke();
    }

    // ---------- Showing the real buttons' state ----------

    private static void Refresh()
    {
        float now = Time.unscaledTime;
        foreach (Panel panel in Panels)
        {
            foreach (Plate plate in panel.Plates)
            {
                if (!plate.Real || !plate.Button)
                {
                    continue; // The ship is falling apart.
                }
                bool starting = plate.Engine && Starting(plate.Engine, now);
                bool works = plate.Button.enabled && (!plate.NeedsEngine || _motor.engineOn) && !starting
                             && !(plate.Engine && _justPressed(plate.Engine));
                plate.Look = plate.CanBeMissing && !plate.Button.gameObject.activeSelf ? Look.Missing : works ? Look.Ready : Look.Off;
                float alpha = starting ? 0.35f + 0.65f * Mathf.PingPong(now * 2f, 1f) : Alpha(plate.Look);
                Copy(plate.Real, plate.Copy, alpha);
                plate.Copy.transform.localScale = Vector3.one * (now < plate.LitUntil ? 1.08f : 1f);
                if (plate.Icon && plate.RealIcon)
                {
                    Copy(plate.RealIcon, plate.Icon, alpha);
                    plate.Icon.transform.localRotation = plate.RealIcon.transform.localRotation;
                }
                if (plate.Count && plate.RealCount)
                {
                    plate.Count.text = plate.RealCount.text;
                    plate.Count.alpha = alpha;
                }
            }
        }
    }

    /// <summary>
    /// The engine takes five seconds to start. Another press in that time would start it a second time, so the button
    /// blinks and waits. Not for ever, in case it never starts.
    /// </summary>
    private static bool Starting(CyclopsEngineChangeState engine, float now)
    {
        if (!_starting(engine) || _motor.engineOn)
        {
            _startingSince = now;
            return false;
        }
        return now - _startingSince < StartsWithin;
    }

    private static float Alpha(Look look) => look switch { Look.Ready => 1f, Look.Off => 0.3f, _ => 0.08f };

    /// <summary>Unity ignores these when nothing changed, so doing it every frame costs little.</summary>
    private static void Copy(Image from, Image to, float alpha)
    {
        to.sprite = from.sprite;
        Color color = from.color;
        color.a = alpha; // The real one is also faded in and out by animations that don't matter here.
        to.color = color;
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
        _ship = ship;
        _motor = helm.motorMode;
        _startingSince = Time.unscaledTime;
        _root = new GameObject("HundoBuddyHelmPad");
        _root.transform.SetParent(ship.transform, false);

        Transform seat = chair.sittingPosition;
        AddPanel(Panels[0], seat, HelmPadLayout.LeftCentre);
        AddPanel(Panels[1], seat, HelmPadLayout.RightCentre);
        CyclopsEngineChangeState engine = helm.GetComponentInChildren<CyclopsEngineChangeState>(true);
        Plate plate = Add(Panels[0], engine, HelmPadLayout.Engine);
        if (plate != null)
        {
            plate.Engine = engine;
            AddScrew(plate, engine.screwIcon);
        }
        foreach (CyclopsMotorModeButton speed in helm.GetComponentsInChildren<CyclopsMotorModeButton>(true))
        {
            plate = Add(Panels[0], speed, HelmPadLayout.Speeds[Mathf.Clamp((int)speed.motorModeIndex, 0, HelmPadLayout.Speeds.Length - 1)]);
            if (plate != null)
            {
                plate.NeedsEngine = true;
            }
        }
        Add(Panels[1], helm.GetComponentInChildren<CyclopsExternalCamsButton>(true), HelmPadLayout.Cameras);
        Add(Panels[1], helm.GetComponentInChildren<CyclopsSilentRunningAbilityButton>(true), HelmPadLayout.Silent);
        CyclopsDecoyLaunchButton decoy = helm.GetComponentInChildren<CyclopsDecoyLaunchButton>(true);
        plate = Add(Panels[1], decoy, HelmPadLayout.Decoy);
        if (plate != null)
        {
            AddCount(plate, decoy.decoyCountText);
        }
        foreach (Plate upgrade in new[]
                 {
                     Add(Panels[1], helm.GetComponentInChildren<CyclopsSonarButton>(true), HelmPadLayout.Sonar),
                     Add(Panels[1], helm.GetComponentInChildren<CyclopsShieldButton>(true), HelmPadLayout.Shield),
                 })
        {
            if (upgrade != null)
            {
                upgrade.CanBeMissing = true;
            }
        }
        FindFingers();
        _lookAt = 0f;
        return true;
    }

    /// <summary>What the engine button knows but keeps to itself.</summary>
    internal static bool Resolve()
    {
        _starting ??= AccessTools.FieldRefAccess<CyclopsEngineChangeState, bool>("startEngine");
        _justPressed ??= AccessTools.FieldRefAccess<CyclopsEngineChangeState, bool>("invalidButton");
        return _starting != null && _justPressed != null;
    }

    private static void AddPanel(Panel panel, Transform seat, Vector3 centre)
    {
        var made = new GameObject("Panel", typeof(RectTransform), typeof(Canvas));
        made.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        panel.Root = made.transform;
        // Measured from the seat, then fixed to the ship: the seat itself is moved a little by the wheel's animation.
        panel.Root.SetPositionAndRotation(seat.position + seat.rotation * centre,
            seat.rotation * Quaternion.LookRotation(centre - HelmPadLayout.Eyes, Vector3.up));
        panel.Root.localScale = Vector3.one * HelmPadLayout.UnitSize;
        panel.Root.SetParent(_root.transform, true);
        panel.Plates.Clear();
        foreach (FingerPress finger in panel.Fingers)
        {
            finger.Lost();
        }
    }

    private static Plate Add(Panel panel, Component real, HelmPadLayout.Spot spot)
    {
        LeftHandButton button = real ? real.GetComponent<LeftHandButton>() : null;
        Image image = real ? real.GetComponent<Image>() : null;
        if (!button || !image)
        {
            Plugin.LogOnce("helm-pad-button", "One of the Cyclops's helm buttons wasn't found, so it has no finger button.");
            return null;
        }
        // A dark card behind it, because the pictures are mostly see-through.
        Image card = AddImage("Card", panel.Root, spot);
        card.color = new Color(0.01f, 0.05f, 0.08f, 0.55f);
        Image copy = AddImage("Button", panel.Root, spot);
        copy.material = image.material;
        var plate = new Plate { Button = button, Real = image, Copy = copy, Spot = spot };
        panel.Plates.Add(plate);
        return plate;
    }

    private static void AddScrew(Plate plate, Transform screw)
    {
        Image real = screw ? screw.GetComponent<Image>() : null;
        if (real)
        {
            plate.RealIcon = real;
            Rect size = ((RectTransform)screw).rect;
            plate.Icon = AddImage("Screw", plate.Copy.transform, new HelmPadLayout.Spot(0f, 0f, size.width, size.height));
            plate.Icon.material = real.material;
        }
    }

    private static void AddCount(Plate plate, TextMeshProUGUI real)
    {
        if (!real)
        {
            return;
        }
        var made = new GameObject("Count", typeof(RectTransform));
        Vector2 at = real.rectTransform.anchoredPosition;
        Rect size = real.rectTransform.rect;
        Place((RectTransform)made.transform, plate.Copy.transform, new HelmPadLayout.Spot(at.x, at.y, size.width, size.height));
        TextMeshProUGUI count = made.AddComponent<TextMeshProUGUI>();
        count.font = real.font;
        count.fontSharedMaterial = real.fontSharedMaterial;
        count.fontSize = real.fontSize;
        count.alignment = real.alignment;
        count.enableWordWrapping = false;
        count.raycastTarget = false;
        plate.RealCount = real;
        plate.Count = count;
    }

    private static Image AddImage(string name, Transform parent, HelmPadLayout.Spot spot)
    {
        var made = new GameObject(name, typeof(RectTransform));
        Place((RectTransform)made.transform, parent, spot);
        Image image = made.AddComponent<Image>();
        image.raycastTarget = false;
        return image;
    }

    private static void Place(RectTransform made, Transform parent, HelmPadLayout.Spot spot)
    {
        made.SetParent(parent, false);
        made.anchoredPosition = new Vector2(spot.X, spot.Y);
        made.sizeDelta = new Vector2(spot.Width, spot.Height);
    }

    // ---------- Your fingers ----------

    private static void FindFingers()
    {
        Transform body = Player.main.armsController ? Player.main.armsController.transform : null;
        Fingers[0].Middle = Bone(body, "L", "point_mid");
        Fingers[0].Tip = Bone(body, "L", "point_mid/hand_L_point_tip");
        Fingers[1].Middle = Bone(body, "R", "point_mid");
        Fingers[1].Tip = Bone(body, "R", "point_mid/hand_R_point_tip_rig");
        if (!Fingers[0].Tip || !Fingers[1].Tip)
        {
            Plugin.LogOnce("helm-pad-finger", "Your index finger wasn't found, so the finger buttons at the helm can't be pressed with that hand.");
        }
    }

    /// <summary>SubmersedVR moves the hand out of the elbow, but not in every version.</summary>
    private static Transform Bone(Transform body, string side, string bone)
    {
        string arm = $"export_skeleton/head_rig/neck/chest/clav_{side}/clav_{side}_aim/shoulder_{side}/";
        string finger = $"hand_{side}/hand_{side}_point_base/hand_{side}_{bone}";
        Transform found = body ? body.Find(arm + finger) : null;
        return found || !body ? found : body.Find($"{arm}elbow_{side}/{finger}");
    }

    /// <summary>The objects SteamVR moves. SubmersedVR hangs its hand targets under them.</summary>
    private static void FindControllers()
    {
        bool found = HandSync.LocalHands(out Transform left, out Transform right);
        Fingers[0].Controller = found && left.parent ? left.parent.gameObject : null;
        Fingers[1].Controller = found && right.parent ? right.parent.gameObject : null;
    }

    public static void Remove()
    {
        if (_ship is null && _root is null)
        {
            return;
        }
        if (_root)
        {
            UnityEngine.Object.Destroy(_root);
        }
        _root = null;
        _ship = null;
        _motor = null;
        foreach (Panel panel in Panels)
        {
            panel.Root = null;
            panel.Plates.Clear();
        }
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

/// <summary>
/// Decides when a fingertip presses a flat panel: it has to come from the front and go through it at some speed, and
/// then come well out again before it counts once more. A hand that rests in it, comes from behind or appears in the
/// middle of it presses nothing.
/// </summary>
internal sealed class FingerPress
{
    internal const float Out = 0.03f;      // Metres in front of the panel before it can press again.
    internal const float MinSpeed = 0.05f; // Metres per second through it.
    private const float MaxStep = 0.15f;   // Metres in one frame. More than this isn't a finger, but a hand that jumped.
    private const float Forget = 0.1f;     // Seconds without a reading.
    private const float NearBy = 0.05f;

    private bool _known, _armed;
    private float _at, _depth;

    /// <summary>In front of the panel and close, so it is about to press.</summary>
    public bool Near => _known && _armed && _depth < 0f && _depth > -NearBy;

    /// <summary>No finger to follow right now.</summary>
    public void Lost() => _known = _armed = false;

    /// <param name="depth">Metres the fingertip is through the panel, so below 0 in front of it.</param>
    /// <returns>True in the one frame in which it presses.</returns>
    public bool Step(float now, float depth)
    {
        float seconds = now - _at, step = depth - _depth;
        bool follows = _known && seconds > 0f && seconds < Forget && Math.Abs(step) < MaxStep;
        bool press = follows && _armed && _depth < 0f && depth >= 0f && step / seconds >= MinSpeed;
        if (depth >= 0f || !follows)
        {
            _armed = false;
        }
        if (depth <= -Out)
        {
            _armed = true;
        }
        _known = true;
        _at = now;
        _depth = depth;
        return press;
    }
}
