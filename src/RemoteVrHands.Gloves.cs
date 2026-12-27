using HundoBuddy.Halls;
using UnityEngine;

namespace HundoBuddy;

// A friend's hands in the gloves of the games in the hall. Those are models of their own, see HallGlove. The hands of the
// body are only hidden under them.
internal sealed partial class RemoteVrHands
{
    private readonly HandUnderGlove[] _under = new HandUnderGlove[2]; // Left and right, made when it is needed.

    /// <summary>For the ring around the gloves: the colour that this player has picked in Nitrox.</summary>
    public Color RingColour => HallGlove.RingOf(_remote);

    /// <summary>Where a wrist is drawn, in the world. False when that hand follows no controller or holds the PDA.</summary>
    /// <param name="way">Forward is where the fingers point, up is where the palm looks.</param>
    public bool TryWrist(bool isLeft, out Vector3 wrist, out Quaternion way)
    {
        wrist = Vector3.zero;
        way = Quaternion.identity;
        if (!_active || (isLeft && HasPdaOpen))
        {
            return false;
        }
        Arm arm = isLeft ? _left : _right;
        Transform hand = arm.Chain.nodes[2].transform;
        if (!arm.Driving || !hand || !TryAxes(arm, isLeft)) // Before it is hidden: then all its fingers are in one place.
        {
            return false;
        }
        HandAxes axes = _axes[isLeft ? 0 : 1];
        wrist = hand.position;
        way = hand.rotation * Quaternion.LookRotation(axes.Fingers, axes.Palm);
        return true;
    }

    /// <summary>A glove is drawn in place of this hand. Say it in every picture. When nobody does any more, the hand is back.</summary>
    public void WearGlove(bool isLeft)
    {
        Arm arm = isLeft ? _left : _right;
        ref HandUnderGlove under = ref _under[isLeft ? 0 : 1];
        if (!under)
        {
            under = arm.Chain.nodes[2].transform.gameObject.AddComponent<HandUnderGlove>();
        }
        TryAxes(arm, isLeft); // Which way its fingers point can't be seen any more once it is hidden.
        under.Wear();
    }
}

/// <summary>
/// Sits on the hand of a friend's body while a glove is drawn there. The hand is shrunk to nothing, as your own two are.
/// It gets its size back by itself, whatever happened to the game that wanted the glove.
/// </summary>
internal sealed class HandUnderGlove : MonoBehaviour
{
    private const int LastsFor = 2; // Frames.

    private Vector3 _size;
    private int _wornIn;

    private void Awake() => _size = transform.localScale;

    public void Wear()
    {
        _wornIn = Time.frameCount;
        enabled = true;
        transform.localScale = Vector3.zero;
    }

    private void LateUpdate()
    {
        if (Time.frameCount - _wornIn > LastsFor)
        {
            enabled = false;
        }
    }

    private void OnDisable() => transform.localScale = _size;
}
