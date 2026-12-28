using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// One thing aboard that a closing grip can take hold of. ShipHands finds the nearest one, tells the hands apart and
/// lets go when it has to; a spot only knows its own thing.
///
/// All places are in the ship's axes, so a moving ship makes no difference. Hands are 0 for left and 1 for right.
/// </summary>
internal abstract class HandSpot
{
    private readonly Component _thing;

    /// <param name="thing">What the spot is about. The spot is forgotten when it is destroyed.</param>
    protected HandSpot(Component thing) => _thing = thing;

    public bool Gone => !_thing;

    /// <summary>Whether an open hand feels a tiny tick when it comes into reach.</summary>
    public virtual bool Ticks => true;

    /// <summary>A few words next to an open hand that is in reach, such as "Close your grip and pull". Null for none.</summary>
    /// <param name="key">Which hint it is. Each is shown a few times (see HandHint).</param>
    public virtual string Hint(int hand, out string key)
    {
        key = null;
        return null;
    }

    /// <summary>How far the palm is from it: 0 when it is right there, float.MaxValue when it is out of reach.</summary>
    public abstract float Distance(Vector3 palm);

    /// <summary>Whether this hand would get something here now. Only asked when the palm is in reach.</summary>
    public abstract bool Ready(int hand);

    /// <summary>Whether this hand may take it too, while the other one has it.</summary>
    public virtual bool Shared(int hand) => false;

    /// <summary>The grip closes on it. False when that is all there was to it, or when there was nothing to take.</summary>
    public abstract bool Take(int hand, Vector3 palm);

    /// <summary>Every frame while the hand has it. False when it is done, or can't be held any longer.</summary>
    /// <param name="pulled">
    /// How far your arm moved since it took hold, in the ship's axes. Walking and turning with the stick don't count.
    /// </param>
    public abstract bool Hold(int hand, Vector3 palm, Vector3 pulled);

    /// <summary>The hand lets go. Not called after Take or Hold returned false.</summary>
    /// <param name="opened">You opened your hand. False when a menu, a lost controller or the like took it away.</param>
    public abstract void LetGo(int hand, Vector3 palm, bool opened);

    /// <summary>Where you stand, in the ship's axes.</summary>
    protected static Vector3 Here(Transform ship) => ship.InverseTransformPoint(Player.main.transform.position);

    /// <summary>What you feel when something comes loose or clicks into place.</summary>
    protected static void Firm(int hand) => Haptics.Buzz((Haptics.Hand)hand, 0.06f, 120f, 1f);

    /// <summary>What you feel when the hand is empty and the thing just stays in your bag.</summary>
    protected static void Soft(int hand) => Haptics.Buzz((Haptics.Hand)hand, 0.02f, 150f, 0.3f);
}
