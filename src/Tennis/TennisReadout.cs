using System;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// What the game hangs before your eyes all the time: how deep you are, the marks of beacons and vehicles, and the recipes
/// you pinned. All of it would lie over the board and the ball, so it is out of sight while you play. Messages stay.
/// </summary>
internal static class TennisReadout
{
    private static readonly CanvasGroup[] Groups = new CanvasGroup[2];
    private static readonly float[] Found = new float[2];

    private static uGUI_Pings _marks;
    private static AccessTools.FieldRef<uGUI_Pings, bool> _areMarksOn;
    private static bool _isResolved, _isHidden;

    /// <summary>Called every frame while you play, because the game may show something again.</summary>
    public static void Hide()
    {
        try
        {
            if (!_isHidden)
            {
                _isHidden = true;
                Find();
            }
            foreach (CanvasGroup group in Groups)
            {
                Darken(group);
            }
            Darken(_marks ? _marks.canvasGroup : null);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("tennis-readout", $"The depth and the marks of beacons can't be hidden at the tennis table. {e}");
        }
    }

    public static void Give()
    {
        if (!_isHidden)
        {
            return;
        }
        _isHidden = false;
        for (int i = 0; i < Groups.Length; i++)
        {
            if (Groups[i])
            {
                Groups[i].alpha = Found[i];
            }
            Groups[i] = null;
        }
        if (_marks && _marks.canvasGroup)
        {
            // The game only writes this when it changes its mind, and it may have done so meanwhile.
            _marks.canvasGroup.alpha = _areMarksOn == null || _areMarksOn(_marks) ? 1f : 0f;
        }
        _marks = null;
    }

    private static void Find()
    {
        if (!_isResolved)
        {
            _isResolved = true;
            if (AccessTools.Field(typeof(uGUI_Pings), "visible")?.FieldType == typeof(bool))
            {
                _areMarksOn = AccessTools.FieldRefAccess<uGUI_Pings, bool>("visible");
            }
        }
        Remember(0, ScreenParts.Find<uGUI_DepthCompass>());
        Remember(1, ScreenParts.Find<uGUI_PinnedRecipes>());
        _marks = ScreenParts.Find<uGUI_Pings>();
    }

    private static void Remember(int place, Component thing)
    {
        if (!thing)
        {
            return;
        }
        CanvasGroup group = thing.TryGetComponent(out CanvasGroup there) ? there : thing.gameObject.AddComponent<CanvasGroup>();
        Found[place] = group.alpha;
        Groups[place] = group;
    }

    private static void Darken(CanvasGroup group)
    {
        if (group && group.alpha != 0f)
        {
            group.alpha = 0f;
        }
    }
}
