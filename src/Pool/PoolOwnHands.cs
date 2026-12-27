using System;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// The game's own two hands aren't drawn while I play, because gloves are drawn at the cue instead. They are shrunk to
/// nothing in the picture itself, after the game has put them somewhere, and get their size back as soon as nobody asks
/// for it any more: whatever happens, nobody is left without hands.
/// </summary>
internal sealed class PoolOwnHands : MonoBehaviour
{
    private const int LastsFor = 2; // Frames.

    private static readonly Transform[] Hands = new Transform[2];
    private static readonly Vector3[] Sizes = new Vector3[2];
    private static int _frame = -100;

    /// <summary>In every picture in which gloves are drawn. False when the real ones have to stay: the PDA hangs on one of them.</summary>
    public static bool TryHide()
    {
        PDA pda = Player.main ? Player.main.GetPDA() : null;
        if (pda && pda.isInUse)
        {
            Give();
            return false;
        }
        _frame = Time.frameCount;
        for (int i = 0; i < 2; i++)
        {
            Transform hand = HelmWheelHands.Wrist(i);
            if (!ReferenceEquals(hand, Hands[i]))
            {
                // A newly loaded game has new hands. The old ones get back what they had, if they are still there.
                GiveOne(i);
                if (!hand || hand.localScale == Vector3.zero)
                {
                    continue; // Somebody else has it, and gives it back himself.
                }
                Hands[i] = hand;
                Sizes[i] = hand.localScale;
            }
            if (hand)
            {
                hand.localScale = Vector3.zero;
            }
        }
        return true;
    }

    public static void Give()
    {
        GiveOne(0);
        GiveOne(1);
    }

    private static void GiveOne(int index)
    {
        if (Hands[index])
        {
            Hands[index].localScale = Sizes[index];
        }
        Hands[index] = null;
    }

    private void LateUpdate()
    {
        if (Time.frameCount - _frame > LastsFor && (Hands[0] || Hands[1]))
        {
            Give();
        }
    }

    // The table is gone, or the ship with it.
    private void OnDisable() => Give();
}
