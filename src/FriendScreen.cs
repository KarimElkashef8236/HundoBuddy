using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// A screen at the helm that shows what a friend outside sees.
///
/// While one of you steers and the other dives, the one aboard only has a name on a marker. When a friend is outside, a
/// slim bar with their name, depth and air hangs at the upper right of the helm's window. A press on it opens the
/// picture, another goes on to the next friend, and after the last one it closes. A press on the picture leaves a
/// "look here" marker at that place in the world.
///
/// Your own game draws the picture (see FriendCamera), only while you look at it, and only as often as your view stays
/// smooth (see PictureBudget). It can only show what your game has loaded, so far away there is no signal.
/// </summary>
internal static class FriendScreen
{
    // In the ship's axes, where the bow is at negative z and the pilot's right at negative x. The middle of the bar.
    // Not constants, so they can be tried out while the game runs.
    internal static Vector3 Place = new(-0.72f, 1.43f, -25.15f);
    private static float UnitSize = 0.56f / EyesRules.Width;

    private const float Near = 3.5f;          // How close your eyes have to be to it.
    private const float LooksWithin = 0.643f; // The cosine of 50 degrees.
    private const float TooOld = 1f;
    private const float LookAgain = 0.5f;
    private const float WaitForAnswer = 1f;   // A friend's game may say that they don't want this.
    private const float ClosesAfter = 8f;     // Once a friend came in.
    private const float LowAir = 20f;
    private const string PictureOff = "The picture of what your friend sees is off, so your view stays smooth.";

    private static readonly Color Edge = new(0.3f, 0.8f, 1f, 0.7f), Dim = new(0.3f, 0.8f, 1f, 0.25f);
    private static readonly PictureBudget Budget = new(12f, 6f);
    private static readonly List<ushort> Ids = new(), Outside = new();

    private static ConfigEntry<bool> _on;
    private static SubRoot _ship, _helm;
    private static GameObject _glass, _screen;
    private static RawImage _picture;
    private static Image _barEdge, _dot;
    private static TextMeshProUGUI _name, _numbers, _note;

    private static ushort? _open;
    private static object _friend;
    private static GameObject _body;
    private static FriendSignal _signal;
    private static bool _failed, _hasRig, _light, _far, _noPicture, _looked;
    private static float _nextLook, _waitUntil, _drawnAt, _insideSince;
    private static float _nextWords;
    private static ushort _shownId;
    private static int _depth = -1, _air = -1;
    private static string _shownName, _shownNote, _offer;

    private static EyesRules.Part _part;
    private static int _pointedAt = -100; // The frame in which a press would do something here.
    private static Vector2 _at;
    // A press of a hand that may be about to take the wheel.
    private static readonly SeatPress Trigger = new();

    /// <summary>Whether this is switched on. Whoever switches it off isn't watched either.</summary>
    public static bool On => _on.Value;

    /// <summary>Who is on, and how well, for tests in the game.</summary>
    internal static ushort? Watched => _open;

    internal static FriendSignal Signal => _signal;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "FriendScreen", true,
            "At the Cyclops's helm, show what a friend outside sees on a small screen. Off also means that friends can't look through your eyes.");

    public static void Register() => FriendEyes.Register();

    public static void Tick()
    {
        float now = Time.unscaledTime;
        FriendEyes.Tick(On, now);
        SubRoot ship = On && NitroxBridge.InSession(out _) ? ShipLife.Aboard() : null;
        // By reference, because a ship that was destroyed counts as null.
        if (!ReferenceEquals(ship, _ship) || (ship && !_failed && !_glass))
        {
            Leave();
            _ship = ship;
            if (ship)
            {
                Budget.TryAgain();
                _failed = !Build(ship);
            }
        }
        if (!ship || _failed)
        {
            return;
        }
        SubRoot helm = HelmControls.Steering();
        if (helm != _helm)
        {
            _helm = helm;
            if (helm)
            {
                Budget.TryAgain();
            }
        }
        if (!ShipLife.EyesIn(ship, out Vector3 eyes) || (eyes - Place).sqrMagnitude > Near * Near || eyes.z < Place.z || HelmCameras.Open)
        {
            GoDark();
            return;
        }
        if (now >= _nextLook)
        {
            _nextLook = now + LookAgain;
            LookForFriends(now);
        }
        ushort? shown = _open ?? (Outside.Count > 0 ? Outside[0] : null);
        if (shown == null)
        {
            GoDark();
            return;
        }
        SetActive(_glass, true);
        if (_nextWords != _nextLook || shown.Value != _shownId)
        {
            _nextWords = _nextLook;
            _shownId = shown.Value;
            ShowWords(_shownId);
        }
        Point(now);
        if (_open != null)
        {
            ShowPicture(_open.Value, now);
        }
    }

    public static void Reset()
    {
        Leave();
        _open = null;
        FriendEyes.Reset();
    }

    private static void Leave()
    {
        FriendCamera.Remove();
        if (_glass)
        {
            UnityEngine.Object.Destroy(_glass);
        }
        _glass = _screen = null;
        _picture = null;
        _barEdge = _dot = null;
        _name = _numbers = _note = null;
        _ship = _helm = null;
        _friend = null;
        _body = null;
        _failed = _noPicture = _looked = false;
        _nextLook = _nextWords = 0f;
        Trigger.Lost();
        Outside.Clear();
    }

    private static void GoDark()
    {
        Budget.Rest(Time.unscaledDeltaTime);
        SetActive(_glass, false);
        Trigger.Lost();
        _looked = false;
        FriendCamera.Forget();
    }

    // ---------- Friends ----------

    private static void LookForFriends(float now)
    {
        _hasRig = Hooks.SubmersedVr && HandSync.LocalHands(out _, out _) && PointerInput.Resolve();
        _offer = null;
        Outside.Clear();
        NitroxBridge.RemotePlayerIds(Ids);
        foreach (ushort id in Ids)
        {
            object remote = NitroxBridge.FindRemote(id);
            if (NitroxBridge.BodyOf(remote) && !IsInside(remote))
            {
                Outside.Add(id);
            }
        }
        if (_open == null)
        {
            return;
        }
        _friend = NitroxBridge.FindRemote(_open.Value);
        _body = NitroxBridge.BodyOf(_friend);
        if (_friend == null)
        {
            Open(null, now);
            return;
        }
        if (Outside.Contains(_open.Value))
        {
            _insideSince = now;
        }
        else if (now - _insideSince > ClosesAfter)
        {
            Open(null, now);
            return;
        }
        _signal = FindSignal(_open.Value, now);
    }

    private static bool IsInside(object remote)
    {
        Vehicle vehicle = NitroxBridge.Vehicles.Of(remote);
        return vehicle ? vehicle.docked : NitroxBridge.SubRootOf(remote) || NitroxBridge.PodOf(remote);
    }

    private static FriendSignal FindSignal(ushort id, float now)
    {
        if (!_body || IsInside(_friend))
        {
            return FriendSignal.Aboard;
        }
        bool answered = FriendEyes.TryRead(id, now, out _, out byte says);
        if (EyesRules.IsRefused(says))
        {
            return FriendSignal.Refused;
        }
        if (answered && EyesRules.InMenu(says))
        {
            return FriendSignal.Menu;
        }
        Vector3 at = _body.transform.position;
        _far = EyesRules.IsFar(_far, Vector3.Distance(at, MainCamera.camera.transform.position)) || !IsLoaded(at);
        return _far ? FriendSignal.Far : FriendSignal.Good;
    }

    /// <summary>Whether the plants, rocks and creatures there exist in your game. The sea floor reaches further.</summary>
    private static bool IsLoaded(Vector3 at)
    {
        LargeWorldStreamer world = LargeWorldStreamer.main;
        return world && world.cellManager != null
               && world.cellManager.AreCellsLoaded(new Bounds(at, Vector3.one * 4f), LargeWorldEntity.CellLevel.Medium);
    }

    private static void Open(ushort? friend, float now)
    {
        _open = friend;
        _friend = friend.HasValue ? NitroxBridge.FindRemote(friend.Value) : null;
        _body = NitroxBridge.BodyOf(_friend);
        _insideSince = now;
        _looked = false;
        _drawnAt = float.NegativeInfinity;
        _nextLook = 0f;
        _signal = FriendSignal.Good;
        _far = false;
        _offer = null;
        FriendCamera.Forget();
        SetActive(_screen, friend.HasValue);
        if (friend == null)
        {
            FriendCamera.Remove();
            Budget.Rest(Time.unscaledDeltaTime);
        }
    }

    // ---------- Words ----------

    private static void ShowWords(ushort id)
    {
        object remote = NitroxBridge.FindRemote(id);
        GameObject body = NitroxBridge.BodyOf(remote);
        string name = NitroxBridge.NameOf(remote, id);
        if (name != _shownName)
        {
            _shownName = name;
            _name.text = name;
            _depth = _air = -1;
            _offer = null;
        }
        bool inside = IsInside(remote);
        int depth = inside || !body ? 0 : EyesRules.Metres(_depth, Mathf.Max(0f, Ocean.GetDepthOf(body)));
        int air = inside || !FriendWatch.TryAir(id, out float seconds) ? 0 : Mathf.CeilToInt(seconds);
        if (depth != _depth || air != _air)
        {
            _depth = depth;
            _air = air;
            _numbers.text = EyesRules.Numbers(depth, air);
            _numbers.color = air > 0 && air < LowAir && depth > 0 ? new Color(1f, 0.35f, 0.25f) : Color.white;
        }
    }

    private static void ShowNote(string note)
    {
        if (!ReferenceEquals(note, _shownNote))
        {
            _shownNote = note;
            _note.text = note;
        }
    }

    /// <summary>The laser or the crosshair is on a part of this screen that takes the press, so nothing behind it may.</summary>
    internal static bool TakesPress => Time.frameCount - _pointedAt <= 1;

    // ---------- Pointing and pressing ----------

    private static void Point(float now)
    {
        _part = EyesRules.Part.Nothing;
        Transform aim = _hasRig ? PointerInput.Aim() : MainCamera.camera.transform;
        if (aim && MayPoint())
        {
            Transform glass = _glass.transform;
            if (EyesRules.Hits(glass.InverseTransformPoint(aim.position), glass.InverseTransformDirection(aim.forward), out Vector2 at))
            {
                _at = at;
                _part = EyesRules.PartAt(at, _open != null);
            }
        }
        if (_hasRig && _part != EyesRules.Part.Nothing)
        {
            HelmButtons.OnSomethingElse(); // Also where a press does nothing: whoever means the screen doesn't mean the lights.
        }
        bool onPicture = _part == EyesRules.Part.Picture && CanMark(now);
        _barEdge.color = _part == EyesRules.Part.Title ? Edge : Dim;
        _dot.enabled = onPicture;
        if (_part == EyesRules.Part.Nothing || (_part == EyesRules.Part.Picture && !onPicture))
        {
            Trigger.Lost();
            return;
        }
        if (onPicture)
        {
            _dot.rectTransform.anchoredPosition = _at;
        }
        _pointedAt = Time.frameCount;
        ButtonReferee.PointsAtOurs(); // So that A presses it with a tool in your hand, too.
        Offer(onPicture);
        if (Trigger.Comes(_hasRig, now))
        {
            Press(now);
        }
    }

    private static bool MayPoint()
    {
        Player player = Player.main;
        // The laser comes out of the right hand, also when that hand is steering and points wherever the wheel takes it.
        bool steers = _hasRig && HelmWheel.IsHolding(left: false);
        return !steers && HelmControls.HandsFree() && !HelmControls.Typing() && !HelmButtons.OnButton
               && (!player.cinematicModeActive || HelmControls.Steering()) && !player.GetPDA().isInUse && !Builder.isPlacing;
    }

    private static bool CanMark(float now) =>
        _signal == FriendSignal.Good && now - _drawnAt < TooOld && Plugin.LookHereMarkers.Value && HandSync.AnyPeer;

    private static void Press(float now)
    {
        if (_part == EyesRules.Part.Title)
        {
            Haptics.Buzz(Haptics.Hand.Right, 0.03f, 80f, 0.3f);
            Open(EyesRules.Next(Outside, _open), now);
            return;
        }
        Vehicle vehicle = NitroxBridge.Vehicles.Of(_friend);
        if (FriendCamera.TryRay(EyesRules.InPicture(_at), out Ray ray)
            && !Markers.Point(ray.origin, ray.direction, vehicle ? vehicle.transform : null))
        {
            GameMessages.Show("That is too far away to mark.");
        }
    }

    /// <summary>Says what a press would do.</summary>
    private static void Offer(bool onPicture)
    {
        HandReticle reticle = HandReticle.main;
        if (!reticle)
        {
            return;
        }
        _offer ??= _open == null ? $"See through {_shownName}'s eyes"
            : EyesRules.Next(Outside, _open) == null ? "Close the picture" : "Next friend";
        reticle.SetTextRaw(HandReticle.TextType.Hand, onPicture ? "Mark this place for both of you" : _offer);
        reticle.SetIcon(HandReticle.IconType.Hand);
    }

    // ---------- The picture ----------

    private static void ShowPicture(ushort id, float now)
    {
        float lastFrame = Time.unscaledDeltaTime, shouldTake = OutsideScreen.FrameTime();
        bool looks = LooksAtIt(), paused = OutsideScreen.ShowsPicture, wanted = _signal == FriendSignal.Good && _body && !_noPicture;
        if (looks)
        {
            _waitUntil = _looked ? _waitUntil : now + WaitForAnswer;
            FriendEyes.Watch(id, now);
        }
        _looked = looks;
        bool answered = FriendEyes.TryRead(id, now, out Quaternion head, out byte says);
        if (EyesRules.IsRefused(says))
        {
            _signal = FriendSignal.Refused; // Before the next look at everything else.
            wanted = false;
        }
        if (wanted)
        {
            // Without an answer, the avatar still turns left and right with its head.
            Transform eyes = _body.transform;
            FriendCamera.Follow(eyes.TransformPoint(HandSync.AvatarEyes), answered ? head : eyes.rotation, lastFrame);
            _light = answered && EyesRules.HasLight(says);
        }
        bool stopped = Budget.Stopped != null;
        if (!wanted || !looks || paused || !HelmControls.HandsFree() || (!answered && now < _waitUntil))
        {
            Budget.Rest(lastFrame);
        }
        else if (Budget.Frame(lastFrame, shouldTake))
        {
            Draw(shouldTake, now);
        }
        if (!stopped && Budget.Stopped != null)
        {
            FriendCamera.Remove();
            GameMessages.Show(PictureOff, PictureOff + " Reason: " + Budget.Stopped + ". Pictures drawn: " + FriendCamera.Drawn + ".");
        }
        if (paused && wanted && now - _drawnAt < 2f * TooOld)
        {
            _drawnAt = now; // The last one stays while the other screen needs the time.
        }
        Texture picture = wanted && now - _drawnAt < TooOld ? FriendCamera.Picture : null;
        _picture.texture = picture;
        _picture.enabled = picture;
        ShowNote(picture ? paused ? "paused" : "" : _signal != FriendSignal.Good ? NoSignal(_signal)
            : _noPicture || Budget.Stopped != null ? "Picture off" : "...");
    }

    // Kept, so the same text isn't made every frame.
    private static readonly string[] Notes = new string[Enum.GetValues(typeof(FriendSignal)).Length];

    private static string NoSignal(FriendSignal signal) => Notes[(int)signal] ??= $"No signal\n<size=60%>{EyesRules.Reason(signal)}</size>";

    /// <summary>Name, depth and air don't need the picture, so whatever goes wrong with it stays here.</summary>
    private static void Draw(float shouldTake, float now)
    {
        try
        {
            float took = FriendCamera.Draw(_body, _light, now);
            if (took >= 0f)
            {
                _drawnAt = now;
                Budget.Drew(took / 1000f, shouldTake);
                return;
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("friend-picture", "The screen with a friend's view can't draw its picture. " + e);
        }
        _noPicture = true;
        FriendCamera.Remove();
    }

    private static bool LooksAtIt()
    {
        Transform eyes = MainCamera.camera.transform;
        return Vector3.Dot(eyes.forward, (_picture.transform.position - eyes.position).normalized) > LooksWithin;
    }

    // ---------- Building ----------

    private static bool Build(SubRoot ship)
    {
        CyclopsHelmHUDManager helm = ship.GetComponentInChildren<CyclopsHelmHUDManager>(true);
        TextMeshProUGUI letters = helm ? helm.depthText : null;
        if (!letters)
        {
            Plugin.LogOnce("friend-screen", "This Cyclops's helm isn't as expected, so it has no screen for what a friend sees.");
            return false;
        }
        _glass = new GameObject("HundoBuddy friend screen", typeof(RectTransform), typeof(Canvas));
        _glass.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace; // Without a raycaster the laser goes through it.
        Transform root = _glass.transform;
        root.SetParent(ship.transform, false);
        root.localPosition = Place;
        root.localRotation = Quaternion.LookRotation(Place - OutsideScreen.Eyes, Vector3.up);
        root.localScale = Vector3.one * UnitSize;
        const float wide = EyesRules.Width, bar = EyesRules.Title, high = EyesRules.Picture;
        ((RectTransform)root).sizeDelta = new Vector2(wide, bar);

        OutsideScreen.Add<Image>("Bar", root, Vector2.zero, new Vector2(wide, bar)).color = new Color(0.01f, 0.05f, 0.08f, 0.7f);
        _barEdge = OutsideScreen.Add<Image>("Edge", root, new Vector2(0f, -bar / 2f), new Vector2(wide, 3f));
        _name = Words("Name", root, letters, new Vector2(-105f, 0f), 246f, 28f, TextAlignmentOptions.Left);
        _numbers = Words("Numbers", root, letters, new Vector2(127f, 0f), 202f, 28f, TextAlignmentOptions.Right);
        _name.richText = false; // Players choose their names themselves.

        _screen = new GameObject("Screen", typeof(RectTransform));
        Transform screen = _screen.transform;
        screen.SetParent(root, false);
        var middle = new Vector2(0f, (bar + high) / 2f);
        OutsideScreen.Add<Image>("Back", screen, middle, new Vector2(wide, high)).color = new Color(0.01f, 0.03f, 0.05f, 0.92f);
        _picture = OutsideScreen.Add<RawImage>("Picture", screen, middle, new Vector2(wide, high));
        _picture.enabled = false;
        _note = Words("Note", screen, letters, middle, wide - 24f, 40f, TextAlignmentOptions.Center);
        for (int side = -1; side <= 1; side += 2)
        {
            OutsideScreen.Add<Image>("Edge", screen, middle + new Vector2(side * wide / 2f, 0f), new Vector2(3f, high)).color = Edge;
            OutsideScreen.Add<Image>("Edge", screen, middle + new Vector2(0f, side * high / 2f), new Vector2(wide + 3f, 3f)).color = Edge;
        }
        _dot = OutsideScreen.Add<Image>("Pointer", screen, middle, new Vector2(9f, 9f));
        _dot.color = Color.cyan;
        _dot.enabled = false;

        _shownName = _shownNote = _offer = null;
        _depth = _air = -1;
        _drawnAt = float.NegativeInfinity;
        _screen.SetActive(_open != null);
        _glass.SetActive(false);
        return true;
    }

    private static TextMeshProUGUI Words(string name, Transform root, TextMeshProUGUI like, Vector2 at, float wide, float size,
        TextAlignmentOptions alignment)
    {
        TextMeshProUGUI text = OutsideScreen.AddText(name, root, like);
        text.rectTransform.anchoredPosition = at;
        text.rectTransform.sizeDelta = new Vector2(wide, size * 2.6f);
        text.fontSize = size;
        text.alignment = alignment;
        text.color = Color.white;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }

    private static void SetActive(GameObject thing, bool active)
    {
        if (thing && thing.activeSelf != active)
        {
            thing.SetActive(active);
        }
    }
}
