using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// The panel of the ship's radio: what plays, a list to choose from, and buttons for stop, next and how loud it is.
///
/// It hangs in the air to the left of the pilot, within reach from the seat, and turns towards you, so whoever stands
/// there can use it as well. Everybody sees their own, but the radio is the same one. In VR you press it with a
/// fingertip, like the buttons at the wheel. The laser works too, and on a monitor you look at it and click. In the seat
/// the game looks for nothing to use, so there this finds the button itself.
/// </summary>
internal static class RadioPanel
{
    private const int Rows = 4;
    private const float Width = 800f, Height = 700f;                // In units of a finger panel: 0.4 millimetres.
    private const float LookEvery = 0.5f, ReadFilesEvery = 20f;     // Seconds.
    private const float Reach = 2f;                                 // Metres, like everything else you use.
    private const string ClickSound = "event:/sub/cyclops/interface_select"; // Nitrox doesn't pass this one on.

    // Not constants, so they can be tried out while the game runs.
    // In the ship's axes, where the bow is at minus z. The usual one is within a hand's reach and clear of the speed lever.
    // On a monitor the pilot sits further forward and can't turn beyond 60 degrees, so for them it moves to the bow, between
    // the ring that shows the ship and their own arm.
    private static Vector3 _place = new(0.65f, 0.73f, -23.77f), _onMonitor = new(0.612f, 0.56f, -24.47f);
    private static float _opensWithin = 3f, _closesAt = 3.8f;       // Metres from your eyes.
    private static float _turnsAt = 25f, _turnTime = 0.25f;         // Degrees, seconds.

    private static readonly Color Paper = new(0.01f, 0.06f, 0.09f, 0.9f), Line = new(0.25f, 0.72f, 0.86f);
    private static readonly Color Ink = new(0.88f, 0.94f, 0.96f), Card = new(0.05f, 0.17f, 0.22f, 0.95f), Lit = new(0.13f, 0.42f, 0.52f, 1f);
    private static readonly Color Chosen = new(0.08f, 0.3f, 0.38f, 0.95f);

    private sealed class Button
    {
        public FingerPlate Plate;
        public RadioButton Target;
        public BoxCollider Box;
        public TextMeshProUGUI Label;
        public bool IsChosen;
    }

    private static readonly FingerPad Pad = new("HundoBuddyRadio");
    private static readonly Button[] List = new Button[Rows];
    private static readonly List<Button> All = new();
    private static readonly SeatPress FromSeat = new();

    // A hand that steers, carries something or holds a tool only passes by.
    private static readonly Func<Haptics.Hand, bool> IsBusy = hand =>
        HelmWheel.IsHolding(hand == Haptics.Hand.Left) || HandDesk.Busy((int)hand)
        || (hand == Haptics.Hand.Right && Inventory.main && Inventory.main.GetHeld() != null);

    private static SubRoot _ship;
    private static FingerPanel _panel;
    private static TextMeshProUGUI _title, _state, _volume;
    private static Button _play;
    private static FMODAsset _click;
    private static int _page;
    private static float _lookAt, _filesAt;
    private static Vector3 _middle;                                 // Where it hangs now.
    private static bool _turns, _hasRig;
    private static float _rigAt;

    /// <summary>Called every frame.</summary>
    /// <param name="ship">The Cyclops you are in, or null.</param>
    public static void Tick(SubRoot ship, float now)
    {
        if (!ship)
        {
            Remove();
            return;
        }
        Vector3 middle = !XRSettings.enabled && ReferenceEquals(HelmControls.Steering(), ship) ? _onMonitor : _place;
        bool there = ReferenceEquals(ship, _ship) && Pad.Exists && middle == _middle;
        bool shown = there && _panel.Root.gameObject.activeSelf;
        if (!ShipLife.EyesIn(ship, out Vector3 eyes) || (eyes - middle).magnitude > (shown ? _closesAt : _opensWithin))
        {
            if (shown)
            {
                Pad.Lost();
                FromSeat.Lost();
                _panel.Root.gameObject.SetActive(false); // Kept: making it anew costs a frame each time.
            }
            return;
        }
        if (!there)
        {
            Remove();
            _middle = middle;
            Build(ship, eyes);
        }
        else if (!shown)
        {
            _panel.Root.localRotation = Facing(eyes);
            _panel.Root.gameObject.SetActive(true);
            _turns = false;
            _lookAt = 0f;
        }
        Turn(eyes);
        if (now >= _lookAt)
        {
            _lookAt = now + LookEvery;
            Write();
        }
        if (now >= _filesAt)
        {
            _filesAt = now + ReadFilesEvery;
            RadioFiles.ReadYours();
        }
        PointFromSeat(now);
        foreach (Button button in All)
        {
            button.Plate.Copy.color = now < button.Plate.LitUntil ? Lit : button.IsChosen ? Chosen : Card;
        }
        if (!XRSettings.enabled)
        {
            return;
        }
        if (HelmCameras.Open || CameraStand.Open || HelmSeat.Shifting || !HelmControls.HandsFree() || Player.main.GetPDA().isInUse)
        {
            Pad.Lost();
            return;
        }
        Pad.Follow(now, IsBusy);
    }

    /// <summary>
    /// At the wheel the game looks for nothing you could use, so no button hears from the laser or the crosshair there.
    /// </summary>
    private static void PointFromSeat(float now)
    {
        Button on = MayPoint(now) ? PointedAt() : null;
        if (on == null)
        {
            FromSeat.Lost();
            return;
        }
        if (_hasRig)
        {
            HelmButtons.OnSomethingElse(); // The right trigger is also the switch for the ship's lights.
        }
        on.Target.Offer();
        if (FromSeat.Comes(_hasRig, now))
        {
            on.Target.Press();
        }
    }

    private static bool MayPoint(float now)
    {
        Player player = Player.main;
        if (!ReferenceEquals(HelmControls.Steering(), _ship) || player.IsFreeToInteract() || !player.liveMixin.IsAlive())
        {
            return false; // On foot the game does all this.
        }
        if (now >= _rigAt)
        {
            _rigAt = now + 1f;
            _hasRig = Hooks.SubmersedVr && HandSync.LocalHands(out _, out _) && PointerInput.Resolve();
        }
        // The laser comes out of the right hand, also when that hand is steering and points wherever the wheel takes it.
        bool steers = _hasRig && HelmWheel.IsHolding(left: false);
        return !steers && HelmControls.HandsFree() && !HelmControls.Typing() && !HelmSeat.Shifting && !HelmCameras.Open
               && !CameraStand.Open && !HelmButtons.OnButton && !SeaMapPointing.OnButton && !FriendScreen.TakesPress
               && !player.GetPDA().isInUse;
    }

    private static Button PointedAt()
    {
        Transform aim = _hasRig ? PointerInput.Aim() : MainCamera.camera ? MainCamera.camera.transform : null;
        if (!aim)
        {
            return null;
        }
        var ray = new Ray(aim.position, aim.forward);
        Button nearest = null;
        float reach = Reach;
        foreach (Button button in All)
        {
            if (button.Box.gameObject.activeInHierarchy && button.Box.Raycast(ray, out RaycastHit hit, reach))
            {
                nearest = button;
                reach = hit.distance;
            }
        }
        return nearest;
    }

    public static void Remove()
    {
        if (_ship is null)
        {
            return;
        }
        Pad.Remove();
        FromSeat.Lost();
        All.Clear();
        _ship = null;
        _panel = null;
    }

    /// <summary>Turns it towards you, but only once you have gone some way around it. A button shouldn't move under a finger.</summary>
    private static void Turn(Vector3 eyes)
    {
        Quaternion wanted = Facing(eyes);
        float off = Quaternion.Angle(_panel.Root.localRotation, wanted);
        _turns = off > (_turns ? 1f : _turnsAt);
        if (_turns)
        {
            _panel.Root.localRotation = Quaternion.Slerp(_panel.Root.localRotation, wanted, 1f - Mathf.Exp(-Time.deltaTime / _turnTime));
        }
    }

    /// <summary>In the ship's axes. A panel is read from the side its z points away from.</summary>
    private static Quaternion Facing(Vector3 eyes)
    {
        Vector3 away = _middle - eyes;
        return away.sqrMagnitude > 0.01f && Mathf.Abs(away.normalized.y) < 0.95f
            ? Quaternion.LookRotation(away, Vector3.up) : _panel != null ? _panel.Root.localRotation : Quaternion.identity;
    }

    // ---------- What it says ----------

    private static void Write()
    {
        ShipRadio.Set now = ShipRadio.Now;
        int piece = ShipRadio.Piece;
        RadioFiles.Own file = ShipRadio.File;
        string title = now == null ? "Ship's radio"
            : file != null ? file.Title : piece >= 0 ? RadioRules.Pieces[piece].Title : "Your friend's own music";
        string state;
        if (now == null)
        {
            state = "Off. Everybody aboard hears it.";
        }
        else if (now.Note.What == RadioNote.Says.File && (file == null || file.IsBroken))
        {
            state = piece >= 0 ? "Only your friend can hear this file." : "You can't hear this file.";
        }
        else if (RadioSpeaker.State == RadioSpeaker.Doing.Broken)
        {
            state = "This one can't be played here.";
        }
        else
        {
            double length = piece >= 0 ? RadioRules.Pieces[piece].Length * 0.001 : RadioSpeaker.Length * 0.001;
            state = length > 0 ? $"{RadioRules.Clock(Math.Min(ShipRadio.Into, length))} of {RadioRules.Clock(length)}" : "One moment.";
        }
        Set(_title, title);
        Set(_state, state);
        Set(_volume, $"Volume {Mathf.RoundToInt(Playtime.RadioVolume.Value * 100f)}%");
        Set(_play.Label, now == null ? "Play" : "Stop");
        _play.Target.Hint = now == null ? "Play the ship's radio" : "Stop the ship's radio";

        List<RadioFiles.Own> yours = RadioFiles.Yours;
        int count = RadioRules.Pieces.Length + yours.Count;
        _page = _page * Rows >= count ? 0 : _page;
        for (int i = 0; i < Rows; i++)
        {
            int at = _page * Rows + i, own = at - RadioRules.Pieces.Length;
            Button row = List[i];
            string name = at < RadioRules.Pieces.Length ? RadioRules.Pieces[at].Title : own < yours.Count ? "Mine: " + yours[own].Title : "";
            Set(row.Label, name);
            row.Target.Hint = "Play " + name;
            row.Target.gameObject.SetActive(name.Length > 0);
            row.IsChosen = now != null && (file != null ? own >= 0 && own < yours.Count && yours[own] == file : at == piece);
        }
    }

    /// <summary>TextMeshPro lays a text out anew each time it is set, also when it is the same.</summary>
    private static void Set(TextMeshProUGUI label, string text)
    {
        if (label.text != text)
        {
            label.text = text;
        }
    }

    // ---------- What the buttons do ----------

    private static void ChooseRow(int row)
    {
        int at = _page * Rows + row, own = at - RadioRules.Pieces.Length;
        List<RadioFiles.Own> yours = RadioFiles.Yours;
        if (own < 0)
        {
            ShipRadio.Choose(at);
        }
        else if (own < yours.Count)
        {
            yours[own].IsBroken = false; // Another try. You may have put another file there.
            ShipRadio.Choose(yours[own]);
        }
    }

    private static void TurnPage()
    {
        _page++; // Write goes back to the first one after the last.
    }

    // ---------- Building ----------

    private static void Build(SubRoot ship, Vector3 eyes)
    {
        _ship = ship;
        Pad.Open(ship);
        Transform hull = ship.transform;
        _panel = Pad.AddPanel(hull.TransformPoint(_middle), hull.rotation * Facing(eyes));
        Put(_panel.Root, "Paper", new HelmPadLayout.Spot(0f, 0f, Width, Height)).color = Paper;
        Put(_panel.Root, "Line", new HelmPadLayout.Spot(0f, Height / 2f - 4f, Width, 8f)).color = Line;
        _title = Write(_panel.Root, new HelmPadLayout.Spot(0f, 292f, 750f, 76f), 60f, TextAlignmentOptions.MidlineLeft);
        _title.color = Line;
        _state = Write(_panel.Root, new HelmPadLayout.Spot(-110f, 228f, 530f, 48f), 32f, TextAlignmentOptions.MidlineLeft);
        _volume = Write(_panel.Root, new HelmPadLayout.Spot(265f, 228f, 220f, 48f), 32f, TextAlignmentOptions.MidlineRight);
        for (int i = 0; i < Rows; i++)
        {
            int row = i;
            List[i] = Add(new HelmPadLayout.Spot(0f, 146f - i * 96f, 750f, 86f), "", 42f, () => ChooseRow(row));
            List[i].Label.alignment = TextAlignmentOptions.MidlineLeft;
            List[i].Label.margin = new Vector4(24f, 0f, 24f, 0f);
        }
        const float Y = -268f, High = 124f;
        _play = Add(new HelmPadLayout.Spot(-290f, Y, 170f, High), "Play", 46f, ShipRadio.PlayOrStop);
        Add(new HelmPadLayout.Spot(-108f, Y, 170f, High), "Next", 46f, ShipRadio.Next).Target.Hint = "Next piece";
        Add(new HelmPadLayout.Spot(74f, Y, 170f, High), "More", 46f, TurnPage).Target.Hint = "More to choose from";
        Add(new HelmPadLayout.Spot(221f, Y, 100f, High), "-", 70f, () => ShipRadio.Louder(-1)).Target.Hint = "Quieter, only for you";
        Add(new HelmPadLayout.Spot(328f, Y, 100f, High), "+", 70f, () => ShipRadio.Louder(1)).Target.Hint = "Louder, only for you";
        _lookAt = _filesAt = 0f;
        _turns = false;
    }

    private static Button Add(HelmPadLayout.Spot spot, string text, float size, UnityAction pressed)
    {
        Image card = Put(_panel.Root, "Button", spot);
        var click = new UnityEvent();
        click.AddListener(() =>
        {
            pressed();
            _lookAt = 0f; // So that what it did is seen at once.
        });
        // Its own object is what the laser and the crosshair find. It is a trigger, so nobody bumps into it.
        card.gameObject.layer = LayerID.Useable;
        BoxCollider box = card.gameObject.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(spot.Width, spot.Height, 10f);
        RadioButton target = card.gameObject.AddComponent<RadioButton>();
        var plate = new FingerPlate { Button = target, Click = click, Copy = card, Spot = spot, State = FingerPlate.Look.Ready };
        target.Plate = plate;
        _panel.Plates.Add(plate);
        var button = new Button { Plate = plate, Target = target, Box = box };
        button.Label = Write(card.transform, new HelmPadLayout.Spot(0f, 0f, spot.Width, spot.Height), size, TextAlignmentOptions.Midline);
        button.Label.text = text;
        All.Add(button);
        return button;
    }

    private static Image Put(Transform parent, string name, HelmPadLayout.Spot spot)
    {
        Image image = Place(parent, name, spot).AddComponent<Image>();
        image.raycastTarget = false;
        return image;
    }

    private static TextMeshProUGUI Write(Transform parent, HelmPadLayout.Spot spot, float size, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI text = Place(parent, "Text", spot).AddComponent<TextMeshProUGUI>();
        text.font = HandReticle.main.compTextHand.font;
        text.fontSize = size;
        text.color = Ink;
        text.alignment = alignment;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        return text;
    }

    private static GameObject Place(Transform parent, string name, HelmPadLayout.Spot spot)
    {
        var made = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)made.transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = new Vector2(spot.X, spot.Y);
        rect.sizeDelta = new Vector2(spot.Width, spot.Height);
        return made;
    }

    /// <summary>A click with the laser or the mouse. A fingertip makes its own.</summary>
    internal static void Clicked(FingerPlate plate)
    {
        plate.LitUntil = Time.unscaledTime + 0.15f;
        if (!_click)
        {
            _click = GameSounds.Asset(ClickSound);
        }
        FMODUWE.PlayOneShot(_click, plate.Copy.transform.position);
        plate.Click.Invoke();
    }
}

/// <summary>One button of the radio, for the laser and for the crosshair on a monitor.</summary>
internal sealed class RadioButton : MonoBehaviour, IHandTarget
{
    private static readonly HookGuard Guard = new("the buttons of the ship's radio");

    public string Hint = "";
    public FingerPlate Plate;

    public void OnHandHover(GUIHand hand)
    {
        if (hand.IsFreeToInteract())
        {
            Offer();
        }
    }

    public void OnHandClick(GUIHand hand)
    {
        if (hand.IsFreeToInteract())
        {
            Press();
        }
    }

    /// <summary>Lights it up and says what it does. Every frame while it is pointed at.</summary>
    internal void Offer()
    {
        Plate.LitUntil = Mathf.Max(Plate.LitUntil, Time.unscaledTime + 0.05f);
        HandReticle.main.SetIcon(HandReticle.IconType.Interact);
        HandReticle.main.SetText(HandReticle.TextType.Hand, Hint, false, GameInput.Button.LeftHand);
        HandReticle.main.SetText(HandReticle.TextType.HandSubscript, "", false);
    }

    internal void Press()
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            RadioPanel.Clicked(Plate);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
