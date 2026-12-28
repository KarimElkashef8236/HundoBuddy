using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What it means when a hand's trigger goes down at the helm.</summary>
internal enum TriggerUse
{
    Press,
    /// <summary>The open hand is at the wheel. When its grip closes in a moment, the trigger was part of that.</summary>
    Wait,
    /// <summary>The hand is just closing around the wheel, index finger and all.</summary>
    Grab,
}

/// <summary>
/// One hand's grip button at the helm, and whether it belongs to the wheel.
///
/// The same buttons make the ship rise and dive. A grip that takes hold of the wheel belongs to the wheel from the
/// moment it closes until shortly after it opens, also when the wheel slipped out of the hand in between. Otherwise
/// letting go would end in a jump up or down. A grip that closes anywhere else is the button it always was.
/// </summary>
internal sealed class WheelGrip
{
    /// <summary>Seconds a grip still belongs to the wheel after it opened.</summary>
    public const float AfterOpening = 0.2f;

    private const float FistTime = 0.5f; // Seconds in which the index finger follows the others.

    private bool _wasClosed = true; // Until it was seen open. A grip that was closed before you sat down takes nothing.
    private bool _open, _reaching;
    private bool _spent = true; // This closing of the hand has taken something, or came too early for anything.
    private float _openedAt, _tookAt, _closedAt;

    /// <summary>The hand has the wheel.</summary>
    public bool Holding { get; private set; }

    /// <summary>The button isn't "up" or "down" right now.</summary>
    public bool Claimed { get; private set; }

    /// <summary>Once per frame. True when the hand takes hold.</summary>
    /// <param name="near">Whether a hand that closes here gets the wheel.</param>
    /// <param name="keep">Whether a hand that has it can keep it.</param>
    /// <param name="early">
    /// Seconds. A hand that closed on nothing still takes what it comes to within that time. Nobody closes a hand at the
    /// very moment it arrives. At the helm it is 0: there, a fist that comes to the wheel is a button.
    /// </param>
    public bool Step(bool closed, bool near, bool keep, float now, float early = 0f)
    {
        bool pressed = closed && !_wasClosed;
        _wasClosed = closed;
        _reaching = near && !closed;
        if (pressed)
        {
            _closedAt = now;
            _spent = near;
            Claimed = Holding = near;
            _tookAt = now;
            _open = false;
            return near;
        }
        _spent |= closed && now - _closedAt > early;
        if (closed && near && !_spent)
        {
            _spent = Claimed = Holding = true;
            _tookAt = now;
            _open = false;
            return true;
        }
        Holding &= closed && keep;
        if (!closed && Claimed)
        {
            if (!_open)
            {
                _open = true;
                _openedAt = now;
            }
            Claimed = now - _openedAt < AfterOpening;
        }
        return false;
    }

    /// <summary>What this hand's trigger means when it goes down now.</summary>
    public TriggerUse Trigger(float now) =>
        Holding && now - _tookAt < FistTime ? TriggerUse.Grab : _reaching ? TriggerUse.Wait : TriggerUse.Press;

    /// <summary>What the grips and other up and down buttons still ask for: 1 up, -1 down.</summary>
    public static float Buttons(bool leftUp, bool leftDown, bool leftClaimed, bool rightUp, bool rightDown, bool rightClaimed)
    {
        bool up = (leftUp && !leftClaimed) || (rightUp && !rightClaimed);
        bool down = (leftDown && !leftClaimed) || (rightDown && !rightClaimed);
        return (up ? 1f : 0f) - (down ? 1f : 0f);
    }
}

/// <summary>
/// The wheel between your hands: how far it is turned, and how far it is pulled.
///
/// Each hand adds what it moved since it took hold, so nothing jumps when a hand joins or lets go, wherever on the rim
/// it is. With two hands the wheel follows the middle of both. The hands may go past the end of the travel; the wheel
/// waits there and moves again when they come back.
/// </summary>
internal sealed class WheelTurn
{
    [Flags]
    public enum Feel
    {
        Nothing = 0,
        Tick = 1,
        /// <summary>Straight ahead again.</summary>
        Middle = 2,
        /// <summary>The end of the travel.</summary>
        Stop = 4,
        /// <summary>The ship starts to rise or dive.</summary>
        Lift = 8,
    }

    private const float TickEvery = 5f;
    private const float OffTheStop = 3f;     // Come back this far before the stop is felt again.
    private const float LiftSpeed = 4f;      // Per second, so a hand that joins or leaves doesn't jerk the ship.
    private const float SettleTime = 3f;     // Seconds in which a slowly sinking arm counts as the new "still".
    private const float SettleWithin = 15f;  // Only near straight ahead: a turned wheel takes a single hand along.

    private sealed class Hold
    {
        public bool On;
        public float Angle;    // Of the hand, when last clear.
        public bool Clear;
        public float Turned;   // What this hand says the wheel's turn is. Not limited.
        public float Reach, StillReach;
    }

    private readonly Hold[] _holds = { new(), new() };
    private float _lastTick;
    private bool _atStop, _lifting;

    public int Hands { get; private set; }

    /// <summary>Degrees, to the right. Never past the ends of the travel.</summary>
    public float Turned { get; private set; }

    /// <summary>-1 (dive) to 1 (rise).</summary>
    public float Lift { get; private set; }

    private float Pulled { get; set; }

    /// <summary>A hand takes hold.</summary>
    /// <param name="hand">0 left, 1 right.</param>
    /// <param name="shown">How far the wheel is turned now. Only used for the first hand.</param>
    public void Take(int hand, RimPlace place, float shown)
    {
        if (Hands == 0)
        {
            Turned = Mathf.Clamp(shown, -HelmWheelShape.FullTurn, HelmWheelShape.FullTurn);
            Pulled = Lift = 0f;
            _lastTick = Mathf.Round(Turned / TickEvery) * TickEvery;
            _atStop = Math.Abs(Turned) >= HelmWheelShape.FullTurn;
            _lifting = false;
        }
        _holds[hand].On = true;
        StartFrom(hand, place);
    }

    /// <summary>
    /// A holding hand is somewhere else without having moved, because the player's view was moved. The wheel stays as
    /// it is, and where the hand is now is the new "neither pulled nor pushed".
    /// </summary>
    public void CarryOn(int hand, RimPlace place)
    {
        if (_holds[hand].On)
        {
            Pulled = 0f;
            StartFrom(hand, place);
        }
    }

    private void StartFrom(int hand, RimPlace place)
    {
        Hold hold = _holds[hand];
        hold.Reach = place.Reach;
        hold.Clear = HelmWheelShape.HasAngle(place);
        hold.Angle = HelmWheelShape.Angle(place.Across, place.Up);
        Rebase();
    }

    public void LetGo(int hand)
    {
        _holds[hand].On = false;
        Rebase();
    }

    /// <summary>From here on, every holding hand adds to where the wheel is now.</summary>
    private void Rebase()
    {
        Hands = 0;
        foreach (Hold hold in _holds)
        {
            if (hold.On)
            {
                Hands++;
                hold.Turned = Turned;
                hold.StillReach = hold.Reach - Pulled;
            }
        }
    }

    /// <summary>Where a holding hand is now. Call for each of them, then Step.</summary>
    public void Move(int hand, RimPlace place)
    {
        Hold hold = _holds[hand];
        if (!hold.On)
        {
            return;
        }
        hold.Reach = place.Reach;
        bool clear = HelmWheelShape.HasAngle(place);
        if (clear)
        {
            float angle = HelmWheelShape.Angle(place.Across, place.Up);
            if (hold.Clear) // After crossing the middle, carry on from where the hand comes out.
            {
                hold.Turned += Mathf.DeltaAngle(hold.Angle, angle);
            }
            hold.Angle = angle;
        }
        hold.Clear = clear;
    }

    /// <summary>Works out the wheel from the hands, and what they should feel.</summary>
    /// <param name="pull">Whether pulling and pushing does anything.</param>
    public Feel Step(bool pull, float deltaTime)
    {
        if (Hands == 0)
        {
            return Feel.Nothing;
        }
        float turned = 0f, pulled = 0f;
        foreach (Hold hold in _holds)
        {
            if (hold.On)
            {
                turned += hold.Turned / Hands;
                pulled += (hold.Reach - hold.StillReach) / Hands;
            }
        }
        Turned = Mathf.Clamp(turned, -HelmWheelShape.FullTurn, HelmWheelShape.FullTurn);
        Pulled = pulled;

        float wanted = pull ? HelmWheelShape.Lift(pulled, HelmWheelShape.Still(Hands, Turned)) : 0f;
        if (wanted == 0f && Math.Abs(Turned) < SettleWithin)
        {
            float share = 1f - (float)Math.Exp(-deltaTime / SettleTime);
            foreach (Hold hold in _holds)
            {
                hold.StillReach += (hold.Reach - hold.StillReach) * share;
            }
        }
        Lift = Mathf.MoveTowards(Lift, wanted, LiftSpeed * deltaTime);
        return Feelings(wanted);
    }

    private Feel Feelings(float wanted)
    {
        Feel feel = Feel.Nothing;
        float size = Math.Abs(Turned);
        if (size >= HelmWheelShape.FullTurn)
        {
            feel |= _atStop ? Feel.Nothing : Feel.Stop;
            _atStop = true;
            _lastTick = Math.Sign(Turned) * HelmWheelShape.FullTurn;
        }
        else
        {
            _atStop &= size > HelmWheelShape.FullTurn - OffTheStop;
            if (Math.Abs(Turned - _lastTick) >= TickEvery)
            {
                _lastTick = Mathf.Round(Turned / TickEvery) * TickEvery;
                feel |= _lastTick == 0f ? Feel.Middle : Feel.Tick;
            }
        }
        if (wanted == 0f)
        {
            _lifting = false;
        }
        else if (!_lifting && Math.Abs(wanted) > 0.1f)
        {
            _lifting = true;
            feel |= Feel.Lift;
        }
        return feel;
    }
}

/// <summary>
/// Decides when an empty hand slaps the horn, in the middle of the wheel: it comes in from the front, fast enough to be
/// meant, and has to come back out before it counts again.
/// </summary>
internal sealed class HornSlap
{
    private const float Hit = 0.22f;      // Metres short of the rim. The horn's face is 7 cm before it, a palm is thick, and an arm is short.
    private const float Out = 0.3f;
    private const float Width = 0.12f;    // From the middle of the wheel.
    private const float MinSpeed = 0.4f;  // Metres per second.
    private const float MaxSpeed = 15f;   // The hand was moved, not swung.
    private const float SpeedTime = 0.03f;

    private bool _armed, _following;
    private float _reach, _speed;

    /// <summary>Once per frame. True when the horn should sound.</summary>
    /// <param name="free">Whether this hand is there and holds nothing.</param>
    public bool Step(RimPlace place, bool free, float deltaTime)
    {
        if (!free || deltaTime <= 0f)
        {
            _armed = _following = false;
            return false;
        }
        if (!_following)
        {
            _following = true;
            _speed = 0f;
        }
        else
        {
            float speed = (_reach - place.Reach) / deltaTime;
            if (Math.Abs(speed) > MaxSpeed)
            {
                _armed = false;
                speed = 0f;
            }
            _speed += (speed - _speed) * (1f - (float)Math.Exp(-deltaTime / SpeedTime));
        }
        _reach = place.Reach;
        if (place.Reach > Out)
        {
            _armed = true;
            return false;
        }
        if (place.Reach > Hit || !_armed)
        {
            return false;
        }
        _armed = false; // Also when it went in beside the horn, so sliding over to it doesn't count.
        return _speed >= MinSpeed && HelmWheelShape.FromMiddle(place) <= Width;
    }
}
