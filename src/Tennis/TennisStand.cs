using System;
using HundoBuddy.Halls;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy.Tennis;

/// <summary>
/// Standing at the table: the ship may do what it likes, you don't notice.
///
/// Usually the VR rig hangs on your character, which walks, is pushed and is moved by Nitrox. Here it is nailed to the
/// ship instead, at one place that only changes in a blink or with your stick, so the head, the controllers and the table
/// always belong to the same moment of the ship. The walking copy follows below your head, for the friend and the server.
///
/// Everything that is taken away from the game is given back by Give, on every way out. The buttons are more careful
/// still: they are only locked in frames in which all is well (see Check), so forgetting to unlock them isn't possible.
/// </summary>
internal static partial class TennisStand
{
    private const int SteadyFrames = 3; // The new zero is known before the head is measured from it.
    private const int MostRecentres = 10; // In one stay. More than that isn't you, but a zero that doesn't hold still.

    private static readonly HookGuard Guard = new("standing at the table tennis table");
    private static readonly NewPlace Asked = new();

    private static SubRoot _ship;
    private static Transform _shipRoot, _standIn;
    private static bool _isLeft, _isPlaced, _isVr, _wasInSession, _wasConnected;
    private static Vector3 _place, _head;       // The rig, and where your head was last seen, both in the ship's axes.
    private static Quaternion _way;
    private static float _aside;                // Where ahead is in your room, in degrees from SteamVR's ahead. See TakePlace.
    private static Vector2 _stepping;
    private static int _stepped;
    private static float _tableHeight;
    private static TennisSteam.Zero _zero;
    private static int _zeroChangedAt, _recentres;
    private static Vector3 _standInBefore;
    private static float _facingBefore;

    /// <summary>You stand at the table. Stays true while a menu is open.</summary>
    public static bool IsHeld { get; private set; }

    /// <summary>Set it to free the game's buttons without leaving the table. Taking a bat and leaving end it.</summary>
    public static bool IsPaused { get; set; }

    /// <summary>Your end of the table. It stays yours when the ends are changed: then the whole table turns round.</summary>
    internal static Side End { get; private set; }

    /// <summary>How often you were put somewhere else, so whoever follows the bat knows that its path is broken.</summary>
    internal static int Jumps { get; private set; }

    /// <summary>A window of the game is open, so nobody can be put at a table now.</summary>
    internal static bool HasOpenWindow => IsWindowOpen();

    /// <summary>"Stand here" was pressed and waits for the trigger, which means nothing else until then.</summary>
    public static bool IsTurning => Asked.IsOpen;

    /// <summary>The setting, in metres. Raises the table by lowering you, in a blink.</summary>
    public static float TableHeight
    {
        get => _tableHeight;
        set
        {
            float height = value < -0.2f ? -0.2f : value > 0.2f ? 0.2f : value;
            if (height == _tableHeight || float.IsNaN(height))
            {
                return;
            }
            float change = height - _tableHeight;
            _tableHeight = height;
            if (IsHeld && _isVr)
            {
                Blink();
                _place.y -= change; // Not measured again: you may be bending down right now.
            }
        }
    }

    // ---------- Coming and going ----------

    /// <summary>Puts you at your end, in a blink. False, and nothing has changed, when that isn't possible now.</summary>
    public static bool Take(SubRoot ship, Side end, bool areEndsChanged) => Take(ship, end, areEndsChanged, null, null);

    /// <param name="plan">Where a guest of the hall wants you to stand, and then there are no ends. Null: at the tennis table.</param>
    private static bool Take(SubRoot ship, Side end, bool areEndsChanged, IStandPlan plan, IHallGuest guest)
    {
        Give();
        try
        {
            if (!Guard.On || !TennisHub.IsFine || (end == Side.None && plan == null) || !ship || MustLeave(ship) || IsWindowOpen())
            {
                return false;
            }
            _isVr = Hooks.SubmersedVr && XRSettings.enabled;
            // Without SteamVR's buttons there would be no way back to the game's menu.
            if (_isVr && (!Resolve() || !_rig || !TennisHands.Resolve() || !TryHead(out _, out _) || !AreHandsFree()))
            {
                Plugin.Verbose($"No table tennis now: buttons {Resolve()}, view {TryHead(out _, out _)}, "
                    + $"controllers {TennisHands.Resolve()}, hands {AreHandsFree()}.");
                return false;
            }
            _wasInSession = ShipHome.InSession;
            _wasConnected = false;
            _recentres = 0;
            _ship = ship;
            _shipRoot = ship.transform;
            _standIn = _wasInSession ? NitroxBridge.Tennis.StandIn : null;
            _standInBefore = _standIn ? _standIn.localPosition : default;
            _facingBefore = MainCameraControl.main.rotationX;
            _takenAt = Time.frameCount;
            _failedMenus = 0;
            _plan = plan;
            _guest = guest;
            IsPaused = _isPlaced = false;
            IsHeld = true;
            TennisHands.Restart();
            TennisHub.Start();
            if (plan != null)
            {
                Arrive();
            }
            else
            {
                ToEnd(end, areEndsChanged);
            }
            Check();
            return IsHeld;
        }
        catch (Exception e)
        {
            Failed(e);
            Give();
            return false;
        }
    }

    /// <summary>
    /// Everything back as it was. Safe to call at any time and more than once. Each part is on its own, so one that fails
    /// can't keep the others from being given back.
    /// </summary>
    public static void Give()
    {
        if (!IsHeld)
        {
            return;
        }
        IsHeld = false; // First: from here on nothing is nailed or locked again, whatever happens below.
        IsPaused = false;
        Asked.Drop();
        Try(Unlock);
        Try(GiveBackBody);
        Try(StopDrawing);
        _ship = null;
        _shipRoot = _standIn = null;
        _plan = null;
        _guest = null;
        Jumps++;
    }

    private static readonly Action Unlock = Free, GiveBackBody = PutBack, StopDrawing = TennisHub.Stop;

    private static void Try(Action part)
    {
        try
        {
            part();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("tennis-give", $"Something couldn't be put back after table tennis. {e}");
        }
    }

    /// <summary>The walking copy where you took the bat, and the way you looked. Only while you are still in this ship.</summary>
    private static void PutBack()
    {
        Player player = Player.main;
        if (!player || !_ship || player.currentSub != _ship || !player.IsAlive() || player.cinematicModeActive)
        {
            return; // The game has put you somewhere else, and that is where you belong now.
        }
        ViewFade.Dark(stay: false);
        if (MainCameraControl.main)
        {
            MainCameraControl.main.rotationX = _facingBefore;
        }
        // Rejoining makes a new copy, which already is where it should be.
        if (_standIn && ReferenceEquals(_standIn, NitroxBridge.Tennis.StandIn))
        {
            _standIn.localPosition = _standInBefore;
            NitroxBridge.Tennis.StopFalling();
        }
    }

    // ---------- Where you stand ----------

    /// <summary>
    /// To one end of the table, in a blink. SteamVR's "ahead" points at the friend there. Only the first time are you
    /// measured. After that your room goes to the other end as it is: measured again wherever you happen to be, you would
    /// stand nearer to a real wall after each game.
    /// </summary>
    public static void ToEnd(Side end, bool areEndsChanged)
    {
        if (!IsHeld || HasGuest)
        {
            return;
        }
        bool isLeft = StandSums.IsLeft(end, areEndsChanged), isSame = isLeft == _isLeft;
        End = end;
        _isLeft = isLeft;
        if (!_isPlaced)
        {
            Put();
        }
        else if (!isSame)
        {
            Blink();
            _place = StandSums.Across(_place);
            _way = StandSums.Turn(StandSums.Yaw(_isLeft) - _aside);
            Nail();
            MoveBody();
        }
    }

    /// <summary>
    /// "Stand here" was pressed. Nothing moves yet, because now you look at the panel and not where you want to play. Look
    /// there and pull the trigger: see TakePlace.
    /// </summary>
    public static void FaceHead()
    {
        if (IsHeld && _isVr)
        {
            Asked.Ask();
        }
    }

    /// <summary>Everything stays where it is.</summary>
    public static void StopTurning() => Asked.Drop();

    /// <summary>
    /// Once a picture, before the hands are read. With the trigger, wherever you are in your room and whichever way you
    /// look, that is your place. The way is kept for the other end of the table as well, and for the next match, until
    /// SteamVR is re-centred.
    /// </summary>
    internal static void TakePlace()
    {
        if (Asked.IsOpen && TryHead(out _, out Quaternion head)
            && Asked.Step(HasGuest ? _guest.IsTriggerHeld : TennisHands.IsTriggerDown, IsLocked && StandSums.LooksAhead(head)))
        {
            _zero = TennisSteam.ReadZero();
            _aside = StandSums.Heading(head);
            if (HasGuest)
            {
                RememberSpot();
            }
            Put();
        }
    }

    private static void Put()
    {
        if (HasGuest)
        {
            PutGuest();
            return;
        }
        Blink();
        _isPlaced = true;
        _stepping = Vector2.zero;
        if (_isVr && TryHead(out Vector3 head, out _))
        {
            TennisSteam.Zero zero = TennisSteam.ReadZero();
            if (!zero.IsSame(_zero))
            {
                _aside = 0f; // Re-centred, so SteamVR's ahead is yours again.
            }
            _zero = zero;
            _zeroChangedAt = 0;
            _way = StandSums.Turn(StandSums.Yaw(_isLeft) - _aside);
            float height = StandSums.Height(_zero.IsKnown ? _zero.Y : float.NaN, head.y, _tableHeight);
            _place = StandSums.RigFor(StandSums.Spot(_isLeft), head, _way, height);
            Plugin.Verbose($"Table tennis: SteamVR's zero is {_zero.Y:0.00} m over the floor and your head {head.y:0.00} m "
                + $"over that, so you stand at {_place.y:0.00}.");
            Nail();
        }
        else if (!_isVr)
        {
            _place = StandSums.Spot(_isLeft);
        }
        MoveBody();
    }

    private static void Blink()
    {
        Jumps++;
        ViewFade.Dark(stay: false);
    }

    /// <summary>A small step with the stick, for somebody whose room is small. Once a frame, however often it is called.</summary>
    /// <param name="stick">x to your right, y to the friend.</param>
    public static void Walk(Vector2 stick, float seconds)
    {
        if (!IsHeld || !_isVr || _stepped == Time.frameCount || !TryHead(out Vector3 head, out _))
        {
            return;
        }
        _stepped = Time.frameCount;
        seconds = Math.Min(seconds, 0.1f);
        _stepping = StandSums.Ease(_stepping, IsLocked ? stick : Vector2.zero, seconds);
        if (_stepping != Vector2.zero)
        {
            Vector3 step = StandSums.Turn(StandSums.Yaw(_isLeft)) * new Vector3(_stepping.x * seconds, 0f, _stepping.y * seconds);
            _place += StandSums.Step(InShip(head), step, _isLeft);
        }
    }

    /// <summary>Puts the rig on its place in the ship. After SubmersedVR has moved it, and again just before drawing.</summary>
    public static void Nail()
    {
        if (!IsHeld || !_isVr || !_rig || !_shipRoot)
        {
            return;
        }
        Quaternion ship = _shipRoot.rotation, way = ship * _way;
        _rig.SetPositionAndRotation(_shipRoot.position + ship * _place, way);
        if (_uiRig)
        {
            _uiRig.rotation = way;
        }
    }

    /// <summary>From SteamVR's axes to the table's. False without VR, or without a table.</summary>
    internal static bool TryToTable(out ToTable way)
    {
        Transform table = HasGuest ? _plan.Root : TennisPlace.TableRoot;
        bool isThere = IsHeld && _isVr && table;
        way = isThere ? new ToTable(_place, _way, table.localPosition, table.localRotation) : default;
        return isThere;
    }

    /// <summary>Your eyes and the way you look, in the table's axes. False without VR, or while something else has the view.</summary>
    internal static bool TryEyes(out Vector3 place, out Quaternion way)
    {
        bool isThere = TryHead(out Vector3 head, out Quaternion turn) & TryToTable(out ToTable table);
        place = isThere ? table.Point(head) : default;
        way = isThere ? table.Turn(turn) : default;
        return isThere;
    }

    private static Vector3 InShip(Vector3 inRig) => _place + _way * inRig;

    /// <summary>Your head in the ship. The spot itself without VR, and the last place when something else has the view.</summary>
    private static Vector3 Head()
    {
        if (!_isVr)
        {
            return _place;
        }
        if (TryHead(out Vector3 inRig, out _))
        {
            _head = InShip(inRig);
        }
        return _head;
    }

    /// <summary>Your head in the axes of the rig, which are SteamVR's.</summary>
    private static bool TryHead(out Vector3 place, out Quaternion way)
    {
        Camera camera = MainCamera.camera;
        bool isThere = camera && _rig && camera.transform.parent == _rig;
        place = isThere ? camera.transform.localPosition : default;
        way = isThere ? camera.transform.localRotation : new Quaternion(0f, 0f, 0f, 1f);
        return isThere;
    }

    /// <summary>
    /// After a re-centre SteamVR measures from another place and another height. Left alone, you would hang in the air or
    /// stand beside the table, so you are put at your place again.
    /// </summary>
    private static void WatchZero()
    {
        if (!_isVr || !_zero.IsKnown || _recentres >= MostRecentres)
        {
            return;
        }
        if (TennisSteam.ReadZero().IsSame(_zero))
        {
            _zeroChangedAt = 0;
            if (HasGuest)
            {
                RememberSpot();
            }
        }
        else if (_zeroChangedAt == 0)
        {
            _zeroChangedAt = Time.frameCount;
        }
        else if (Time.frameCount - _zeroChangedAt >= SteadyFrames)
        {
            _recentres++;
            Put();
        }
    }

    // ---------- The walking copy, and what friends see ----------

    /// <summary>Your character under your head, facing the friend. Nitrox moves the body to its walking copy.</summary>
    private static void MoveBody()
    {
        if (HasGuest)
        {
            MoveGuestsBody();
            return;
        }
        MainCameraControl.main.rotationX = StandSums.Yaw(_isLeft);
        if (_standIn)
        {
            Vector3 head = Head();
            _standIn.localPosition = StandSums.OnFloor(head.x, head.z, _isLeft);
        }
    }

    /// <summary>For LeanSync: the place to send instead of the walking copy's, in the ship's axes.</summary>
    public static bool TryPlaceAboard(out Vector3 place)
    {
        place = default;
        if (!IsHeld)
        {
            return false;
        }
        try
        {
            place = HasGuest ? GuestAboard() : StandSums.ToSend(Head(), _isLeft);
            return true;
        }
        catch (Exception e)
        {
            Failed(e);
            return false;
        }
    }
}
