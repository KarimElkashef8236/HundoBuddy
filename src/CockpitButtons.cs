using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HundoBuddy.Art;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Two small boxes of keys, left and right of the controls, for your fingertip or the laser.
///
/// In a headset the modules hide in SubmersedVR's wheel, the lights share a trigger and getting out is a button you have
/// to remember. Here everything has a picture and shows how it stands: lit while it is on or chosen, dim while it does
/// nothing. Each button does what the game's own key does, so Nitrox shares it with your friend as usual. CockpitBox draws
/// the box. Until that model is loaded, or without it, the buttons are plain lit cards.
///
/// They must never be pressed by accident. A hand on a handle, with its trigger pulled or swinging by quickly presses
/// nothing. A hand in your lap or a steel arm at work often points down here, so the laser goes right through a panel
/// until you turn your head to it. The rest is up to FingerPress: from the front, and out again.
///
/// Only in VR and only while you drive. On a monitor the game shows all this at the edge of the screen.
/// </summary>
internal static class CockpitButtons
{
    /// <summary>How a button is right now.</summary>
    private struct Face
    {
        public bool Shown, Works, Lit, Waits; // Waits: it works again in a moment.
        public TechType Icon;
        public int Number; // Below 0 for none.
    }

    private sealed class Key
    {
        public Side Side;
        public int Place;
        public FingerPlate Plate;
        public Image Card;
        public TextMeshProUGUI Label;
        public Func<Face> Read;
        public TechType Icon;
        public int Number = -1;
        public bool Shown = true;
        public BoxRules.Sign Sign;
        public string Name, Word;
    }

    /// <summary>One of the two panels, and the box around it as soon as there is one.</summary>
    private sealed class Side
    {
        public FingerPanel Panel;
        public GraphicRaycaster Laser;
        public CockpitBox Box;
        public bool IsLeft;
    }

    private const float LaserRests = 0.25f; // Seconds on the same button before a trigger presses it.
    private const float LaserFrom = 0.15f;  // Metres. Nearer than this the hand is about to touch it.
    private const float TubesEvery = 0.5f;
    private const float CalmFor = 0.15f;    // Seconds a hand has to be free and slow before it can press.

    private static float _swing = 1.2f; // Metres per second. A finger that presses is slower than this.

    // Degrees between where your head points and a panel you look at. Straight ahead is 53 in the Seamoth and 49 in the suit. The
    // suit's are nearer to where its arms work, 28 degrees from there, so you have to look right at them.
    private static float _looks = 35f, _looksInSuit = 16f;
    private static float _laserPress = 0.12f; // Seconds that a key stays in when the laser pressed it.

    private static readonly Color Resting = new(0.01f, 0.05f, 0.08f, 0.6f), Glowing = new(0.05f, 0.42f, 0.5f, 0.8f);
    private static readonly Color Unseen = new(0f, 0f, 0f, 0.004f); // The laser still finds it.

    private static readonly FingerPad Pad = new("HundoBuddyCockpitPad");
    private static readonly List<Key> Keys = new();
    private static readonly List<Side> Sides = new();
    private static readonly List<ItemsContainer> Tubes = new();
    private static readonly Vector3[] Wrists = new Vector3[2];
    private static readonly float[] BusyAt = { -100f, -100f };
    private static readonly Func<Haptics.Hand, bool> IsBusy = hand => Time.unscaledTime - BusyAt[(int)hand] < CalmFor;

    private static ConfigEntry<bool> _on, _onlyButton;
    private static Vehicle _vehicle;
    private static Transform _cabin;
    private static GameObject _lamps;
    private static bool _failed, _dressed;
    private static Key _under;
    private static float _underSince, _tubesAt;

    public static void Bind(ConfigFile config)
    {
        _on = config.Bind("Vehicles", "CockpitButtons", true,
            "In VR, show small buttons beside the controls of the Seamoth and the Prawn Suit: lights, modules, torpedoes, storage and "
            + "getting out. Press them with a fingertip, or look at one, point the laser at it and pull a trigger.");
        _onlyButton = config.Bind("Vehicles", "LightsOnlyByButton", false,
            "In VR, the right trigger no longer switches the Seamoth's lights, only the button in its cockpit does.");
    }

    /// <summary>Whether the trigger leaves the lights alone, because there is a button for them.</summary>
    public static bool HasLights(SeaMoth seamoth) => _onlyButton.Value && Pad.Exists && ReferenceEquals(seamoth, _vehicle);

    /// <summary>Whether the laser rests on a button that a trigger would press now.</summary>
    public static bool Pointed => _under != null && Time.unscaledTime - _underSince >= LaserRests;

    public static void PressPointed(int hand)
    {
        float now = Time.unscaledTime;
        if (Pointed && now >= _under.Plate.BlockedUntil)
        {
            _under.Plate.BlockedUntil = now + 0.5f;
            FingerPad.Press(_under.Plate, (Haptics.Hand)hand, now);
        }
    }

    /// <summary>Called every frame.</summary>
    /// <param name="vehicle">The one you drive, or null.</param>
    public static void Tick(Vehicle vehicle)
    {
        if (!vehicle || !_on.Value || !XRSettings.enabled)
        {
            Remove();
            return;
        }
        if (!Pad.Exists || !ReferenceEquals(vehicle, _vehicle))
        {
            if (_failed && ReferenceEquals(vehicle, _vehicle))
            {
                return; // Until you sit in another one.
            }
            Remove();
            _vehicle = vehicle;
            _failed = !Build(vehicle);
            if (_failed)
            {
                Pad.Remove();
                return;
            }
        }
        float now = Time.unscaledTime;
        if (now >= _tubesAt)
        {
            _tubesAt = now + TubesEvery;
            TorpedoChoice.FindTubes(vehicle, Tubes);
        }
        if (!_dressed && ModelStock.IsReady(CockpitBox.Model))
        {
            Dress();
        }
        Watch(0, HelmInput.LeftTriggerHeld(), now);
        Watch(1, HelmInput.RightTriggerHeld(), now);
        bool able = HelmControls.HandsFree() && !Player.main.GetPDA().isInUse && !Player.main.cinematicModeActive && !CockpitSeat.Adjusting;
        Point(able && !HandDesk.Busy(1) && !Cockpits.WheelIsOpen, now);
        if (able)
        {
            Pad.Follow(now, IsBusy);
        }
        else
        {
            Pad.Lost();
        }
        Refresh(now); // Last, so that a key moves with the finger, not a frame behind. After getting out there are none left.
    }

    public static void Remove()
    {
        Pad.Remove();
        Keys.Clear();
        Sides.Clear();
        Tubes.Clear();
        _vehicle = null;
        _cabin = null;
        _dressed = false;
        _lamps = null;
        _under = null;
        _failed = false;
        _tubesAt = 0f;
    }

    // ---------- Hands ----------

    /// <summary>Notes when a hand was last doing something else.</summary>
    private static void Watch(int hand, bool trigger, float now)
    {
        bool there = HelmWheelHands.TryWrist(hand, out Vector3 wrist, out _);
        Vector3 at = there ? _cabin.InverseTransformPoint(wrist) : Wrists[hand];
        bool swings = (at - Wrists[hand]).magnitude > _swing * Time.unscaledDeltaTime;
        Wrists[hand] = at;
        if (!there || swings || trigger || HandDesk.Busy(hand) || (hand == 1 && Cockpits.WheelIsOpen))
        {
            BusyAt[hand] = now;
        }
    }

    /// <summary>
    /// Follows the laser. The raycasters are only there for that: with one, SubmersedVR draws its beam up to the button, and
    /// the game's own pointer knows what is under it. The press itself comes from CockpitTriggers.
    /// </summary>
    private static void Point(bool able, float now)
    {
        Camera eyes = MainCamera.camera;
        float looks = _vehicle is Exosuit ? _looksInSuit : _looks;
        foreach (Side side in Sides)
        {
            // It is turned to the driver, so its own "ahead" is the way to it. Where your eyes are is a frame old here.
            side.Laser.enabled = able && eyes && CockpitLayout.LooksAt(eyes.transform.forward, side.Panel.Root.forward, looks);
        }
        Key under = able ? Under() : null;
        if (!ReferenceEquals(under, _under))
        {
            _under = under;
            _underSince = now;
        }
        if (Pointed)
        {
            _under.Plate.LitUntil = Mathf.Max(_under.Plate.LitUntil, now + 0.05f);
        }
    }

    private static Key Under()
    {
        PointerEventData pointer = null;
        if (FPSInputModule.current)
        {
            FPSInputModule.current.GetPointerDataFromInputModule(out pointer); // It only answers whether it had to make a new one.
        }
        if (pointer == null)
        {
            return null;
        }
        RaycastResult hit = pointer.pointerCurrentRaycast;
        if (!hit.gameObject || !hit.module || !hit.module.enabled || hit.distance < LaserFrom)
        {
            return null;
        }
        foreach (Key key in Keys)
        {
            if (ReferenceEquals(key.Card.gameObject, hit.gameObject))
            {
                return key;
            }
        }
        return null;
    }

    // ---------- Showing how things stand ----------

    private static void Refresh(float now)
    {
        foreach (Key key in Keys)
        {
            Face face = key.Read();
            if (face.Shown != key.Shown)
            {
                Show(key, face.Shown);
            }
            if (!face.Shown)
            {
                continue;
            }
            if (face.Icon != key.Icon || face.Number != key.Number)
            {
                key.Icon = face.Icon;
                key.Number = face.Number;
                key.Sign = BoxRules.SignOf(face.Icon, out key.Word);
                key.Plate.Copy.sprite = SpriteManager.Get(face.Icon);
                Write(key);
            }
            key.Plate.Sound = face.Icon != TechType.Flashlight ? SoundStock.Button : face.Lit ? SoundStock.SwitchOff : SoundStock.SwitchOn;
            FingerPlate.Look look = face.Works ? FingerPlate.Look.Ready : FingerPlate.Look.Off;
            float alpha = face.Waits ? 0.55f : FingerPad.Alpha(look);
            if (key.Side.Box != null)
            {
                Light(key, face.Lit, look, alpha, now);
                continue;
            }
            key.Card.color = face.Lit ? Glowing : Resting;
            FingerPad.Show(key.Plate, look, alpha, now);
            key.Label.alpha = alpha;
        }
    }

    private static void Write(Key key)
    {
        string number = key.Number < 0 ? string.Empty : key.Number.ToString();
        key.Label.text = key.Side.Box == null ? key.Name ?? number : key.Number < 0 ? key.Word : (key.Word + " " + number).Trim();
    }

    /// <summary>A key in its box: how it shines, and how far it is pushed in.</summary>
    private static void Light(Key key, bool isLit, FingerPlate.Look look, float alpha, float now)
    {
        FingerPlate plate = key.Plate;
        bool own = key.Sign != BoxRules.Sign.None; // Without one, the game's picture is on the key.
        FingerPad.Show(plate, look, own ? 0f : alpha, now);
        Color colour = BoxRules.Shine(key.Sign, isLit, alpha, now < plate.LitUntil);
        float pushed = plate.TouchedAt == now ? BoxRules.Pushed(plate.Through) : now - plate.PressedAt < _laserPress ? BoxRules.Travel : 0f;
        key.Side.Box.Show(key.Place, key.Sign, colour, BoxRules.Bar(isLit, alpha), pushed, Time.unscaledDeltaTime);
        float depth = (key.Side.Box.Depth(key.Place) - BoxRules.Proud) / HelmPadLayout.UnitSize - 1f;
        Sink(key.Label.rectTransform, depth);
        Sink(plate.Copy.rectTransform, depth);
        key.Label.color = colour;
    }

    /// <summary>The word lies on its key, also while that goes in.</summary>
    private static void Sink(RectTransform thing, float depth)
    {
        Vector3 at = thing.localPosition;
        if (at.z != depth)
        {
            at.z = depth;
            thing.localPosition = at;
        }
    }

    /// <summary>A hidden button isn't in its panel's list, so a finger doesn't feel it either.</summary>
    private static void Show(Key key, bool shown)
    {
        key.Shown = shown;
        key.Card.gameObject.SetActive(shown);
        key.Plate.Copy.gameObject.SetActive(shown);
        key.Label.gameObject.SetActive(shown);
        key.Side.Box?.Cover(key.Place, !shown);
        if (shown)
        {
            key.Side.Panel.Plates.Add(key.Plate);
        }
        else
        {
            key.Side.Panel.Plates.Remove(key.Plate);
        }
    }

    // ---------- What is on them ----------

    private static bool Build(Vehicle vehicle)
    {
        if (!Player.main.armsController || !HandReticle.main || !HandReticle.main.compTextHand)
        {
            return false;
        }
        // The suit's cabin sways as it walks, and with it the levers, the frame and you. So the panels hang from its bone.
        Transform bone = vehicle is Exosuit ? vehicle.transform.Find(CockpitLayout.SuitCabin) : null;
        _cabin = bone ? bone : vehicle.transform;
        Pad.Open(_cabin);
        if (vehicle is SeaMoth seamoth && seamoth.toggleLights)
        {
            Side left = AddSide(CockpitLayout.SeamothLeft, CockpitLayout.SeamothEyes, true);
            Side right = AddSide(CockpitLayout.SeamothRight, CockpitLayout.SeamothEyes, false);
            Add(left, 0, "Lights",
                () => new Face { Shown = true, Works = true, Lit = seamoth.toggleLights.GetLightsActive(), Icon = TechType.Flashlight, Number = -1 },
                () => seamoth.toggleLights.SetLightsActive(!seamoth.toggleLights.GetLightsActive()));
            Add(left, 1, null, Torpedo, ChangeTorpedo);
            Add(left, 2, "Get out", GetOut, vehicle.DeselectSlots);
            for (int i = 0; i < CockpitLayout.Spots(false).Length && i < seamoth.GetSlotCount(); i++)
            {
                int slot = i;
                Add(right, i, null, () => Module(seamoth, slot), () => UseModule(seamoth, slot));
            }
            return true;
        }
        if (vehicle is Exosuit suit)
        {
            _lamps = PrawnLamp.Find(suit);
            Vector3 shift = bone ? CockpitLayout.SuitCabinAt : Vector3.zero;
            Side left = AddSide(CockpitLayout.PrawnLeft - shift, CockpitLayout.PrawnEyes - shift, true);
            Side right = AddSide(CockpitLayout.PrawnRight - shift, CockpitLayout.PrawnEyes - shift, false);
            Add(left, 0, "Lights",
                () => new Face { Shown = _lamps, Works = true, Lit = _lamps && _lamps.activeSelf, Icon = TechType.Flashlight, Number = -1 },
                () => PrawnLamp.Switch(suit, _lamps));
            Add(left, 1, "Get out", GetOut, vehicle.DeselectSlots);
            Add(right, 0, "Storage", () => new Face { Shown = suit.storageContainer, Works = true, Icon = TechType.VehicleStorageModule, Number = -1 },
                () => suit.storageContainer.Open());
            Add(right, 1, null, Torpedo, ChangeTorpedo);
            return true;
        }
        return false;
    }

    private static Face GetOut() => new() { Shown = true, Works = true, Icon = TechType.BaseHatch, Number = -1 };

    private static Face Torpedo()
    {
        TechType next = TorpedoChoice.Next(_vehicle, Tubes, out int count, out bool others);
        return new Face { Shown = next != TechType.None, Works = others, Icon = next, Number = count };
    }

    private static void ChangeTorpedo() => TorpedoChoice.Change(_vehicle, Tubes);

    private static Face Module(SeaMoth seamoth, int slot)
    {
        TechType module = seamoth.GetSlotBinding(slot);
        QuickSlotType use = module == TechType.None ? QuickSlotType.None : TechData.GetSlotType(module);
        return new Face
        {
            Shown = module != TechType.None,
            Works = module == TechType.VehicleStorageModule || (use != QuickSlotType.None && use != QuickSlotType.Passive),
            Lit = seamoth.GetActiveSlotID() == slot || seamoth.IsToggled(slot),
            Waits = seamoth.GetSlotProgress(slot) < 1f,
            Icon = module,
            Number = -1,
        };
    }

    private static void UseModule(SeaMoth seamoth, int slot)
    {
        if (seamoth.GetSlotBinding(slot) == TechType.VehicleStorageModule)
        {
            seamoth.storageInputs[slot].OpenFromExternal();
            return;
        }
        seamoth.SlotKeyDown(slot);
        seamoth.SlotKeyUp(slot);
    }

    // ---------- Building ----------

    /// <param name="centre">In the axes of the cabin, like the eyes.</param>
    private static Side AddSide(Vector3 centre, Vector3 eyes, bool isLeft)
    {
        FingerPanel panel = Pad.AddPanel(_cabin.TransformPoint(centre), _cabin.rotation * Quaternion.LookRotation(centre - eyes, Vector3.up));
        var side = new Side { Panel = panel, IsLeft = isLeft, Laser = panel.Root.gameObject.AddComponent<uGUI_GraphicRaycaster>() };
        Sides.Add(side);
        return side;
    }

    /// <summary>Puts the boxes around the panels. From then on the cards only catch the laser.</summary>
    private static void Dress()
    {
        _dressed = true;
        bool isSuit = _vehicle is Exosuit;
        HelmPadLayout.Spot[] spots = CockpitLayout.Spots(isSuit);
        foreach (Side side in Sides)
        {
            side.Box = new CockpitBox(side.Panel, spots, isSuit ? "PrawnArm" : "MothArm", side.IsLeft);
            for (int place = 0; place < spots.Length; place++)
            {
                side.Box.Cover(place, true);
            }
        }
        foreach (Key key in Keys)
        {
            key.Card.color = Unseen;
            HelmPadLayout.Spot spot = key.Plate.Spot, line = CockpitLayout.Word(spot), icon = CockpitLayout.KeyIcon(spot);
            key.Label.rectTransform.anchoredPosition = new Vector2(line.X, line.Y);
            key.Label.rectTransform.sizeDelta = new Vector2(line.Width, line.Height);
            key.Label.enableAutoSizing = true;
            key.Label.fontSizeMin = CockpitLayout.LetterSize * 0.6f;
            key.Label.fontSizeMax = CockpitLayout.LetterSize;
            key.Label.alpha = 1f;
            key.Plate.Copy.rectTransform.anchoredPosition = new Vector2(icon.X, icon.Y);
            key.Plate.Copy.rectTransform.sizeDelta = new Vector2(icon.Width, icon.Height);
            key.Side.Box.Cover(key.Place, !key.Shown);
            Write(key);
        }
    }

    private static void Add(Side side, int place, string name, Func<Face> read, Action press)
    {
        FingerPanel panel = side.Panel;
        HelmPadLayout.Spot spot = CockpitLayout.Spots(_vehicle is Exosuit)[place];
        var key = new Key
        {
            Side = side, Place = place, Name = name, Read = read,
            Plate = FingerPad.AddOwn(panel, spot, CockpitLayout.Icon(spot), press.Invoke, out Image card),
        };
        key.Card = card;
        card.raycastTarget = true;
        panel.Plates.Add(key.Plate);

        var made = new GameObject("Label", typeof(RectTransform)) { layer = panel.Root.gameObject.layer };
        HelmPadLayout.Spot line = CockpitLayout.Label(spot);
        var rect = (RectTransform)made.transform;
        rect.SetParent(panel.Root, false);
        rect.anchoredPosition = new Vector2(line.X, line.Y);
        rect.sizeDelta = new Vector2(line.Width, line.Height);
        TextMeshProUGUI label = made.AddComponent<TextMeshProUGUI>();
        label.font = HandReticle.main.compTextHand.font;
        label.fontSize = CockpitLayout.LetterSize;
        label.alignment = TextAlignmentOptions.Center;
        label.enableWordWrapping = false;
        label.raycastTarget = false;
        label.text = name ?? string.Empty;
        key.Label = label;
        Keys.Add(key);
    }
}

/// <summary>Where the buttons in the two cockpits are. Plain numbers, so they can be tested.</summary>
internal static class CockpitLayout
{
    // In the vehicle's axes, in metres: right, up, ahead. Measured on the game's own models. The arms of the boxes are made for
    // exactly these places (art/models/cockpitbox.py). Move one, and make the model again.

    // Within easy reach, and 9 cm from a hand on the yoke, also while that turns as far as it can.
    internal static readonly Vector3 SeamothEyes = new(0f, 0.09f, 0f);
    internal static readonly Vector3 SeamothLeft = new(-0.47f, -0.24f, 0.43f), SeamothRight = new(0.47f, -0.24f, 0.43f);

    // The Prawn Suit's cabin is glass nearly all round. Here the box is right in front of the frame, so it hides nothing, and it
    // is 6 cm from the glass and from anywhere its levers go.
    internal static readonly Vector3 PrawnEyes = new(0f, 1.34f, 0.40f);
    internal static readonly Vector3 PrawnLeft = new(-0.35f, 0.90f, 0.88f), PrawnRight = new(0.35f, 0.90f, 0.88f);

    /// <summary>The bone that the suit's cabin, its levers and the driver hang from, and where it is while the suit stands.</summary>
    internal const string SuitCabin = "exosuit_01/root";
    internal static readonly Vector3 SuitCabinAt = new(-0.0097f, 0.3232f, 0.0512f);

    internal const float LetterSize = 24f;

    /// <summary>Whether two directions are within so many degrees of each other. Both have the length 1.</summary>
    internal static bool LooksAt(Vector3 facing, Vector3 there, float degrees) =>
        Vector3.Dot(facing, there) > Mathf.Cos(degrees * Mathf.Deg2Rad);

    private static readonly HelmPadLayout.Spot[] Four =
    {
        new(-75f, 75f, 130f, 130f), new(75f, 75f, 130f, 130f), new(-75f, -75f, 130f, 130f), new(75f, -75f, 130f, 130f),
    };

    private static readonly HelmPadLayout.Spot[] Two = { new(0f, 75f, 130f, 130f), new(0f, -75f, 130f, 130f) };

    /// <summary>
    /// The Seamoth has two rows of two, from the top left, and the suit has one above the other. In a panel's own units, see
    /// HelmPadLayout.UnitSize.
    /// </summary>
    internal static HelmPadLayout.Spot[] Spots(bool isSuit) => isSuit ? Two : Four;

    internal static HelmPadLayout.Spot Icon(HelmPadLayout.Spot button) =>
        new(button.X, button.Y + button.Height * 0.1f, button.Width * 0.7f, button.Height * 0.7f);

    internal static HelmPadLayout.Spot Label(HelmPadLayout.Spot button) =>
        new(button.X, button.Y - button.Height * 0.37f, button.Width, button.Height * 0.22f);

    /// <summary>The word on a real key, below its sign.</summary>
    internal static HelmPadLayout.Spot Word(HelmPadLayout.Spot button) => new(button.X, button.Y - 35f, 106f, 26f);

    /// <summary>The game's own picture on a real key, for a module without a sign.</summary>
    internal static HelmPadLayout.Spot KeyIcon(HelmPadLayout.Spot button) => new(button.X, button.Y + 9f, 58f, 58f);
}
