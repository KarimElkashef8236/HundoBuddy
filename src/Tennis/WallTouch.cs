using System;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy.Tennis;

/// <summary>
/// The bats and the cues on the wall, for the laser: point at one, pull the trigger, and it is in your hand, the same as
/// when you close your hand on it (see TennisPlace). They hang high, so not everybody gets there from a chair.
///
/// Each has a box around it that nobody bumps into. It hangs from the thing itself, so what is taken can't be clicked.
/// Only in a headset: without real hands there is no game to play.
/// </summary>
internal sealed class WallTouch : MonoBehaviour, IHandTarget
{
    // Metres. From the middle of a bat's handle, and from a cue's tip. The two cues hang 9 cm apart.
    internal static readonly Vector3 BatMiddle = new(0f, 0.07f, 0f), BatSize = new(0.17f, 0.3f, 0.09f);
    internal static readonly Vector3 CueMiddle = new(0f, 0f, (FoldedTable.CueFrom + FoldedTable.CueTo) * 0.5f);
    internal static readonly Vector3 CueSize = new(0.08f, 0.08f, FoldedTable.CueTo - FoldedTable.CueFrom);

    private static readonly HookGuard Guard = new("the laser on the bats and cues");

    private bool _isCue;
    private int _which;

    /// <summary>Puts the boxes around everything that hangs on this wall.</summary>
    public static void Dress(FoldedTable wall)
    {
        if (!Hooks.SubmersedVr || !XRSettings.enabled)
        {
            return;
        }
        for (int i = 0; i < 2; i++)
        {
            Put(wall.Hanging(false, i), false, i, BatMiddle, BatSize);
            Put(wall.Hanging(true, i), true, i, CueMiddle, CueSize);
        }
    }

    private static void Put(Transform thing, bool isCue, int which, Vector3 middle, Vector3 size)
    {
        if (!thing)
        {
            return;
        }
        var box = new GameObject("HundoBuddyWallTouch") { layer = LayerID.Useable };
        box.transform.SetParent(thing, false);
        BoxCollider touch = box.AddComponent<BoxCollider>();
        touch.isTrigger = true;
        touch.center = middle;
        touch.size = size;
        WallTouch mine = box.AddComponent<WallTouch>();
        mine._isCue = isCue;
        mine._which = which;
    }

    public void OnHandHover(GUIHand hand)
    {
        if (!Guard.On || !hand.IsFreeToInteract() || !TennisPlace.MayTake(_isCue))
        {
            return;
        }
        HandReticle.main.SetIcon(HandReticle.IconType.Hand);
        HandReticle.main.SetTextRaw(HandReticle.TextType.Hand, _isCue ? "Pool" : "Table tennis");
        HandReticle.main.SetText(HandReticle.TextType.HandSubscript, "Play", false, GameInput.Button.LeftHand);
    }

    public void OnHandClick(GUIHand hand)
    {
        if (!Guard.On || !hand.IsFreeToInteract() || !TennisPlace.MayTake(_isCue))
        {
            return;
        }
        try
        {
            if (Inventory.main.GetHeld() != null)
            {
                GameMessages.Show("Put your tool away first. B does that.");
                RefusedPress.Buzz();
                return;
            }
            TennisPlace.TakeFromAfar(_isCue, _which);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
