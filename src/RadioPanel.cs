using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// The front of the ship's radio: what plays, a list to choose from, keys for stop, next and more, and two knobs for how
/// loud it is and for tuning through everything there is. When a source has to ask something first, that lies over the list
/// as a page of its own.
///
/// It stands to the left of the pilot, within reach from the seat, and turns towards you when you come near, so whoever
/// stands there can use it as well. Everybody sees their own, but the radio is the same one. In VR you press a key with a
/// fingertip and close your hand on a knob to turn it. The laser works too, and on a monitor you look at it and click. In
/// the seat the game looks for nothing to use, so there this finds the button itself.
///
/// The set itself is a model (see RadioSet). Should that be missing, the same front hangs in the air as plain cards.
///
/// There are more of them by the games (see RadioStands), and all are the same radio. The front exists only once, because
/// you are only at one of them: it goes to the one that is nearest. The ones by the games have six large keys below them.
/// </summary>
internal static class RadioPanel
{
    internal const string WayBack = "Other music";                  // In a source's own list.
    private const float LookEvery = 0.5f, ReadFilesEvery = 20f;     // Seconds.
    private const float FacesWithin = 1.3f;                         // Metres. From there a panel of the game would come between.
    private const float Reach = 3f;                                 // Metres, like everything else you use.

    // Not constants, so they can be tried out while the game runs.
    // What the set turns around, in the ship's axes, where the bow is at minus z. The usual one is within a hand's reach and
    // clear of the speed lever. On a monitor the pilot sits further forward and can't turn beyond 60 degrees, so there it is
    // smaller and on the handrail, between the ring that shows the ship and the pilot's own arm.
    private static Vector3 _place = new(0.71f, 0.74f, -23.78f), _onRail = new(0.64f, 0.54f, -24.505f);
    private static float _sizeOnRail = 0.86f;                       // As in art/models/radio.py.
    private static Vector3 _pilot = new(-0.05f, 1.09f, -23.66f);    // Whom it looks at before anybody came near.
    private static float _opensWithin = 3f, _closesAt = 3.8f;       // Metres from your eyes.
    private static float _turnsAt = 25f, _turnTime = 0.25f;         // Degrees, seconds.
    // Metres from a hand to a knob: to take it wherever the fingers are, to take it while they aren't before a key, and to
    // lose it. Real hands come late and are off by more than the first.
    private static float _sure = 0.055f, _reach = 0.09f, _slips = 0.16f;
    private static float _tunesIn = 0.6f;                           // Seconds of rest before it plays what it is tuned to.
    private static float _sourceIn = 1.2f;                          // The same for the key for the source, which is read first.
    private static float _saysFor = 2f, _spin = 400f;               // Seconds, and degrees a second when a knob turns by itself.

    // The letters of a row, the smallest they get when a line is long, and how much of the row is free for them. Units.
    internal const float Letters = 40f, LeastLetters = 30f, RowWidth = 206f / 0.4f - RowLeft - RowRight;
    private const float RowLeft = 20f, RowRight = 14f;

    private static readonly Color Paper = new(0.01f, 0.05f, 0.08f, 0.9f), Line = new(0.3f, 0.8f, 1f, 0.9f);
    private static readonly Color Ink = new(0.88f, 0.94f, 0.96f), Card = new(0.05f, 0.17f, 0.22f, 0.95f), Lit = new(0.13f, 0.42f, 0.52f, 1f);
    private static readonly Color Chosen = new(0.08f, 0.3f, 0.38f, 0.95f), Needle = new(1f, 0.45f, 0.1f), Page = new(0.01f, 0.05f, 0.08f);
    private const float SettlesIn = 0.7f;                           // Seconds.

    private sealed class Button
    {
        public FingerPlate Plate;
        public RadioButton Target;
        public BoxCollider Box;
        public TextMeshProUGUI Label;
        public bool IsChosen, IsKnob, IsLarge;
        public string Name;      // Of its key on the set. Null when it has none.
        public RadioSet.Key Key; // On the set that the front is at now. Null also without the model.
    }

    private static readonly FingerPad Pad = new("HundoBuddyRadio");

    /// <summary>The words and keys, wherever they are now. They go to a set in the hall after the ship around it was hidden.</summary>
    internal static Transform Front => Pad.Root;

    private static readonly Button[] List = new Button[RadioFace.Rows];
    private static readonly List<Button> All = new();
    private static readonly SeatPress FromSeat = new();
    private static readonly Knob[] Knobs = { new(0), new(1) };

    // A hand that steers, carries something or holds a tool only passes by.
    private static readonly Func<Haptics.Hand, bool> IsBusy = hand =>
        HelmWheel.IsHolding(hand == Haptics.Hand.Left) || HandDesk.Busy((int)hand)
        || (hand == Haptics.Hand.Right && Inventory.main && Inventory.main.GetHeld() != null);

    private static SubRoot _ship;
    private static RadioAt _where;                                  // The one that the front is at,
    private static RadioStand _here;                                // and what stands there.
    private static FingerPanel _panel;                              // Null until there is something to read for the first time.
    private static GameObject _touch;                               // Everything in it that can be pressed.
    private static TextMeshProUGUI _title, _state, _heading, _details;
    private static GameObject _asks, _board;                        // The page with a question, and the large keys.
    private static readonly Button[] Answers = new Button[RadioFace.Answers.Length];
    private static RectTransform _needle;
    private static Button _play, _largePlay;
    private static int _page;
    private static float _lookAt, _filesAt;
    private static bool _isNear, _turns, _hasRig;
    private static int _pointedAt = -100;                           // The frame.
    private static int _tuned = -1, _tuneNotch;                     // Where the needle was turned to and doesn't play yet, or -1.
    private static bool _tunedWhileOn;
    private static float _tunesAt, _volumeSeen = -1f, _saysUntil;
    private static string _says;                                    // For a moment, instead of what it says else.
    private static RadioSource _source;                             // What it stood at when it was last written.
    private static int _sourceRows, _sourcePages;                   // Its own list comes first.

    /// <summary>You are so near that you can read and press everything on it.</summary>
    internal static bool IsNear => _isNear;

    /// <summary>While you play: a hand is on its way to it, or at it.</summary>
    internal static bool IsReached { get; private set; }

    /// <summary>You stand right before a set beside a table and look at it.</summary>
    internal static bool IsFaced { get; private set; }

    private static RadioSet Set => _here?.Set; // Null without the model.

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
        if (!ReferenceEquals(ship, _ship) || RadioStands.Of(RadioAt.Helm) is not { Exists: true })
        {
            Remove();
            if (!ModelStock.IsReady(RadioSet.Model) && !ModelStock.HasFailed(RadioSet.Model))
            {
                return; // In a moment.
            }
            Stand(ship);
        }
        bool hasEyes = ShipLife.EyesIn(ship, out Vector3 eyes);
        RadioStands.Tick(now);
        RadioStands.Show(ShipRadio.IsOn, eyes);
        GoTo(eyes);
        Tune(now);
        FollowKnobs();
        if (!hasEyes || !IsAt(eyes))
        {
            if (_isNear)
            {
                Rest();
            }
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
            _turns = _here.HasBoard; // It didn't know from where you would come.
            _lookAt = 0f;
            Open(RadioFace.WindowOf(isNear: true, plays: ShipRadio.IsOn));
        }
        Turn(eyes);
        IsFaced = Faces();
        if (Playtime.RadioVolume.Value != _volumeSeen)
        {
            if (_volumeSeen >= 0f)
            {
                Say($"Volume {Mathf.RoundToInt(Playtime.RadioVolume.Value * 100f)}%, only for you");
            }
            _volumeSeen = Playtime.RadioVolume.Value;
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

    /// <summary>
    /// The front goes to the set that is nearest. Not while you have a hand at this one, and at once when this one is gone:
    /// the hall takes it along when somebody has an alarm in the middle of a game.
    /// </summary>
    private static void GoTo(Vector3 eyes)
    {
        if (!Pad.Exists)
        {
            Forget(); // It hung in a hall that is gone.
            Pad.Open(_ship);
            _where = RadioAt.Helm;
            _here = RadioStands.Of(_where);
        }
        bool isStill = ReferenceEquals(RadioStands.Of(_where), _here);
        if (isStill && (IsReached || Knobs[0].Hand >= 0 || Knobs[1].Hand >= 0))
        {
            return;
        }
        RadioAt nearest = RadioStands.Nearest(isStill ? _where : RadioAt.Helm, eyes);
        if (isStill && nearest == _where)
        {
            return;
        }
        if (_isNear)
        {
            Rest();
        }
        _where = nearest;
        _here = RadioStands.Of(nearest);
        Pad.MoveTo(_here.On);
        ForgetKnobs();
        if (_panel != null)
        {
            Fit();
        }
        _lookAt = 0f;
    }

    /// <summary>Whether you are near enough to use it. In a hall it doesn't wake up under somebody who plays a ball right before it.</summary>
    private static bool IsAt(Vector3 eyes)
    {
        float closes = _here.HasBoard ? RadioPlaces.Closes : _closesAt, opens = _here.HasBoard ? RadioPlaces.Opens : _opensWithin;
        return (eyes - _here.At).magnitude <= (_isNear ? closes : opens) && (_isNear || !RadioTouch.IsInPlay);
    }

    private static void FollowFingers(float now)
    {
        IsReached = false;
        if (!XRSettings.enabled)
        {
            return;
        }
        if (TennisStand.IsHeld)
        {
            if (_here.HasBoard && RadioTouch.TryTip(now, out Vector3 tip, out Haptics.Hand hand))
            {
                Pad.Follow(tip, hand, now);
                Vector3 at = _panel.Root.InverseTransformPoint(tip) * (HelmPadLayout.UnitSize * 1000f);
                IsReached = RadioPlaces.IsReached(at.x, at.y, at.z * 0.001f * _here.Size);
            }
            else
            {
                Pad.Lost();
            }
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
        bool plays = ShipRadio.IsOn, isNew = _panel == null;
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
        _isNear = IsReached = IsFaced = false;
        _lookAt = 0f;
        Pad.Lost();
        FromSeat.Lost();
        ShipRadio.Close();
        Open(RadioFace.WindowOf(isNear: false, plays: ShipRadio.IsOn));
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
        _pointedAt = Time.frameCount;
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
        _hasRig = FromSeat.HasRig(now);
        return !IsTurning && SeatPress.MayPoint(_ship, _hasRig);
    }

    /// <summary>From the seat the laser or the crosshair is on one of its buttons, so nothing else takes the press.</summary>
    internal static bool OnButton => Time.frameCount - _pointedAt <= 1;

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
        Forget();
        RadioStands.Remove();
        _here = null;
        _ship = null;
        _tuned = -1;
    }

    /// <summary>There is no front any more.</summary>
    private static void Forget()
    {
        FromSeat.Lost();
        All.Clear();
        _panel = null;
        _touch = _asks = _board = null;
        _isNear = IsReached = IsFaced = false;
    }

    private static bool Faces()
    {
        if (!_here.HasBoard || _panel == null || !_panel.Root || !MainCamera.camera)
        {
            return false;
        }
        Transform head = MainCamera.camera.transform;
        Vector3 to = _panel.Root.position - head.position;
        return to.magnitude < FacesWithin && Vector3.Dot(head.forward, to.normalized) >= RadioPlaces.Looks;
    }

    /// <summary>How far a fingertip is from the front of the set beside a table, when it is on its way there. Otherwise endlessly far.</summary>
    /// <param name="tip">In the world.</param>
    internal static float Away(Vector3 tip)
    {
        if (!_isNear || !_here.HasBoard || _panel == null || !_panel.Root)
        {
            return float.MaxValue;
        }
        Vector3 at = _panel.Root.InverseTransformPoint(tip) * (HelmPadLayout.UnitSize * 1000f);
        float through = at.z * 0.001f * _here.Size;
        return RadioPlaces.IsReached(at.x, at.y, through) ? Mathf.Abs(through) : float.MaxValue;
    }

    /// <summary>Turns it towards you, but only once you have gone some way around it. A button shouldn't move under a finger.</summary>
    private static void Turn(Vector3 eyes)
    {
        if (IsReached || Knobs[0].Hand >= 0 || Knobs[1].Hand >= 0 || !_here.Towards(eyes, out float turn, out float lean))
        {
            return;
        }
        float off = Quaternion.Angle(_here.Way, Quaternion.Euler(lean, turn, 0f));
        _turns = off > (_turns ? 1f : _turnsAt);
        if (_turns)
        {
            float share = 1f - Mathf.Exp(-Time.deltaTime / _turnTime);
            _here.Aim(Mathf.LerpAngle(_here.Turn, turn, share), Mathf.Lerp(_here.Lean, lean, share));
            Hang();
        }
    }

    /// <summary>The words onto the front of the set.</summary>
    private static void Hang()
    {
        _panel.Root.localRotation = _here.Way;
        _panel.Root.localPosition = _here.Front;
    }

    /// <summary>Makes the front that of the set it is at now: as large, with the keys of that one, and with the large ones or not.</summary>
    private static void Fit()
    {
        _panel.Root.localScale = Vector3.one * (HelmPadLayout.UnitSize * _here.Size);
        Hang();
        _board.SetActive(_here.HasBoard);
        foreach (Button button in All)
        {
            button.Key = button.Name != null ? Set?.KeyOf(button.Name) : null;
            if (button.IsLarge || (button.IsKnob && Set != null))
            {
                // Where your hands have something else in them a knob can't be turned, but a finger can push it on.
                _panel.Plates.Remove(button.Plate);
                if (_here.HasBoard)
                {
                    _panel.Plates.Add(button.Plate);
                }
            }
        }
    }

    // ---------- The knobs ----------

    /// <summary>One of the two knobs in a hand.</summary>
    private sealed class Knob : Grab, IAtTheHelm
    {
        /// <summary>The hand that has it, or -1.</summary>
        public int Hand = -1;

        private readonly int _which;
        private Quaternion _last;
        private float _angle, _drawn = float.NaN; // Clockwise, in degrees: from silent, or from where it was when you came aboard.
        private bool _hasToSave;

        public Knob(int which) => _which = which;

        /// <summary>The middle of its flat end from the middle of the set, in metres: on a larger set it is further away.</summary>
        private Vector3 End => RadioFace.Knob(_which) * _here.Size;

        private bool IsVolume => _which == 0;
        private float Apart => IsVolume ? RadioFace.VolumeNotch : RadioFace.TuneNotch;
        private int Notch => IsVolume ? Mathf.RoundToInt(Playtime.RadioVolume.Value * 10f) : _tuneNotch;

        public override int Rank => HandDesk.Control;

        public override bool Ready(Player player) => Set is { Exists: true } && _isNear && !_ship.subDestroyed;

        public override float Distance(int hand, HandPlace at)
        {
            float miss = Hand >= 0 ? float.MaxValue : Miss(hand, at, isHeld: false);
            return miss < float.MaxValue && IsWithin(miss, hand == 0, InSet(at.Wrist), InSet(at), _here.Size) ? miss : float.MaxValue;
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
            if (Set is not { Exists: true } || Miss(hand, at, isHeld: true) > _slips)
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
                Sound(Set.Body.TransformPoint(RadioFace.Knob(_which)), isNotch: true);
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
                _tunesAt = float.NegativeInfinity; // There is nothing more to wait for.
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
                BarHands.Hold(Hand, Set.Body, HandBar.Knob(End, new Vector3(0f, 0f, 1f)));
                to = RadioFace.Drawn(_angle, Apart, Notch);
            }
            else if (!float.IsNaN(_drawn))
            {
                to = Mathf.MoveTowards(_drawn, to, _spin * Time.deltaTime);
            }
            if (to != _drawn)
            {
                _drawn = to;
                Set.TurnKnob(_which, IsVolume ? to - RadioFace.VolumeTurn * 0.5f : to);
            }
        }

        /// <summary>There is a new set, whose knobs were never turned.</summary>
        public void Forget() => _drawn = float.NaN;

        private float Miss(int hand, HandPlace at, bool isHeld) =>
            RadioFace.Miss(hand == 0, InSet(at.Wrist), InSet(at), End, isHeld);

        private static Quaternion InSet(HandPlace at) => Quaternion.Inverse(Set.Body.rotation) * at.Turn;

        /// <summary>In metres, however large the set is: a hand stays as large as it is.</summary>
        private static Vector3 InSet(Vector3 place) => Quaternion.Inverse(Set.Body.rotation) * (place - Set.Body.position);
    }

    /// <summary>Whether a hand that misses a knob by so much may take it.</summary>
    /// <param name="wrist">In the axes of the set, in metres, as how it is turned.</param>
    internal static bool IsWithin(float miss, bool isLeft, Vector3 wrist, Quaternion turn, float size = 1f) =>
        miss <= _sure || (miss <= _reach && !RadioFace.IsBeforeKey(isLeft, wrist, turn, size));

    /// <summary>Whether the hand that the laser comes out of has a knob. Then it points at something only by chance.</summary>
    internal static bool IsTurning => Knobs[0].Hand == 1 || Knobs[1].Hand == 1;

    private static void FollowKnobs()
    {
        if (Set != null)
        {
            Knobs[0].Follow();
            Knobs[1].Follow();
        }
    }

    private static void ForgetKnobs()
    {
        Knobs[0].Forget();
        Knobs[1].Forget();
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
        TuneTo(RadioFace.Further(_tuned >= 0 ? _tuned : Playing(), pieces, Count), _tunesIn);
    }

    /// <summary>
    /// The large key for the source. It goes on to the next kind of music as the knob would, so whoever looks through all
    /// of them starts none: the one he stops at plays after a moment.
    /// </summary>
    private static void NextSource()
    {
        int playing = Playing(), files = RadioFiles.Yours.Count;
        TuneTo(RadioFace.NextSource(_tuned >= 0 ? _tuned : playing, playing, Sources, RadioRules.Pieces.Length, files), _sourceIn);
    }

    private static void TuneTo(int at, float rest)
    {
        _tuned = at;
        _page = _sourcePages + Mathf.Max(_tuned, 0) / RadioFace.Rows;
        _tunedWhileOn = ShipRadio.IsOn;
        _tunesAt = Time.unscaledTime + rest;
        _lookAt = 0f;
    }

    private static void Tune(float now)
    {
        if (_tuned < 0)
        {
            return;
        }
        bool isOn = ShipRadio.IsOn;
        if (isOn != _tunedWhileOn)
        {
            _tuned = -1; // Somebody has pressed Play or Stop since. That is the later wish.
            _lookAt = 0f;
        }
        else if (isOn && now >= _tunesAt)
        {
            PlayTuned();
        }
    }

    /// <param name="withKey">You pressed Play for it.</param>
    private static void PlayTuned(bool withKey = false)
    {
        int at = _tuned;
        _tuned = -1;
        _lookAt = 0f;
        if (!ShipRadio.IsOn || at != Playing())
        {
            Choose(at, withKey);
        }
    }

    // ---------- What it says ----------

    // The whole list: the sources, the game's pieces, and your own files.
    private static int Sources => RadioSources.Dial.Length;
    private static int Count => Sources + RadioRules.Pieces.Length + RadioFiles.Yours.Count;

    /// <summary>Where in the whole list the one is that plays. -1 when nothing does, or something that isn't in yours.</summary>
    private static int Playing()
    {
        if (ShipRadio.Source is RadioSource source)
        {
            return Array.IndexOf(RadioSources.Dial, source);
        }
        if (!ShipRadio.IsOn)
        {
            return -1;
        }
        RadioFiles.Own file = ShipRadio.File;
        int own = file != null ? RadioFiles.Yours.IndexOf(file) : -1, piece = file == null ? ShipRadio.Piece : own >= 0 ? RadioRules.Pieces.Length + own : -1;
        return piece >= 0 ? Sources + piece : -1;
    }

    private static string NameOf(int at)
    {
        if (at < Sources)
        {
            return at < 0 ? "" : RadioSources.Dial[at].OnDial;
        }
        at -= Sources;
        int own = at - RadioRules.Pieces.Length;
        List<RadioFiles.Own> yours = RadioFiles.Yours;
        return own < 0 ? RadioRules.Pieces[at].Title : own < yours.Count ? "Mine: " + yours[own].Title : "";
    }

    private static void Write(float time)
    {
        RadioSource source = ShipRadio.Source;
        if (!ReferenceEquals(source, _source))
        {
            _source = source;
            _page = 0;
        }
        _sourceRows = source != null ? RadioSources.Ask(source, one => one.Rows, 0) : 0;
        _sourcePages = RadioFace.Pages(_sourceRows);
        ShipRadio.Set now = ShipRadio.Now;
        bool isOn = ShipRadio.IsOn;
        int piece = ShipRadio.Piece, count = Count;
        RadioFiles.Own file = ShipRadio.File;
        _tuned = _tuned < count ? _tuned : -1; // You have taken files of yours away.
        string title = _tuned >= 0 ? NameOf(_tuned) : source != null ? RadioSources.Ask(source, one => one.Title, source.Name) : now == null ? "Ship's radio"
            : file != null ? file.Title : piece >= 0 ? RadioRules.Pieces[piece].Title : "Your friend's own music";
        string state;
        if (time < _saysUntil)
        {
            state = _says;
        }
        else if (_isNear && _here.HasBoard && RadioTouch.IsInPlay)
        {
            state = "Not while a ball is in play.";
        }
        else if (_tuned >= 0)
        {
            state = !isOn ? "Press Play to hear it." : "Tuning in.";
        }
        else if (source != null)
        {
            state = RadioSources.Ask(source, one => one.State, "");
        }
        else if (now == null)
        {
            state = ShipRadio.Listener() is string friend ? $"{friend} listens to their own music" : "Off. Everybody aboard hears it.";
        }
        else if (now.Note.What == RadioNote.Says.File && (file == null || file.IsBroken))
        {
            state = piece >= 0 ? "Only your friend can hear this file." : "You can't hear this file.";
        }
        else if (RadioSpeaker.State == RadioSpeaker.Doing.Broken || now.Note.What == RadioNote.Says.Source)
        {
            state = "This one can't be played here.";
        }
        else
        {
            double length = piece >= 0 ? RadioRules.Pieces[piece].Length * 0.001 : RadioSpeaker.Length * 0.001;
            state = length > 0 ? $"{RadioRules.Clock(Math.Min(ShipRadio.Into, length))} of {RadioRules.Clock(length)}" : "One moment.";
        }
        Put(_title, title);
        Put(_state, state);
        if (_play.Label)
        {
            Put(_play.Label, !isOn ? "Play" : "Stop");
        }
        Put(_largePlay.Label, !isOn ? "Play" : "Stop");
        _play.Target.Hint = _largePlay.Target.Hint = !isOn ? "Play the ship's radio" : "Stop the ship's radio";

        int shown = _tuned >= 0 ? _tuned : Playing();
        _needle.gameObject.SetActive(shown >= 0);
        if (shown >= 0)
        {
            _needle.anchoredPosition = new Vector2(RadioFace.Spot(RadioFace.NeedleX(shown, count), 0f, 0f, 0f).X, _needle.anchoredPosition.y);
        }
        _page = (_page - _sourcePages) * RadioFace.Rows >= count ? 0 : _page;
        string[] question = _isNear && source != null ? RadioSources.Ask(source, one => one.Question, null) : null;
        Lay(question, time);
        for (int i = 0; i < RadioFace.Rows; i++)
        {
            Button row = List[i];
            if (question != null)
            {
                Show(row, "", "", false);
                continue;
            }
            if (_page < _sourcePages)
            {
                int which = RadioFace.LineAt(_page, i, _sourceRows);
                if (which == RadioFace.WayBack)
                {
                    Show(row, WayBack, "Everything else on the radio", false);
                    continue;
                }
                RadioRow line = RadioSources.Ask(source, one => one.RowAt(which), null);
                Show(row, line?.Text ?? "", line?.Hint ?? "", line is { IsChosen: true });
                continue;
            }
            int at = (_page - _sourcePages) * RadioFace.Rows + i;
            string name = NameOf(at);
            Show(row, name, "Play " + name, at == shown);
        }
    }

    /// <summary>Lays the page with a question over the list, or takes it away.</summary>
    private static void Lay(string[] question, float now)
    {
        bool asks = question != null;
        if (asks)
        {
            Put(_heading, question[0]);
            Put(_details, string.Join("\n", question, 1, question.Length - 1));
        }
        if (asks == _asks.activeSelf)
        {
            return;
        }
        _asks.SetActive(asks);
        foreach (Button button in asks ? List : Answers)
        {
            _panel.Plates.Remove(button.Plate); // A finger only looks for the first one where it is.
        }
        foreach (Button button in asks ? Answers : List)
        {
            // A second press of what was there a moment ago would be an answer that nobody has thought about.
            button.Plate.BlockedUntil = now + SettlesIn;
            _panel.Plates.Add(button.Plate);
        }
    }

    private static void Show(Button row, string text, string hint, bool isChosen)
    {
        Put(row.Label, text);
        row.Target.Hint = hint;
        row.Target.gameObject.SetActive(text.Length > 0);
        row.IsChosen = isChosen;
    }

    /// <summary>TextMeshPro lays a text out anew each time it is set, also when it is the same.</summary>
    private static void Put(TextMeshProUGUI label, string text)
    {
        if (label.text != text)
        {
            label.text = text;
        }
    }

    /// <summary>A few words in the window that answer what you just did.</summary>
    private static void Say(string words)
    {
        _says = words;
        _saysUntil = Time.unscaledTime + _saysFor;
        _lookAt = 0f;
    }

    // ---------- What the buttons do ----------

    private static void Choose(int at, bool withKey = false)
    {
        if (at < Sources)
        {
            _page = 0; // Its own list, also when the radio stands there already.
            ShipRadio.Choose(RadioSources.Dial[at], withKey);
            return;
        }
        at -= Sources;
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
        if (_page >= _sourcePages)
        {
            Choose((_page - _sourcePages) * RadioFace.Rows + row);
        }
        else if (ShipRadio.Source is RadioSource source)
        {
            int which = RadioFace.LineAt(_page, row, _sourceRows);
            if (which == RadioFace.WayBack)
            {
                _page = _sourcePages;
                return;
            }
            RadioSources.Do(source, one => one.RowAt(which)?.Pressed?.Invoke());
        }
    }

    private static void PlayOrStop()
    {
        if (_tuned >= 0 && !ShipRadio.IsOn)
        {
            PlayTuned(withKey: true);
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

    private static void Back()
    {
        _tuned = -1;
        if (!ShipRadio.Back())
        {
            Say("Only your friend can go back in their music.");
        }
    }

    private static void Answer(bool isYes)
    {
        if (ShipRadio.Source is RadioSource source)
        {
            RadioSources.Do(source, one => one.Answer(isYes));
        }
    }

    private static void TurnPage()
    {
        _page += _asks.activeSelf ? 0 : 1; // Write goes back to the first one after the last.
    }

    // ---------- Building ----------

    /// <summary>Puts the set there. Its words come once it plays, or when you are near for the first time.</summary>
    private static void Stand(SubRoot ship)
    {
        _ship = ship;
        bool isOnRail = !XRSettings.enabled;
        Vector3 at = isOnRail ? _onRail : _place;
        float size = isOnRail ? _sizeOnRail : 1f;
        Pad.Open(ship);
        RadioSet set = ModelStock.IsReady(RadioSet.Model) ? new RadioSet(ship.transform, at, size, isOnRail) : null;
        _where = RadioAt.Helm;
        _here = new RadioStand(ship.transform, at, size, set);
        RadioStands.Open(ship, _here);
        ForgetKnobs();
        _here.Towards(_pilot, out float turn, out float lean);
        _here.Aim(turn, lean);
    }

    private static void Build()
    {
        _panel = Pad.AddPanel(_ship.transform.position, _ship.transform.rotation);
        if (Set == null)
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
        Fit(_title, 34f); // Titles of songs are longer than the game's.
        Fit(_state, 26f);
        _touch = Place(_panel.Root, "Touch", default);
        for (int i = 0; i < RadioFace.Rows; i++)
        {
            int row = i;
            HelmPadLayout.Spot card = RadioFace.Spot(-8f, RadioFace.RowY[i], 206f, 27f);
            List[i] = Add("Row" + i, RadioFace.Row(i), card, "", Letters, () => ChooseRow(row), 0f);
            List[i].Plate.Copy.enabled = true;
            TextMeshProUGUI label = List[i].Label = Write(List[i].Target.transform, new HelmPadLayout.Spot(0f, 0f, card.Width, card.Height), Letters,
                TextAlignmentOptions.MidlineLeft);
            label.margin = new Vector4(RowLeft, 0f, RowRight, 0f);
            Fit(label, LeastLetters);
        }
        _play = Key("Play", -RadioFace.KeysApart, PlayOrStop);
        Key("Next", 0f, Next).Target.Hint = "Next piece";
        Key("More", RadioFace.KeysApart, TurnPage).Target.Hint = "More to choose from";
        Half(-RadioFace.KnobsX, -1, "-", "Quieter, only for you", () => ShipRadio.Louder(-1));
        Half(-RadioFace.KnobsX, 1, "+", "Louder, only for you", () => ShipRadio.Louder(1));
        Half(RadioFace.KnobsX, -1, "<", "Tune to the one before", () => TuneBy(-1));
        Half(RadioFace.KnobsX, 1, ">", "Tune to the one after", () => TuneBy(1));
        BuildBoard();
        BuildPage(); // Last, so that it is drawn over everything else.
        Fit();
        _lookAt = _filesAt = 0f;
        _volumeSeen = -1f;
        _turns = false;
    }

    /// <summary>The large keys that only the sets by the games have. They do what the small ones and the knobs do.</summary>
    private static void BuildBoard()
    {
        _board = Place(_touch.transform, "Board", default);
        Put(_board.transform, "Paper", RadioFace.Board).color = Paper;
        Large(0, "Back", "The piece before", Back);
        _largePlay = Large(1, "Play", "", PlayOrStop);
        Large(2, "Next", "Next piece", Next);
        Large(3, "Quieter", "Quieter, only for you", () => ShipRadio.Louder(-1));
        Large(4, "Source", "Other music", NextSource);
        Large(5, "Louder", "Louder, only for you", () => ShipRadio.Louder(1));
    }

    private static Button Large(int at, string text, string hint, UnityAction pressed)
    {
        HelmPadLayout.Spot spot = RadioFace.BoardKey(at);
        Button key = AddCard(spot, spot, text, 60f, pressed, _board.transform);
        key.IsLarge = true;
        key.Target.Hint = hint;
        return key;
    }

    /// <summary>A key that is only a card with words on it, also where the others are those of the set.</summary>
    /// <param name="spot">On the panel, and drawn on what it hangs on.</param>
    private static Button AddCard(HelmPadLayout.Spot spot, HelmPadLayout.Spot drawn, string text, float letters, UnityAction pressed, Transform on)
    {
        Button card = Add(null, spot, drawn, "", 0f, pressed, 0f, on);
        card.Plate.Copy.enabled = true;
        card.Label = Write(card.Target.transform, new HelmPadLayout.Spot(0f, 0f, drawn.Width, drawn.Height), letters, TextAlignmentOptions.Midline);
        card.Label.text = text;
        return card;
    }

    private static void BuildPage()
    {
        Image page = Put(_touch.transform, "Page", RadioFace.Page);
        page.color = Page;
        _asks = page.gameObject;
        page.transform.localPosition += new Vector3(0f, 0f, -RadioFace.PageStandsOut / HelmPadLayout.UnitSize);
        HelmPadLayout.Spot On(HelmPadLayout.Spot spot) => new(spot.X - RadioFace.Page.X, spot.Y - RadioFace.Page.Y, spot.Width, spot.Height);
        Put(page.transform, "Line", new HelmPadLayout.Spot(0f, RadioFace.Page.Height * 0.5f, RadioFace.Page.Width, 3f)).color = Line;
        _heading = Write(page.transform, On(RadioFace.Heading), 48f, TextAlignmentOptions.Midline);
        _heading.color = Line;
        Fit(_heading, 30f); // A friend's name can be long.
        _details = Write(page.transform, On(RadioFace.Details), 30f, TextAlignmentOptions.TopLeft);
        _details.enableWordWrapping = true;
        Fit(_details, 22f);
        for (int i = 0; i < Answers.Length; i++)
        {
            bool isYes = i == 0;
            HelmPadLayout.Spot spot = RadioFace.Answers[i];
            string text = isYes ? "OK" : "No";
            Button button = Answers[i] = AddCard(spot, On(spot), text, 72f, () => Answer(isYes), page.transform);
            button.Target.Hint = text;
            _panel.Plates.Remove(button.Plate); // Until there is something to ask.
        }
        _asks.SetActive(false);
    }

    private static Button Key(string name, float x, UnityAction pressed)
    {
        HelmPadLayout.Spot spot = RadioFace.Spot(x, RadioFace.KeysY, 54f, 42f);
        return Add(name, spot, spot, name, 46f, pressed, 0f);
    }

    /// <summary>
    /// One half of a knob, for the laser and the crosshair: a notch to the left or to the right. At the helm a finger goes
    /// through it, as a hand turns the knob. Without the model there is no knob, and these are two buttons.
    /// </summary>
    private static void Half(float x, int side, string text, string hint, UnityAction pressed)
    {
        HelmPadLayout.Spot spot = RadioFace.Spot(x + side * 14f, RadioFace.KnobsY, 26f, 50f);
        Button half = Add(null, spot, spot, text, 60f, pressed, Set != null ? RadioFace.KnobStandsOut : 0f);
        half.Target.Hint = hint;
        half.IsKnob = true;
        half.Plate.Sound = SoundStock.Knob;
    }

    /// <param name="key">The name of its key on the set. Null when it has none.</param>
    /// <param name="spot">What can be pressed, which may be more than what is drawn.</param>
    /// <param name="standsOut">How far it stands out of the plane with the words, in metres.</param>
    /// <param name="on">What it is drawn on, when that isn't the panel itself.</param>
    private static Button Add(string key, HelmPadLayout.Spot spot, HelmPadLayout.Spot drawn, string text, float size,
        UnityAction pressed, float standsOut, Transform on = null)
    {
        Image card = Put(on ? on : _touch.transform, "Button", drawn);
        card.enabled = Set == null;
        // Its own object is what the laser and the crosshair find. It is a trigger, so nobody bumps into it.
        card.gameObject.layer = LayerID.Useable;
        BoxCollider box = card.gameObject.AddComponent<BoxCollider>();
        box.isTrigger = true;
        float high = standsOut / HelmPadLayout.UnitSize;
        box.center = on ? Vector3.zero : new Vector3(spot.X - drawn.X, spot.Y - drawn.Y, high * -0.5f);
        box.size = new Vector3(spot.Width, spot.Height, high + 10f);
        RadioButton target = card.gameObject.AddComponent<RadioButton>();
        var click = new UnityEvent();
        var plate = new FingerPlate { Button = target, Click = click, Copy = card, Spot = spot, State = FingerPlate.Look.Ready };
        target.Plate = plate;
        var button = new Button { Plate = plate, Target = target, Box = box, Name = key };
        click.AddListener(() =>
        {
            if (button.Key != null)
            {
                RadioSet.Dip(button.Key, Time.unscaledTime);
            }
            pressed();
            _lookAt = 0f; // So that what it did is seen at once.
        });
        if (Set == null && text.Length > 0)
        {
            button.Label = Write(card.transform, new HelmPadLayout.Spot(0f, 0f, drawn.Width, drawn.Height), size, TextAlignmentOptions.Midline);
            button.Label.text = text;
        }
        if (Set == null || key != null)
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
        text.richText = text.parseCtrlCharacters = false; // The name of a song or a file can have anything in it.
        return text;
    }

    /// <summary>What is too long gets smaller letters first, and only then an end that is cut off.</summary>
    private static void Fit(TextMeshProUGUI label, float least)
    {
        label.fontSizeMax = label.fontSize;
        label.fontSizeMin = least;
        label.enableAutoSizing = true;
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
        if (Time.unscaledTime < plate.BlockedUntil)
        {
            return;
        }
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
