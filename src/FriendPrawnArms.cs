using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The arms of a Prawn Suit a friend drives.
///
/// Nitrox sends where they point 30 times a second and sets them to that at once, so they moved in small jerks. That was
/// hard to see while both arms only followed his head up and down, but not when each follows a hand. They glide now.
/// </summary>
internal static class FriendPrawnArms
{
    private sealed class Shown
    {
        public Exosuit Suit;
        public Vector3 Left, Right; // Where the two points were drawn last, in the suit's own places.
        public int Frame;
    }

    private const float Speed = 18f; // Per second: about two messages behind.

    private static readonly HookGuard Guard = new("the arms of a friend's Prawn Suit");
    private static readonly List<Shown> Suits = new();

    public static void Register() =>
        Hooks.Add(Hooks.Client, "NitroxClient.MonoBehaviours.Vehicles.ExosuitMovementReplicator", "LateUpdate", typeof(FriendPrawnArms),
            postfix: nameof(LateUpdate_Postfix));

    // Postfix on ExosuitMovementReplicator.LateUpdate(), which has just put both points where the last message said.
    public static void LateUpdate_Postfix(Exosuit ___exosuit)
    {
        if (!Guard.On || !___exosuit)
        {
            return;
        }
        try
        {
            Transform left = ___exosuit.aimTargetLeft, right = ___exosuit.aimTargetRight;
            Shown shown = Find(___exosuit);
            if (Time.frameCount - shown.Frame > 1)
            {
                shown.Left = left.localPosition; // Someone has just got in, or it was out of sight.
                shown.Right = right.localPosition;
            }
            float share = Share(Time.deltaTime);
            shown.Frame = Time.frameCount;
            left.localPosition = shown.Left = Vector3.Lerp(shown.Left, left.localPosition, share);
            right.localPosition = shown.Right = Vector3.Lerp(shown.Right, right.localPosition, share);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static Shown Find(Exosuit suit)
    {
        for (int i = Suits.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(Suits[i].Suit, suit))
            {
                return Suits[i];
            }
            if (!Suits[i].Suit)
            {
                Suits.RemoveAt(i); // Wrecked, or too far away to exist.
            }
        }
        var shown = new Shown { Suit = suit, Frame = -100 };
        Suits.Add(shown);
        return shown;
    }

    /// <summary>How much of the way to the newest message an arm goes in one frame.</summary>
    internal static float Share(float seconds) => 1f - (float)Math.Exp(-Speed * seconds);

    public static void Reset() => Suits.Clear();
}
