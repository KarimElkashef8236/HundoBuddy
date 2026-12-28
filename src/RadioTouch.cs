using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What presses the radio while you play. Your hands belong to the game then: the ship's own fingers aren't followed, and
/// both lasers are off. So it is the same point that presses the panel of the game: the finger of the free hand, or the end
/// of the bat or the cue while there is only one controller. Whether that means the radio, RadioPlaces decides.
/// </summary>
internal static class RadioTouch
{
    private static readonly RadioCalm Calm = new();

    /// <summary>A ball is in play, or somebody is about to strike one: the panel of the game is dimmed.</summary>
    public static bool IsInPlay => TennisStand.IsHeld && TennisPanel.Seen < 1f;

    /// <summary>Every frame while you are at a set.</summary>
    /// <param name="tip">In the world.</param>
    /// <returns>False while it mustn't press anything.</returns>
    public static bool TryTip(float now, out Vector3 tip, out Haptics.Hand hand)
    {
        tip = default;
        hand = default;
        Transform game = TennisStand.GameRoot;
        Camera camera = MainCamera.camera;
        if (!TennisStand.IsLocked || TennisStand.IsTurning || !game || !camera)
        {
            return false;
        }
        bool isLeft = TennisStand.HasGuest ? HallPanel.IsLeftPressing() : TennisHands.IsLeft == TennisHands.DoesBatPress;
        hand = isLeft ? Haptics.Hand.Left : Haptics.Hand.Right;
        tip = game.TransformPoint(TennisStand.HasGuest ? TennisStand.Guest.PressPoint : TennisHands.PressPoint);
        HallHands.Read((int)hand, out HallHands.Reading reading);
        Transform eyes = camera.transform;
        // Where it is in the game, and not in the world: the ship may be under way.
        bool isCalm = Calm.Step(now, game.InverseTransformPoint(tip), isThing: isLeft == TennisHands.IsLeft && HallWatcher.Kind == HallKind.None);
        return RadioPlaces.MayPress(reading.IsSeen, isCalm, IsInPlay, TennisPanel.IsReached, Vector3.Dot(eyes.forward, (tip - eyes.position).normalized));
    }
}
