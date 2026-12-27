using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// A panel on a wall of the ship with buttons for everyone: in VR for a fingertip or the laser, on a monitor for the
/// crosshair. Only you see it, and pressing its buttons is up to whoever made it.
///
/// Laser and crosshair are the game's own pointing. It only finds things with a collider, so each button has a thin one.
/// It is a trigger, so nobody bumps into it and it isn't in the way when you build.
/// </summary>
internal sealed class WallPanel
{
    private const float Depth = 40f; // Of a button's collider, in the panel's units.

    internal static readonly Color Paper = new(0.01f, 0.05f, 0.08f, 0.9f), Edge = new(0.3f, 0.8f, 1f, 0.7f),
        Letters = new(0.86f, 0.93f, 0.95f), Faint = new(0.55f, 0.72f, 0.78f), Rest = new(0.05f, 0.17f, 0.23f, 0.95f),
        Off = new(0.03f, 0.09f, 0.12f, 0.95f), Chosen = new(0.1f, 0.4f, 0.52f, 0.95f), Lit = new(0.16f, 0.58f, 0.75f, 1f);

    // Whether a hand is doing something else. A tool is in the right one, and that hand's trigger uses it.
    private static readonly Func<Haptics.Hand, bool> IsBusy = hand =>
        (hand == Haptics.Hand.Right && Inventory.main && Inventory.main.GetHeld() != null)
        || HandDesk.Busy((int)hand) || ShipHands.IsHolding(hand == Haptics.Hand.Left);

    private readonly FingerPad _pad;
    private readonly List<WallButton> _buttons = new();
    private readonly List<Vector3> _planes = new(); // How far each of the pad's panels is from the first, in metres.

    public WallPanel(string name) => _pad = new FingerPad(name);

    /// <summary>False before Open, after Remove, and when its ship is gone.</summary>
    public bool Exists => _pad.Exists;

    public Transform Root { get; private set; }

    /// <summary>An empty panel, measured in units of 0.4 millimetres from its middle.</summary>
    /// <param name="middle">In the ship's axes, like the way it is turned: z points away from whoever reads it.</param>
    public void Open(SubRoot ship, Vector3 middle, Quaternion turn, float width, float height)
    {
        Remove();
        _pad.Open(ship);
        Root = _pad.AddPanel(ship.transform.TransformPoint(middle), ship.transform.rotation * turn).Root;
        _planes.Add(Vector3.zero);
        Box(Root, new HelmPadLayout.Spot(0f, 0f, width, height), Paper);
        const float Line = 6f;
        Box(Root, new HelmPadLayout.Spot(0f, height / 2f, width, Line), Edge);
        Box(Root, new HelmPadLayout.Spot(0f, -height / 2f, width, Line), Edge);
        Box(Root, new HelmPadLayout.Spot(-width / 2f, 0f, Line, height), Edge);
        Box(Root, new HelmPadLayout.Spot(width / 2f, 0f, Line, height), Edge);
    }

    public void Remove()
    {
        _pad.Remove();
        _buttons.Clear();
        _planes.Clear();
        Root = null;
    }

    /// <summary>One more sheet of air to press buttons on, side by side with the panel. For keys that stand out of it.</summary>
    /// <param name="off">From the middle of the panel, in metres and in its axes.</param>
    public FingerPanel AddPlane(Vector3 off)
    {
        FingerPanel plane = _pad.AddPanel(Root.TransformPoint(off / HelmPadLayout.UnitSize), Root.rotation);
        _planes.Add(off);
        return plane;
    }

    /// <summary>Hangs it somewhere else in the same ship.</summary>
    /// <param name="middle">As for Open.</param>
    public void MoveTo(Vector3 middle, Quaternion turn)
    {
        for (int i = 0; i < _planes.Count; i++)
        {
            Transform plane = _pad.Panels[i].Root;
            plane.localPosition = middle + turn * _planes[i];
            plane.localRotation = turn;
        }
        _pad.Lost();
    }

    /// <summary>Hidden, there is nothing to see, to point at or to press.</summary>
    public void Show(bool isShown)
    {
        foreach (FingerPanel plane in _pad.Panels)
        {
            plane.Root.gameObject.SetActive(isShown);
        }
        _pad.Lost();
    }

    /// <summary>Every frame while it exists.</summary>
    /// <param name="near">Whether you are close enough to touch it.</param>
    public void Tick(float now, bool near)
    {
        Player player = Player.main;
        if (near && Hooks.SubmersedVr && XRSettings.enabled && HelmControls.HandsFree() && player && !player.GetPDA().isInUse)
        {
            _pad.Follow(now, IsBusy);
        }
        else
        {
            _pad.Lost();
        }
        foreach (WallButton button in _buttons)
        {
            if (button)
            {
                button.Plate.Copy.color = now < button.Plate.LitUntil ? Lit : button.IsChosen ? Chosen : button.IsOff ? Off : Rest;
            }
        }
    }

    // ---------- What is on it ----------

    public static Image Box(Transform parent, HelmPadLayout.Spot spot, Color color)
    {
        Image image = Make<Image>("Box", parent, spot);
        image.color = color;
        return image;
    }

    /// <summary>A line of text that shrinks when it doesn't fit.</summary>
    public static TextMeshProUGUI Text(Transform parent, HelmPadLayout.Spot spot, float size, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI text = Make<TextMeshProUGUI>("Text", parent, spot);
        text.font = HandReticle.main.compTextHand.font;
        text.fontSize = text.fontSizeMax = size;
        text.fontSizeMin = size * 0.6f;
        text.enableAutoSizing = true;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Truncate;
        text.alignment = alignment;
        text.color = Letters;
        return text;
    }

    /// <summary>A button. What is written on it goes into its Plate.Copy.</summary>
    /// <param name="hint">What the laser and the crosshair say it does. Asked while they point at it.</param>
    public WallButton Button(HelmPadLayout.Spot spot, Func<string> hint, UnityAction pressed) =>
        Button(_pad.Panels[0], spot, hint, pressed);

    /// <summary>A button for something that is there already, such as a key of the housing. There is nothing to see of it.</summary>
    /// <param name="plane">From AddPlane, or null for one that only the laser and the crosshair press.</param>
    public WallButton Unseen(FingerPanel plane, HelmPadLayout.Spot spot, Func<string> hint, UnityAction pressed)
    {
        WallButton button = Button(plane ?? _pad.Panels[0], spot, hint, pressed);
        button.Plate.Copy.enabled = false;
        button.Plate.Button = button; // A finger only presses what is switched on.
        if (plane == null)
        {
            _pad.Panels[0].Plates.Remove(button.Plate);
        }
        return button;
    }

    private WallButton Button(FingerPanel plane, HelmPadLayout.Spot spot, Func<string> hint, UnityAction pressed)
    {
        Image image = Box(plane.Root, spot, Rest);
        var click = new UnityEvent();
        click.AddListener(pressed);
        var plate = new FingerPlate { Button = image, Click = click, Copy = image, Spot = spot, State = FingerPlate.Look.Ready };
        plane.Plates.Add(plate);

        var target = new GameObject("Target") { layer = LayerID.Useable }; // The only one on which it finds triggers.
        target.transform.SetParent(image.transform, false);
        BoxCollider box = target.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(spot.Width, spot.Height, Depth);
        WallButton button = target.AddComponent<WallButton>();
        button.Plate = plate;
        button.Hint = hint;
        _buttons.Add(button);
        return button;
    }

    private static T Make<T>(string name, Transform parent, HelmPadLayout.Spot spot) where T : Graphic
    {
        var made = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)made.transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = new Vector2(spot.X, spot.Y);
        rect.sizeDelta = new Vector2(spot.Width, spot.Height);
        T graphic = made.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    internal static void PlayClick(Vector3 place) => SoundStock.Play(SoundStock.Button, place);
}

/// <summary>A button of a WallPanel, for the laser and the crosshair. A fingertip presses its plate directly.</summary>
internal sealed class WallButton : MonoBehaviour, IHandTarget
{
    private const float BlockFor = 0.3f;

    public FingerPlate Plate;
    public Func<string> Hint;
    public bool IsChosen;

    /// <summary>It looks as if it did nothing now. Pressing it is left to whoever made it, so that it can say why.</summary>
    public bool IsOff;

    /// <summary>What is written on it, for whoever wants to dim it. Null when nobody said.</summary>
    public TextMeshProUGUI Label;

    public void OnHandHover(GUIHand hand)
    {
        try
        {
            string hint = Hint();
            HandReticle.main.SetText(HandReticle.TextType.HandSubscript, string.Empty, false);
            if (hint == null)
            {
                // Nothing to press here now. The game has just written the name of the whole ship there.
                HandReticle.main.SetText(HandReticle.TextType.Hand, string.Empty, false);
                return;
            }
            Plate.LitUntil = Mathf.Max(Plate.LitUntil, Time.unscaledTime + 0.05f);
            HandReticle.main.SetText(HandReticle.TextType.Hand, hint, false, GameInput.Button.LeftHand);
            HandReticle.main.SetIcon(HandReticle.IconType.Hand);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("wall-button-hover", $"A panel on a wall of the ship can't say what its button does. {e}");
        }
    }

    public void OnHandClick(GUIHand hand)
    {
        try
        {
            float now = Time.unscaledTime;
            if (now < Plate.BlockedUntil || Hint() == null)
            {
                return;
            }
            Plate.BlockedUntil = now + BlockFor;
            Plate.LitUntil = now + 0.15f;
            SoundStock.Play(Plate.Sound, transform.position);
            Plate.Click.Invoke();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("wall-button-click", $"A button on a panel on a wall of the ship didn't work. {e}");
        }
    }
}
