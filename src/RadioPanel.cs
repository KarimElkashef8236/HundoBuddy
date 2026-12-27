using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HundoBuddy.Art;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// The front of the ship's radio: what plays, a list to choose from, keys for stop, next and more, and two knobs for how
/// loud it is and for tuning through everything there is.
///
/// It stands to the left of the pilot, within reach from the seat, and turns towards you when you come near, so whoever
/// stands there can use it as well. Everybody sees their own, but the radio is the same one. In VR you press a key with a
/// fingertip and close your hand on a knob to turn it. The laser works too, and on a monitor you look at it and click. In
/// the seat the game looks for nothing to use, so there this finds the button itself.
///
/// The set itself is a model (see RadioSet). Should that be missing, the same front hangs in the air as plain cards.
/// </summary>
internal static class RadioPanel
{
    private const float LookEvery = 0.5f, ReadFilesEvery = 20f;     // Seconds.
    private const float Reach = 2f;                                 // Metres, like everything else you use.

    // Not constants, so they can be tried out while the game runs.
    // What the set turns around, in the ship's axes, where the bow is at minus z. The usual one is within a hand's reach and
    // clear of the speed lever. On a monitor the pilot sits further forward and can't turn beyond 60 degrees, so there it is
    // smaller and on the handrail, between the ring that shows the ship and the pilot's own arm.
    private static Vector3 _place = new(0.71f, 0.74f, -23.78f), _onRail = new(0.64f, 0.54f, -24.505f);
    private static float _sizeOnRail = 0.86f;                       // As in art/models/radio.py.
    private static Vector3 _pilot = new(-0.05f, 1.09f, -23.66f);    // Whom it looks at before anybody came near.
    private static float _opensWithin = 3f, _closesAt = 3.8f;       // Metres from your eyes.
    private static float _turnsAt = 25f, _turnTime = 0.25f;         // Degrees, seconds.
    private static float _reach = 0.055f, _slips = 0.16f;           // Metres from a hand to a knob, to take it and to lose it.
    private static float _tunesIn = 0.6f;                           // Seconds of rest before it plays what it is tuned to.
    private static float _saysVolumeFor = 2f, _spin = 400f;         // Seconds, and degrees a second when a knob turns by itself.

    private static readonly Color Paper = new(0.01f, 0.05f, 0.08f, 0.9f), Line = new(0.3f, 0.8f, 1f, 0.9f);
    private static readonly Color Ink = new(0.88f, 0.94f, 0.96f), Card = new(0.05f, 0.17f, 0.22f, 0.95f), Lit = new(0.13f, 0.42f, 0.52f, 1f);
    private static readonly Color Chosen = new(0.08f, 0.3f, 0.38f, 0.95f), Needle = new(1f, 0.45f, 0.1f);

    private sealed class Button
    {
        public FingerPlate Plate;
        public RadioButton Target;
        public BoxCollider Box;
        public TextMeshProUGUI Label;
        public bool IsChosen, IsKnob;
        public RadioSet.Key Key; // Null for the knobs, and without the model.
    }

    private static readonly FingerPad Pad = new("HundoBuddyRadio");
    private static readonly Button[] List = new Button[RadioFace.Rows];
    private static readonly List<Button> All = new();
    private static readonly SeatPress FromSeat = new();
    private static readonly Knob[] Knobs = { new(0), new(1) };

    // A hand that steers, carries something or holds a tool only passes by.
    private static readonly Func<Haptics.Hand, bool> IsBusy = hand =>
        HelmWheel.IsHolding(hand == Haptics.Hand.Left) || HandDesk.Busy((int)hand)
        || (hand == Haptics.Hand.Right && Inventory.main && Inventory.main.GetHeld() != null);

    private static SubRoot _ship;
    private static RadioSet _set;                                   // Null without the model.
    private static FingerPanel _panel;                              // Null until there is something to read for the first time.
    private static GameObject _touch;                               // Everything in it that can be pressed.
    private static TextMeshProUGUI _title, _state;
    private static RectTransform _needle;
    private static Button _play;
    private static int _page;
    private static float _lookAt, _filesAt;
    private static Vector3 _at;                                     // What it turns around.
    private static float _size, _turn, _lean;
    private static bool _isNear, _turns, _hasRig;
    private static float _rigAt;
    private static int _tuned = -1, _tuneNotch;                     // Where the needle was turned to and doesn't play yet, or -1.
    private static bool _tunedWhileOn;
    private static float _tunedAt, _volumeSeen = -1f, _volumeUntil;

    /// <summary>The knobs can be taken by a hand. Called once, before the hooks are made.</summary>
    public static void Register()
    {
        if (Hooks.SubmersedVr)
        {
            HandDesk.Add("radio volume", Knobs[0]);
            HandDesk.Add("radio tuning", Knobs[1]);
        }
    }

    /// <summary>Called every frame.</summary>
    /// <param name="ship">The Cyclops you are in, or null.</param>
    public static void Tick(SubRoot ship, float now)
    {
        if (!ship)
        {
            Remove();
            return;
        }
        if (!ReferenceEquals(ship, _ship) || !Pad.Exists || (_set != null && !_set.Exists))
        {
            Remove();
            if (!ModelStock.IsReady(RadioSet.Model) && !ModelStock.HasFailed(RadioSet.Model))
            {
                return; // In a moment.
            }
            Stand(ship);
        }
        Tune(now);
        FollowKnobs();
        if (!ShipLife.EyesIn(ship, out Vector3 eyes) || (eyes - _at).magnitude > (_isNear ? _closesAt : _opensWithin))
        {
            if (_isNear)
            {
                Rest();
            }
            _set?.Light(ShipRadio.Now != null);
            if (now >= _lookAt && HandReticle.main)
            {
                _lookAt = now + LookEvery;
                ReadFromAfar(now);
            }
            return;
        }
        if (!_isNear)
        {
            _isNear = true;
            _turns = false;
            _lookAt = 0f;
            Open(RadioFace.WindowOf(isNear: true, plays: ShipRadio.Now != null));
        }
        Turn(eyes);
        if (Playtime.RadioVolume.Value != _volumeSeen)
        {
            _volumeUntil = _volumeSeen < 0f ? 0f : now + _saysVolumeFor;
            _volumeSeen = Playtime.RadioVolume.Value;
            _lookAt = 0f;
        }
        if (now >= _lookAt)
        {
            _lookAt = now + LookEvery;
            Write(now);
        }
        if (now >= _filesAt)
        {
            _filesAt = now + ReadFilesEvery;
            RadioFiles.ReadYours();
        }
        PointFromSeat(now);
        FollowFingers(now);
        foreach (Button button in All)
        {
            bool isLit = now < button.Plate.LitUntil;
            if (button.Plate.Copy.enabled)
            {
                button.Plate.Copy.color = isLit ? Lit : button.IsChosen ? Chosen : Card;
            }
            if (button.Key != null)
            {
                float pushed = button.Plate.TouchedAt == now ? RadioFace.KeyIn(button.Plate.Through) : 0f;
                RadioSet.Follow(button.Key, pushed, isLit && button.Target.gameObject.activeSelf, now);
            }
        }
    }

    private static void FollowFingers(float now)
    {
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

    /// <summary>What plays can still be read from the other end of the room. While nothing does, the window is dark.</summary>
    private static void ReadFromAfar(float now)
    {
        bool plays = ShipRadio.Now != null, isNew = _panel == null;
        Open(RadioFace.WindowOf(isNear: false, plays));
        if (plays)
        {
            if (isNew)
            {
                RadioFiles.ReadYours(); // The needle's place depends on how many there are.
            }
            Write(now);
        }
    }

    private static void Open(RadioWindow window)
    {
        if (_panel == null)
        {
            if (window == RadioWindow.Dark)
            {
                return;
            }
            Build();
        }
        _touch.SetActive(window == RadioWindow.Works);
        _panel.Root.gameObject.SetActive(window != RadioWindow.Dark); // Kept: making it anew costs a frame each time.
    }

    /// <summary>You went away. The set stays where it is, but nothing on it can be pressed any more.</summary>
    private static void Rest()
    {
        _isNear = false;
        _lookAt = 0f;
        Pad.Lost();
        FromSeat.Lost();
        Open(RadioFace.WindowOf(isNear: false, plays: ShipRadio.Now != null));
        foreach (Button button in All)
        {
            if (button.Key != null)
            {
                RadioSet.Follow(button.Key, 0f, false, float.PositiveInfinity);
            }
        }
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
        return !steers && !IsTurning && HelmControls.HandsFree() && !HelmControls.Typing() && !HelmSeat.Shifting && !HelmCameras.Open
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
        _set?.Remove();
        _set = null;
        _ship = null;
        _panel = null;
        _touch = null;
        _isNear = false;
        _tuned = -1;
    }

    /// <summary>Turns it towards you, but only once you have gone some way around it. A button shouldn't move under a finger.</summary>
    private static void Turn(Vector3 eyes)
    {
        if (Knobs[0].Hand >= 0 || Knobs[1].Hand >= 0 || !RadioFace.Aim(_at - eyes, out float turn, out float lean))
        {
            return;
        }
        float off = Quaternion.Angle(Quaternion.Euler(_lean, _turn, 0f), Quaternion.Euler(lean, turn, 0f));
        _turns = off > (_turns ? 1f : _turnsAt);
        if (_turns)
        {
            float share = 1f - Mathf.Exp(-Time.deltaTime / _turnTime);
            Aim(Mathf.LerpAngle(_turn, turn, share), Mathf.Lerp(_lean, lean, share));
        }
    }

    private static void Aim(float turn, float lean)
    {
        _turn = turn;
        _lean = lean;
        _set?.Aim(turn, lean);
        if (_panel != null)
        {
            Quaternion rotation = Quaternion.Euler(lean, turn, 0f); // A panel is read from the side its z points away from.
            _panel.Root.localRotation = rotation;
            _panel.Root.localPosition = _at + rotation * new Vector3(0f, 0f, -RadioFace.Front * _size);
        }
    }

    // ---------- The knobs ----------

    /// <summary>One of the two knobs in a hand.</summary>
    private sealed class Knob : Grab, IAtTheHelm
    {
        /// <summary>The hand that has it, or -1.</summary>
        public int Hand = -1;

        private readonly int _which;
        private readonly HandBar _bar;
        private Quaternion _last;
        private float _angle, _drawn = float.NaN; // Clockwise, in degrees: from silent, or from where it was when you came aboard.
        private bool _hasToSave;

        public Knob(int which)
        {
            _which = which;
            _bar = HandBar.Knob(RadioFace.Knob(which), new Vector3(0f, 0f, 1f));
        }

        private bool IsVolume => _which == 0;
        private float Apart => IsVolume ? RadioFace.VolumeNotch : RadioFace.TuneNotch;
        private int Notch => IsVolume ? Mathf.RoundToInt(Playtime.RadioVolume.Value * 10f) : _tuneNotch;

        public override int Rank => HandDesk.Control;

        public override bool Ready(Player player) => _set != null && _set.Exists && _isNear && !_ship.subDestroyed;

        public override float Distance(int hand, HandPlace at)
        {
            float miss = Hand >= 0 ? float.MaxValue : Miss(hand, at, isHeld: false);
            return miss <= _reach ? miss : float.MaxValue;
        }

        public override bool Take(int hand, HandPlace at)
        {
            Hand = hand;
            _last = InSet(at);
            _angle = Notch * Apart;
            return true;
        }

        public override bool Hold(int hand, HandPlace at)
        {
            if (Miss(hand, at, isHeld: true) > _slips)
            {
                LetGo(hand, opened: true);
                return false;
            }
            Quaternion turn = InSet(at);
            _angle += RadioFace.Turned(_last, turn);
            _last = turn;
            if (IsVolume)
            {
                _angle = Mathf.Clamp(_angle, 0f, RadioFace.VolumeTurn);
            }
            int before = Notch, notch = RadioFace.Notch(_angle, Apart, before);
            if (notch != before)
            {
                Haptics.Buzz((Haptics.Hand)hand, 0.02f, 160f, 0.5f);
                Sound(_set.Body.TransformPoint(_bar.Middle), isNotch: true);
                if (IsVolume)
                {
                    SetVolume(notch * 0.1f);
                    _hasToSave = true;
                }
                else
                {
                    TuneBy(notch - before);
                }
            }
            return true;
        }

        public override void LetGo(int hand, bool opened)
        {
            Hand = -1;
            if (_hasToSave)
            {
                _hasToSave = false;
                Playtime.RadioVolume.ConfigFile.Save();
            }
            if (!IsVolume && opened && _tunedWhileOn)
            {
                _tunedAt = float.NegativeInfinity; // There is nothing more to wait for.
            }
        }

        /// <summary>Draws it, and the hand around it. Every frame while there is a set.</summary>
        public void Follow()
        {
            if (Hand >= 0 && !HandDesk.Has(Hand))
            {
                LetGo(Hand, opened: false); // The desk takes a hand away without a word when something went wrong in it.
            }
            float to = Notch * Apart;
            if (Hand >= 0)
            {
                BarHands.Hold(Hand, _set.Body, _bar);
                to = RadioFace.Drawn(_angle, Apart, Notch);
            }
            else if (!float.IsNaN(_drawn))
            {
                to = Mathf.MoveTowards(_drawn, to, _spin * Time.deltaTime);
            }
            if (to != _drawn)
            {
                _drawn = to;
                _set.TurnKnob(_which, IsVolume ? to - RadioFace.VolumeTurn * 0.5f : to);
            }
        }

        /// <summary>There is a new set, whose knobs were never turned.</summary>
        public void Forget() => _drawn = float.NaN;

        private float Miss(int hand, HandPlace at, bool isHeld) =>
            RadioFace.Miss(hand == 0, _set.Body.InverseTransformPoint(at.Wrist), InSet(at), RadioFace.Knob(_which), isHeld);

        private static Quaternion InSet(HandPlace at) => Quaternion.Inverse(_set.Body.rotation) * at.Turn;
    }

    /// <summary>Whether the hand that the laser comes out of has a knob. Then it points at something only by chance.</summary>
    internal static bool IsTurning => Knobs[0].Hand == 1 || Knobs[1].Hand == 1;

    private static void FollowKnobs()
    {
        if (_set != null)
        {
            Knobs[0].Follow();
            Knobs[1].Follow();
        }
    }

    /// <summary>Without writing the settings to the disk. That comes once, when the hand lets go.</summary>
    private static void SetVolume(float to)
    {
        ConfigFile file = Playtime.RadioVolume.ConfigFile;
        bool saves = file.SaveOnConfigSet;
        file.SaveOnConfigSet = false;
        try
        {
            Playtime.RadioVolume.Value = Mathf.Clamp01(to);
        }
        finally
        {
            file.SaveOnConfigSet = saves;
        }
    }

    /// <summary>
    /// Moves the needle by so many pieces. It plays the one it stands at after a moment, so turning past five of them
    /// starts none of them. While the radio is off it only waits there for Play.
    /// </summary>
    private static void TuneBy(int pieces)
    {
        _tuneNotch += pieces;
        _tuned = RadioFace.Further(_tuned >= 0 ? _tuned : Playing(), pieces, Count);
        _page = Mathf.Max(_tuned, 0) / RadioFace.Rows;
        _tunedWhileOn = ShipRadio.Now != null;
        _tunedAt = Time.unscaledTime;
        _lookAt = 0f;
    }

    private static void Tune(float now)
    {
        if (_tuned < 0)
        {
            return;
        }
        bool isOn = ShipRadio.Now != null;
        if (isOn != _tunedWhileOn)
        {
            _tuned = -1; // Somebody has pressed Play or Stop since. That is the later wish.
            _lookAt = 0f;
        }
        else if (isOn && now - _tunedAt >= _tunesIn)
        {
            PlayTuned();
        }
    }

    private static void PlayTuned()
    {
        int at = _tuned;
        _tuned = -1;
        _lookAt = 0f;
        if (ShipRadio.Now == null || at != Playing())
        {
            Choose(at);
        }
    }

    // ---------- What it says ----------

    private static int Count => RadioRules.Pieces.Length + RadioFiles.Yours.Count;

    /// <summary>Where in the whole list the one is that plays. -1 when nothing does, or something that isn't in yours.</summary>
    private static int Playing()
    {
        if (ShipRadio.Now == null)
        {
            return -1;
        }
        RadioFiles.Own file = ShipRadio.File;
        int own = file != null ? RadioFiles.Yours.IndexOf(file) : -1;
        return file == null ? ShipRadio.Piece : own >= 0 ? RadioRules.Pieces.Length + own : -1;
    }

    private static string NameOf(int at)
    {
        int own = at - RadioRules.Pieces.Length;
        List<RadioFiles.Own> yours = RadioFiles.Yours;
        return at < 0 ? "" : own < 0 ? RadioRules.Pieces[at].Title : own < yours.Count ? "Mine: " + yours[own].Title : "";
    }

    private static void Write(float time)
    {
        ShipRadio.Set now = ShipRadio.Now;
        int piece = ShipRadio.Piece, count = Count;
        RadioFiles.Own file = ShipRadio.File;
        _tuned = _tuned < count ? _tuned : -1; // You have taken files of yours away.
        string title = _tuned >= 0 ? NameOf(_tuned) : now == null ? "Ship's radio"
            : file != null ? file.Title : piece >= 0 ? RadioRules.Pieces[piece].Title : "Your friend's own music";
        string state;
        if (time < _volumeUntil)
        {
            state = $"Volume {Mathf.RoundToInt(Playtime.RadioVolume.Value * 100f)}%, only for you";
        }
        else if (_tuned >= 0)
        {
            state = now == null ? "Press Play to hear it." : "Tuning in.";
        }
        else if (now == null)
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
        if (_play.Label)
        {
            Set(_play.Label, now == null ? "Play" : "Stop");
        }
        _play.Target.Hint = now == null ? "Play the ship's radio" : "Stop the ship's radio";
        _set?.Light(now != null);

        int shown = _tuned >= 0 ? _tuned : Playing();
        _needle.gameObject.SetActive(shown >= 0);
        if (shown >= 0)
        {
            _needle.anchoredPosition = new Vector2(RadioFace.Spot(RadioFace.NeedleX(shown, count), 0f, 0f, 0f).X, _needle.anchoredPosition.y);
        }
        _page = _page * RadioFace.Rows >= count ? 0 : _page;
        for (int i = 0; i < RadioFace.Rows; i++)
        {
            int at = _page * RadioFace.Rows + i;
            Button row = List[i];
            string name = NameOf(at);
            Set(row.Label, name);
            row.Target.Hint = "Play " + name;
            row.Target.gameObject.SetActive(name.Length > 0);
            row.IsChosen = at == shown;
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

    private static void Choose(int at)
    {
        int own = at - RadioRules.Pieces.Length;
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

    private static void ChooseRow(int row)
    {
        _tuned = -1;
        Choose(_page * RadioFace.Rows + row);
    }

    private static void PlayOrStop()
    {
        if (_tuned >= 0 && ShipRadio.Now == null)
        {
            PlayTuned();
            return;
        }
        _tuned = -1;
        ShipRadio.PlayOrStop();
    }

    private static void Next()
    {
        _tuned = -1;
        ShipRadio.Next();
    }

    private static void TurnPage()
    {
        _page++; // Write goes back to the first one after the last.
    }

    // ---------- Building ----------

    /// <summary>Puts the set there. Its words come once it plays, or when you are near for the first time.</summary>
    private static void Stand(SubRoot ship)
    {
        _ship = ship;
        bool isOnRail = !XRSettings.enabled;
        _at = isOnRail ? _onRail : _place;
        _size = isOnRail ? _sizeOnRail : 1f;
        Pad.Open(ship);
        if (ModelStock.IsReady(RadioSet.Model))
        {
            _set = new RadioSet(ship, _at, _size, isOnRail);
            Knobs[0].Forget();
            Knobs[1].Forget();
        }
        RadioFace.Aim(_at - _pilot, out float turn, out float lean);
        Aim(turn, lean);
    }

    private static void Build()
    {
        _panel = Pad.AddPanel(_ship.transform.position, _ship.transform.rotation);
        _panel.Root.localScale = Vector3.one * (HelmPadLayout.UnitSize * _size);
        Aim(_turn, _lean);
        if (_set == null)
        {
            Put(_panel.Root, "Paper", RadioFace.Spot(0f, 0f, RadioFace.Width, RadioFace.Height)).color = Paper;
            Put(_panel.Root, "Line", RadioFace.Spot(0f, RadioFace.Height * 0.5f, RadioFace.Width, 3f)).color = Line;
            Put(_panel.Root, "Scale", RadioFace.Spot(-8f, 117f, 198f, 0.8f)).color = Line;
        }
        Image needle = Put(_panel.Root, "Needle", RadioFace.Spot(0f, 117f, 1.6f, 13f));
        needle.color = Needle;
        _needle = needle.rectTransform;
        _title = Write(_panel.Root, RadioFace.Spot(-6f, 98.5f, 204f, 26f), 52f, TextAlignmentOptions.MidlineLeft);
        _title.color = Line;
        _state = Write(_panel.Root, RadioFace.Spot(-6f, 80.5f, 204f, 15f), 32f, TextAlignmentOptions.MidlineLeft);
        _touch = Place(_panel.Root, "Touch", default);
        for (int i = 0; i < RadioFace.Rows; i++)
        {
            int row = i;
            HelmPadLayout.Spot card = RadioFace.Spot(-8f, RadioFace.RowY[i], 206f, 27f);
            List[i] = Add("Row" + i, RadioFace.Row(i), card, "", 40f, () => ChooseRow(row), 0f);
            List[i].Plate.Copy.enabled = true;
            TextMeshProUGUI label = List[i].Label = Write(List[i].Target.transform, new HelmPadLayout.Spot(0f, 0f, card.Width, card.Height), 40f,
                TextAlignmentOptions.MidlineLeft);
            label.margin = new Vector4(20f, 0f, 14f, 0f);
        }
        _play = Key("Play", -RadioFace.KeysApart, PlayOrStop);
        Key("Next", 0f, Next).Target.Hint = "Next piece";
        Key("More", RadioFace.KeysApart, TurnPage).Target.Hint = "More to choose from";
        Half(-RadioFace.KnobsX, -1, "-", "Quieter, only for you", () => ShipRadio.Louder(-1));
        Half(-RadioFace.KnobsX, 1, "+", "Louder, only for you", () => ShipRadio.Louder(1));
        Half(RadioFace.KnobsX, -1, "<", "Tune to the one before", () => TuneBy(-1));
        Half(RadioFace.KnobsX, 1, ">", "Tune to the one after", () => TuneBy(1));
        _lookAt = _filesAt = 0f;
        _volumeSeen = -1f;
        _turns = false;
    }

    private static Button Key(string name, float x, UnityAction pressed)
    {
        HelmPadLayout.Spot spot = RadioFace.Spot(x, RadioFace.KeysY, 54f, 42f);
        return Add(name, spot, spot, name, 46f, pressed, 0f);
    }

    /// <summary>
    /// One half of a knob, for the laser and the crosshair: a notch to the left or to the right. A finger goes through it, as
    /// a hand turns the knob. Without the model there is no knob, and these are two buttons.
    /// </summary>
    private static void Half(float x, int side, string text, string hint, UnityAction pressed)
    {
        HelmPadLayout.Spot spot = RadioFace.Spot(x + side * 14f, RadioFace.KnobsY, 26f, 50f);
        Button half = Add(null, spot, spot, text, 60f, pressed, _set != null ? RadioFace.KnobStandsOut : 0f);
        half.Target.Hint = hint;
        half.IsKnob = true;
        half.Plate.Sound = SoundStock.Knob;
    }

    /// <param name="key">The name of its key on the set. Null when it has none.</param>
    /// <param name="spot">What can be pressed, which may be more than what is drawn.</param>
    /// <param name="standsOut">How far it stands out of the plane with the words, in metres.</param>
    private static Button Add(string key, HelmPadLayout.Spot spot, HelmPadLayout.Spot drawn, string text, float size,
        UnityAction pressed, float standsOut)
    {
        Image card = Put(_touch.transform, "Button", drawn);
        card.enabled = _set == null;
        // Its own object is what the laser and the crosshair find. It is a trigger, so nobody bumps into it.
        card.gameObject.layer = LayerID.Useable;
        BoxCollider box = card.gameObject.AddComponent<BoxCollider>();
        box.isTrigger = true;
        float high = standsOut / HelmPadLayout.UnitSize;
        box.center = new Vector3(spot.X - drawn.X, spot.Y - drawn.Y, high * -0.5f);
        box.size = new Vector3(spot.Width, spot.Height, high + 10f);
        RadioButton target = card.gameObject.AddComponent<RadioButton>();
        var click = new UnityEvent();
        var plate = new FingerPlate { Button = target, Click = click, Copy = card, Spot = spot, State = FingerPlate.Look.Ready };
        target.Plate = plate;
        var button = new Button { Plate = plate, Target = target, Box = box, Key = key != null ? _set?.KeyOf(key) : null };
        click.AddListener(() =>
        {
            if (button.Key != null)
            {
                RadioSet.Dip(button.Key, Time.unscaledTime);
            }
            pressed();
            _lookAt = 0f; // So that what it did is seen at once.
        });
        if (_set == null && text.Length > 0)
        {
            button.Label = Write(card.transform, new HelmPadLayout.Spot(0f, 0f, drawn.Width, drawn.Height), size, TextAlignmentOptions.Midline);
            button.Label.text = text;
        }
        if (_set == null || key != null)
        {
            _panel.Plates.Add(plate);
        }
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
        Button button = All.Find(one => ReferenceEquals(one.Plate, plate));
        Sound(plate.Copy.transform.position, isNotch: button is { IsKnob: true });
        plate.Click.Invoke();
    }

    /// <param name="isNotch">Of a knob, which is softer than a key.</param>
    private static void Sound(Vector3 at, bool isNotch)
    {
        SoundStock.Play(isNotch ? SoundStock.Knob : SoundStock.Button, at);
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
        if (hand.IsFreeToInteract() && !RadioPanel.IsTurning)
        {
            Offer();
        }
    }

    public void OnHandClick(GUIHand hand)
    {
        if (hand.IsFreeToInteract() && !RadioPanel.IsTurning)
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
