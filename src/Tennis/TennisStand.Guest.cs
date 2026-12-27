using System;
using HundoBuddy.Halls;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The same place for a guest of the hall, which is the pool. It brings a plan of where one may stand, and there you go
/// round the whole table, look any way and bend down. Whatever is taken from the game, and how it is given back, is the
/// same as for the tennis. While there is no guest, nothing in here is asked.
/// </summary>
internal static partial class TennisStand
{
    private static IStandPlan _plan;
    private static IHallGuest _guest;
    private static Vector2 _spot;               // Over which place in the ship the head was last put, or was a moment ago.
    private static float _yaw;                  // Where your room's ahead points in the ship, in degrees.
    private static float _guestHeight;          // The setting. The tennis table has one of its own.
    private static float _footing;              // How high the rig is for your real height, before any setting.
    private static float _eyesAt = float.NaN;   // "Low": how high your eyes were put in the ship. NaN: as high as they are.
    private static float _raised;               // By "Lean", while it isn't "Low".

    internal static bool HasGuest => _plan != null;

    /// <summary>Who has the hall instead of the tennis. Null while nobody does.</summary>
    internal static IHallGuest Guest => _guest;

    /// <summary>False, and nothing has changed, when that isn't possible now or somebody plays already.</summary>
    internal static bool Take(SubRoot ship, IStandPlan plan, IHallGuest guest) =>
        !IsHeld && plan != null && plan.Root && guest != null && Take(ship, Side.None, false, plan, guest);

    private static void Arrive()
    {
        _spot = _plan.Spot;
        _yaw = _plan.Yaw;
        _guestHeight = HallSums.Clamp(_guestHeight, _plan.LowestHeight, _plan.HighestHeight);
        _eyesAt = float.NaN;
        _raised = 0f;
        Put();
    }

    /// <summary>The setting for the guest's table, in metres. Raises it by lowering you, in a blink.</summary>
    internal static void SetGuestHeight(float metres)
    {
        float height = HasGuest ? HallSums.Clamp(metres, _plan.LowestHeight, _plan.HighestHeight) : metres;
        if (height == _guestHeight || float.IsNaN(height))
        {
            return;
        }
        float change = height - _guestHeight;
        _guestHeight = height;
        if (IsHeld && HasGuest && _isVr)
        {
            _eyesAt -= change;
            Raise(-change);
        }
    }

    // As Put does it for the tennis: measured anew, for the first time or after SteamVR was re-centred.
    private static void PutGuest()
    {
        Blink();
        _isPlaced = true;
        _stepping = Vector2.zero;
        if (_isVr && TryHead(out Vector3 head, out Quaternion looks))
        {
            TennisSteam.Zero zero = TennisSteam.ReadZero();
            if (!zero.IsSame(_zero))
            {
                _aside = 0f;
            }
            _zero = zero;
            _zeroChangedAt = 0;
            _footing = StandSums.Height(_zero.IsKnown ? _zero.Y : float.NaN, head.y, 0f);
            HallSums.Put(_spot, _yaw, _aside, false, head, looks, 0f, out _place, out _way, out _yaw);
            _place.y = float.IsNaN(_eyesAt) ? _footing - _guestHeight + _raised : _eyesAt - (_way * head).y;
            Nail();
        }
        else if (!_isVr)
        {
            _place = HallSums.Over(_spot);
        }
        MoveBody();
    }

    /// <summary>For the next time that everything has to be measured anew.</summary>
    private static void RememberSpot() => _spot = HallSums.Ground(_head);

    /// <summary>Your head over a spot, looking that way, in one blink. Nothing happens while something else has the view.</summary>
    internal static void MoveTo(Vector2 spot, float yaw, bool byHead)
    {
        if (!IsHeld || !HasGuest || float.IsNaN(spot.x + spot.y + yaw))
        {
            return;
        }
        if (!_isVr)
        {
            Blink();
            _spot = spot;
            _yaw = HallSums.Round(yaw);
            _place = HallSums.Over(spot);
            MoveBody();
        }
        else if (TryHead(out Vector3 head, out Quaternion looks))
        {
            Blink();
            _spot = spot;
            _stepping = Vector2.zero;
            HallSums.Put(spot, yaw, _aside, byHead, head, looks, _place.y, out _place, out _way, out _yaw);
            Nail();
            MoveBody();
        }
    }

    /// <summary>Round your head, in a blink. It stays where it is.</summary>
    internal static void TurnBy(float degrees) => MoveTo(HallSums.Ground(Head()), _yaw + degrees, byHead: false);

    /// <summary>Your eyes so high in the ship, in a blink, whatever their real height is. NaN: that one again.</summary>
    internal static void SetEyes(float height)
    {
        if (!IsHeld || !HasGuest || !_isVr || !TryHead(out Vector3 head, out _))
        {
            return;
        }
        float rig = float.IsNaN(height) ? _footing - _guestHeight : height - (_way * head).y;
        _eyesAt = height;
        _raised = 0f;
        Raise(rig - _place.y);
    }

    /// <summary>A little higher or lower than now, in a blink.</summary>
    internal static void Lean(float metres)
    {
        if (!IsHeld || !HasGuest || !_isVr || !TryHead(out Vector3 head, out _))
        {
            return;
        }
        float step = HallSums.Lean(InShip(head).y - _plan.Root.localPosition.y, metres);
        if (float.IsNaN(_eyesAt))
        {
            _raised += step;
        }
        _eyesAt += step;
        Raise(step);
    }

    private static void Raise(float metres)
    {
        if (metres == 0f)
        {
            return;
        }
        Blink();
        _place.y += metres;
        Nail();
    }

    /// <summary>
    /// The room was larger than the ship's own, and now the ship is shown again. Whoever stood too far out would have his
    /// head in a wall, so he is put at the nearest free place.
    /// </summary>
    internal static void ComeHome()
    {
        if (!IsHeld || !HasGuest)
        {
            return;
        }
        Vector2 head = HallSums.Ground(Head()), home = HallArea.Home.Nearest(head);
        if (home != head)
        {
            Blink();
            _place += HallSums.Over(home - head);
            Nail();
            MoveBody();
        }
    }

    /// <summary>A step of the stick, by the way you look. Once a frame, however often it is called.</summary>
    /// <param name="stick">x to your right, y ahead.</param>
    internal static void WalkRound(Vector2 stick, float seconds)
    {
        if (!IsHeld || !HasGuest || !_isVr || _stepped == Time.frameCount || !TryHead(out Vector3 head, out Quaternion looks))
        {
            return;
        }
        _stepped = Time.frameCount;
        seconds = Math.Min(seconds, 0.1f);
        _stepping = StandSums.Ease(_stepping, IsLocked ? stick : Vector2.zero, seconds);
        if (_stepping != Vector2.zero)
        {
            Vector3 step = StandSums.Turn(StandSums.Heading(_way * looks)) * new Vector3(_stepping.x * seconds, 0f, _stepping.y * seconds);
            _place += HallSums.Over(_plan.Step(HallSums.Ground(InShip(head)), HallSums.Ground(step)));
            Nail(); // The rig stands already in this picture, and the hands are read right after this.
        }
    }

    /// <summary>Your eyes over the real floor. NaN when SteamVR doesn't know the floor, or says nonsense about it.</summary>
    internal static float EyesOverFloor
    {
        get
        {
            TennisSteam.Zero zero = TennisSteam.ReadZero();
            float eyes = zero.IsKnown && TryHead(out Vector3 head, out _) ? zero.Y + head.y : float.NaN;
            return eyes >= StandSums.LowestEyes && eyes <= StandSums.HighestEyes ? eyes : float.NaN;
        }
    }

    // ---------- The walking copy, and what friends see ----------

    /// <summary>Which way your body looks in the ship: the way of your head, because round a table there is no other one.</summary>
    private static float Facing() => _isVr && TryHead(out _, out Quaternion looks) ? HallSums.Round(StandSums.Heading(_way * looks)) : _yaw;

    private static void MoveGuestsBody()
    {
        MainCameraControl.main.rotationX = Facing();
        Vector3 head = Head();
        if (_standIn)
        {
            _standIn.localPosition = _plan.OnFloor(HallSums.Ground(head));
        }
    }

    private static Vector3 GuestAboard() => _plan.ToSend(Head(), Facing());
}
