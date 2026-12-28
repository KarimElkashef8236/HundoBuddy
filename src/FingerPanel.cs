using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>One finger button: a copy of a real button in the Cyclops, which it presses.</summary>
internal sealed class FingerPlate
{
    internal enum Look { Missing, Off, Ready }

    public Behaviour Button;                 // The real one. The game switches it off while it does nothing.
    public UnityEvent Click;                 // What the game's own click on it runs.
    public GameObject Upgrade;               // Hidden by the game while the ship lacks the module. Null when it needs none.
    public Image Real, Copy;
    public HelmPadLayout.Spot Spot;
    public Image RealIcon, Icon;             // The turning screw on the engine button.
    public TextMeshProUGUI RealCount, Count; // The number of decoys.
    public Look State;
    public float BlockedUntil, LitUntil;
    public string Sound = SoundStock.Button; // What pressing it sounds like.
    public float PressedAt = -1f;
    public float TouchedAt = -1f, Through;   // When a fingertip was last on it, and how many metres through the panel. For keys that move.

    public bool IsMissing => Upgrade && !Upgrade.activeSelf;
}

/// <summary>A flat piece of air with finger buttons on it.</summary>
internal sealed class FingerPanel
{
    public Transform Root;
    public readonly List<FingerPlate> Plates = new();
    public readonly FingerPress[] Fingers = { new(), new() }; // Left and right hand.
    public readonly Vector3[] Tips = new Vector3[2];          // Where their tips were in the last frame.
}

/// <summary>
/// Copies of the Cyclops's buttons that you press with a fingertip: what the pilot's pad (HelmPad) and the copilot's
/// (CopilotPad) have in common. Each of them says where its buttons are and when they work.
///
/// The copies are drawn with the pictures of the real buttons, and pressing one presses the real one, so Nitrox shares
/// it with your friend like any other press. They have no raycaster, so the laser goes through them.
/// </summary>
internal sealed class FingerPad
{
    private sealed class Finger
    {
        public Haptics.Hand Hand;
        public Transform Middle, Tip;
        public GameObject Controller;
        public readonly ControllerTracking Tracking = new();
    }

    private const float TipBeyondJoint = 0.02f;
    private const float BlockFor = 0.5f, LightFor = 0.15f, LookAgain = 1f;

    private readonly string _name;
    private readonly Finger[] _fingers = { new() { Hand = Haptics.Hand.Left }, new() { Hand = Haptics.Hand.Right } };
    private GameObject _root;
    private float _lookAt;

    public FingerPad(string name) => _name = name;

    public readonly List<FingerPanel> Panels = new();

    /// <summary>False before Open, after Remove, and when the ship it belonged to is gone.</summary>
    public bool Exists => _root;

    /// <summary>What all of it hangs on, or null.</summary>
    public Transform Root => _root ? _root.transform : null;

    // ---------- Pressing ----------

    /// <summary>Forgets where the fingertips were, for as long as they shouldn't press anything.</summary>
    public void Lost()
    {
        foreach (FingerPanel panel in Panels)
        {
            foreach (FingerPress press in panel.Fingers)
            {
                press.Lost();
            }
        }
    }

    /// <summary>Follows your fingertips and presses what they go through.</summary>
    /// <param name="isBusy">Whether a hand is doing something else now, so that it presses nothing.</param>
    public void Follow(float now, Func<Haptics.Hand, bool> isBusy)
    {
        if (now >= _lookAt)
        {
            _lookAt = now + LookAgain;
            FindControllers();
        }
        foreach (Finger finger in _fingers)
        {
            bool free = finger.Tip && finger.Middle && finger.Controller && finger.Tracking.IsTracked(finger.Controller, now)
                        && !isBusy(finger.Hand);
            Vector3 joint = free ? finger.Tip.position : default;
            Vector3 tip = free ? joint + (joint - finger.Middle.position).normalized * TipBeyondJoint : default;
            foreach (FingerPanel panel in Panels)
            {
                Touch(panel, finger.Hand, free, tip, now);
            }
        }
    }

    /// <summary>
    /// Follows something else that presses, where no hand of the game can be followed: in the hall of the games, where your
    /// controllers have a bat or a cue in them and are read in another way.
    /// </summary>
    /// <param name="tip">In the world.</param>
    /// <param name="hand">The one that feels it.</param>
    public void Follow(Vector3 tip, Haptics.Hand hand, float now)
    {
        foreach (FingerPanel panel in Panels)
        {
            Touch(panel, hand, true, tip, now);
            panel.Fingers[hand == Haptics.Hand.Left ? 1 : 0].Lost();
        }
    }

    private static void Touch(FingerPanel panel, Haptics.Hand hand, bool free, Vector3 tip, float now)
    {
        FingerPress press = panel.Fingers[(int)hand];
        if (!free)
        {
            press.Lost();
            return;
        }
        // In the panel's own axes, which move with the ship: x and y along it, z through it. Your hand hangs from the
        // ship as well, so its place from the last frame still fits.
        Vector3 at = panel.Root.InverseTransformPoint(tip);
        bool through = press.Step(now, at.z * panel.Root.localScale.z); // Metres, also on a panel that is larger than others.
        Vector3 before = panel.Tips[(int)hand];
        panel.Tips[(int)hand] = at;
        at = through ? FingerPress.Through(before, at) : at;
        FingerPlate plate = null;
        foreach (FingerPlate candidate in panel.Plates)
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
        float depth = at.z * HelmPadLayout.UnitSize;
        plate.Through = plate.TouchedAt == now ? Mathf.Max(plate.Through, depth) : depth;
        plate.TouchedAt = now;
        if (press.Near)
        {
            plate.LitUntil = Mathf.Max(plate.LitUntil, now + 0.05f);
        }
        if (through && now >= plate.BlockedUntil)
        {
            plate.BlockedUntil = now + BlockFor;
            Press(plate, hand, now);
        }
    }

    internal static void Press(FingerPlate plate, Haptics.Hand hand, float now)
    {
        if (plate.State != FingerPlate.Look.Ready || !plate.Button || !plate.Button.enabled || !plate.Button.gameObject.activeInHierarchy)
        {
            Haptics.Buzz(hand, 0.02f, 40f, 0.15f); // Felt, but it does nothing now.
            return;
        }
        plate.LitUntil = now + LightFor;
        plate.PressedAt = now;
        Haptics.Buzz(hand, 0.05f, 120f, 0.6f);
        SoundStock.Play(plate.Sound, plate.Copy.transform.position);
        // Last, because it can do anything, such as open the cameras. This is what the game's own click runs.
        plate.Click.Invoke();
    }

    // ---------- Showing the real buttons' state ----------

    /// <summary>Draws a button the way the real one looks now.</summary>
    public static void Show(FingerPlate plate, FingerPlate.Look state, float alpha, float now)
    {
        plate.State = state;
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

    public static float Alpha(FingerPlate.Look look) =>
        look switch { FingerPlate.Look.Ready => 1f, FingerPlate.Look.Off => 0.3f, _ => 0.08f };

    /// <summary>Unity ignores these when nothing changed, so doing it every frame costs little.</summary>
    private static void Copy(Image from, Image to, float alpha)
    {
        to.sprite = from.sprite;
        Color color = from.color;
        color.a = alpha; // The real one is also faded in and out by animations that don't matter here.
        to.color = color;
    }

    // ---------- Building ----------

    /// <summary>Starts an empty pad that hangs in this ship or vehicle.</summary>
    public void Open(Component ship)
    {
        Remove();
        _root = new GameObject(_name);
        _root.transform.SetParent(ship.transform, false);
        _lookAt = 0f;
        FindFingers();
    }

    /// <summary>Hangs all of it on something else, with everything on it as it is.</summary>
    public void MoveTo(Transform on)
    {
        _root.transform.SetParent(on, false);
        Lost();
    }

    /// <summary>A panel at this place in the world. From there on it moves with the ship.</summary>
    /// <param name="rotation">Its z axis points away from whoever reads it.</param>
    public FingerPanel AddPanel(Vector3 position, Quaternion rotation)
    {
        var made = new GameObject("Panel", typeof(RectTransform), typeof(Canvas));
        made.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var panel = new FingerPanel { Root = made.transform };
        panel.Root.SetPositionAndRotation(position, rotation);
        panel.Root.localScale = Vector3.one * HelmPadLayout.UnitSize;
        panel.Root.SetParent(_root.transform, true);
        Panels.Add(panel);
        return panel;
    }

    /// <summary>A copy of one of the ship's buttons. Null when it isn't as expected.</summary>
    public static FingerPlate Add(FingerPanel panel, Component real, HelmPadLayout.Spot spot)
    {
        LeftHandButton button = real ? real.GetComponent<LeftHandButton>() : null;
        return Add(panel, real, button, button ? button.onClick : null, spot);
    }

    /// <param name="real">Where the real button's picture is.</param>
    public static FingerPlate Add(FingerPanel panel, Component real, Behaviour button, UnityEvent click, HelmPadLayout.Spot spot)
    {
        Image image = real ? real.GetComponent<Image>() : null;
        if (!button || click == null || !image)
        {
            Plugin.LogOnce("helm-pad-button", "One of the Cyclops's helm buttons wasn't found, so it has no finger button.");
            return null;
        }
        // A dark card behind it, because the pictures are mostly see-through.
        Image card = AddImage("Card", panel.Root, spot);
        card.color = new Color(0.01f, 0.05f, 0.08f, 0.55f);
        Image copy = AddImage("Button", panel.Root, spot);
        copy.material = image.material;
        var plate = new FingerPlate { Button = button, Click = click, Real = image, Copy = copy, Spot = spot };
        panel.Plates.Add(plate);
        return plate;
    }

    /// <summary>A button of its own, without a real one behind it.</summary>
    /// <param name="picture">Where its picture is on the card.</param>
    public static FingerPlate AddOwn(FingerPanel panel, HelmPadLayout.Spot spot, HelmPadLayout.Spot picture, UnityAction press, out Image card)
    {
        card = AddImage("Card", panel.Root, spot);
        Image image = AddImage("Button", panel.Root, picture);
        var click = new UnityEvent();
        click.AddListener(press);
        return new FingerPlate { Button = image, Click = click, Real = image, Copy = image, Spot = spot };
    }

    /// <summary>A second picture in the middle of a button.</summary>
    public static void AddIcon(FingerPlate plate, Transform icon)
    {
        Image real = icon ? icon.GetComponent<Image>() : null;
        if (real)
        {
            plate.RealIcon = real;
            Rect size = ((RectTransform)icon).rect;
            plate.Icon = AddImage("Icon", plate.Copy.transform, new HelmPadLayout.Spot(0f, 0f, size.width, size.height));
            plate.Icon.material = real.material;
        }
    }

    public static void AddCount(FingerPlate plate, TextMeshProUGUI real)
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

    public void Remove()
    {
        if (_root)
        {
            UnityEngine.Object.Destroy(_root);
        }
        _root = null;
        Panels.Clear();
    }

    // ---------- Your fingers ----------

    private void FindFingers()
    {
        Transform body = Player.main.armsController ? Player.main.armsController.transform : null;
        _fingers[0].Middle = Bone(body, "L", "point_mid");
        _fingers[0].Tip = Bone(body, "L", "point_mid/hand_L_point_tip");
        _fingers[1].Middle = Bone(body, "R", "point_mid");
        _fingers[1].Tip = Bone(body, "R", "point_mid/hand_R_point_tip_rig");
        if (!_fingers[0].Tip || !_fingers[1].Tip)
        {
            Plugin.LogOnce("helm-pad-finger", "Your index finger wasn't found, so the finger buttons at the helm can't be pressed with that hand.");
        }
    }

    /// <summary>SubmersedVR moves the hand out of the elbow, but not in every version.</summary>
    internal static Transform Bone(Transform body, string side, string bone)
    {
        string arm = $"export_skeleton/head_rig/neck/chest/clav_{side}/clav_{side}_aim/shoulder_{side}/";
        string finger = $"hand_{side}/hand_{side}_point_base/hand_{side}_{bone}";
        Transform found = body ? body.Find(arm + finger) : null;
        return found || !body ? found : body.Find($"{arm}elbow_{side}/{finger}");
    }

    /// <summary>The objects SteamVR moves. SubmersedVR hangs its hand targets under them.</summary>
    private void FindControllers()
    {
        bool found = HandSync.LocalHands(out Transform left, out Transform right);
        _fingers[0].Controller = found && left.parent ? left.parent.gameObject : null;
        _fingers[1].Controller = found && right.parent ? right.parent.gameObject : null;
    }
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

    /// <summary>
    /// Where a tip went through the panel between two frames. A quick finger that comes from the side is centimetres
    /// further by the time it is seen behind it, and that may be over another button.
    /// </summary>
    /// <param name="before">In front of the panel, in its axes, so below 0 along z.</param>
    /// <param name="after">In it or behind it.</param>
    internal static Vector3 Through(Vector3 before, Vector3 after)
    {
        float share = before.z / (before.z - after.z);
        return new Vector3(before.x + (after.x - before.x) * share, before.y + (after.y - before.y) * share, after.z);
    }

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
