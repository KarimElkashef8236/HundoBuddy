using System;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A finer wheel on the lower dive hatch of one ship, in the place of the game's own coarse one, and as large and as thick.
///
/// It hangs on the bone that carried the old wheel, so it turns with your hands (HatchWheel) and swings up with the lid
/// like the old one. The old wheel is part of one skin with the lid, and the game doesn't let us change that skin. So for
/// this skin alone, the bone is swapped for one that shrinks to a point everything that hangs on it. Swapping back undoes it.
/// </summary>
internal sealed class HatchLook
{
    private const string Skin = "Inner_hatch";

    // A corner of the hinge hangs on the wheel's bone as well, by a thirtieth. So what is shrunk goes to exactly that corner,
    // and it stays where it was. In the axes of the lid.
    private static readonly Vector3 Corner = new(0.0395f, 0.5559f, 0.0355f);

    private readonly SkinnedMeshRenderer _skin;
    private readonly Transform[] _bones;
    private readonly GameObject _nowhere;
    private readonly ModelThing _thing;

    public HatchLook(SubRoot ship)
    {
        CinematicModeTrigger trigger = HatchSpot.Find(ship);
        Transform bone = trigger ? HatchSpot.FindBone(trigger) : null;
        int at = -1;
        if (bone)
        {
            foreach (SkinnedMeshRenderer skin in trigger.cinematicController.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.name == Skin)
                {
                    _skin = skin;
                    _bones = skin.bones;
                    at = Array.IndexOf(_bones, bone);
                }
            }
        }
        if (at < 0)
        {
            Plugin.LogOnce("hatch-look", "The wheel of the Cyclops's dive hatch looks different in this version of the game, so it keeps its own look.");
            _skin = null;
            return;
        }
        _thing = ModelStock.Make(ShipOutfit.Model, bone, "WheelHub").LitByPlace();
        _thing.Root.name = "HundoBuddyHatchWheel";
        for (int i = 0; i < 4; i++) // They hang on the hub, and go with it.
        {
            ModelStock.Make(ShipOutfit.Model, _thing.Root, "WheelQuarter").LitByPlace().Root.localRotation = Quaternion.Euler(0f, 90f * i, 0f);
        }
        _nowhere = new GameObject("HundoBuddyNoWheel");
        _nowhere.transform.SetParent(bone.parent, false);
        _nowhere.transform.localPosition = Corner;
        _nowhere.transform.localScale = Vector3.zero;
        var bones = (Transform[])_bones.Clone();
        bones[at] = _nowhere.transform;
        _skin.bones = bones;
    }

    /// <summary>The game's own wheel is back.</summary>
    public void Remove()
    {
        if (_skin)
        {
            _skin.bones = _bones;
        }
        _thing?.Remove();
        if (_nowhere)
        {
            UnityEngine.Object.Destroy(_nowhere);
        }
    }
}
