namespace HundoBuddy;

/// <summary>
/// Tells a press on a table game from a hand that closes around one of its pieces.
///
/// A fist pulls its trigger as well, often a moment before the grip, and the laser of the right hand may rest on a square or on
/// "New game" just then. So the trigger of a hand that took something is no press. Where a hand could take a piece, the press
/// waits for the grip, as at the helm's wheel (see SeatPress), and is dropped when the hand closes.
/// </summary>
internal sealed class FistPress
{
    /// <summary>What one hand does in this frame.</summary>
    internal readonly struct Hand
    {
        /// <summary>Its trigger went down just now.</summary>
        public readonly bool Pulls;
        /// <summary>It closed around something and holds it.</summary>
        public readonly bool Has;
        /// <summary>It is where it could take a piece.</summary>
        public readonly bool Reaches;

        public Hand(bool pulls, bool has, bool reaches)
        {
            Pulls = pulls;
            Has = has;
            Reaches = reaches;
        }
    }

    private const float Forgets = 0.25f; // Seconds. Nobody pointed at anything when its time came.

    private int _late = -1, _lateOn; // The hand whose press waits, and what it was on.
    private float _lateAt;

    /// <summary>Ask every frame while a square or a button is pointed at.</summary>
    /// <param name="other">The A button or the mouse, which never belong to a fist.</param>
    /// <param name="on">A number for what is pointed at. A press that waited counts only there.</param>
    public bool Comes(bool other, Hand left, Hand right, int on, float now)
    {
        for (int i = 0; i < 2 && !other; i++)
        {
            Hand hand = i == 0 ? left : right;
            if (!hand.Pulls || hand.Has)
            {
                continue;
            }
            other = !hand.Reaches;
            _late = i;
            _lateOn = on;
            _lateAt = now + ShipHands.GripFollows;
        }
        if (other)
        {
            _late = -1;
            return true;
        }
        if (_late < 0)
        {
            return false;
        }
        bool isFist = (_late == 0 ? left : right).Has;
        if (now < _lateAt && !isFist && on == _lateOn)
        {
            return false;
        }
        _late = -1;
        return !isFist && on == _lateOn && now <= _lateAt + Forgets;
    }

    public void Lost() => _late = -1;
}
