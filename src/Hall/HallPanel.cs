using System;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>
/// The panel for a guest. It is TennisPanel, with the guest's words on its buttons and the guest's fingertip on them. The
/// numbers of a guest's buttons begin at 100.
/// </summary>
internal static class HallPanel
{
    /// <summary>Whose panel it is. The words may give null, which means: one of the tennis's buttons.</summary>
    public static void Build(Transform root, Func<PanelButton, string> words, Func<PanelButton, PanelButton, bool> isPair) =>
        TennisPanel.Build(root, words, isPair, IsLeftPressing);

    /// <summary>To a place at the table, in the axes of its root: beside you, leaning towards you.</summary>
    /// <param name="turn">Which way it looks, in degrees round the upright of the root.</param>
    public static void Place(Vector3 at, float turn) => TennisPanel.PlaceAt(at, turn);

    /// <summary>It is too far away to press it, or behind you: <see cref="Bring"/> would move it. False when there is none.</summary>
    public static bool IsFar(Vector3 eyes, float heading) => TennisPanel.IsFar(eyes, heading);

    /// <summary>To where your hand can reach it, if it is too far away.</summary>
    /// <param name="aside">Degrees to the right of the way you look. 0: right before you.</param>
    /// <param name="lowest">Its middle is never lower than this over the root, or a table would swallow it.</param>
    public static bool Bring(Vector3 eyes, float heading, float aside, float lowest) => TennisPanel.Bring(eyes, heading, aside, lowest);

    public static void Show(string title, params PanelButton[] buttons) => TennisPanel.Show(title, buttons);

    /// <summary>
    /// One or two buttons on a strip below the panel, whatever page it shows, and below that always the height of the table.
    /// PanelButton.Surroundings says by itself which room is chosen; whoever gets it from <see cref="TryPressed"/> calls
    /// <see cref="HallRoom.Next"/>.
    /// </summary>
    public static void ShowBelow(PanelButton left, PanelButton right = PanelButton.None) => TennisPanel.ShowBelow(left, right);

    public static void Dim(bool isPlaying) => TennisPanel.Dim(isPlaying);

    /// <summary>What the ring says that fills up while Y or B is held. Null: the game's menu.</summary>
    public static void Ring(string words) => TennisPanel.Ring(words);

    /// <summary>A finger is on its way to a button. As of the last <see cref="TryPressed"/>.</summary>
    public static bool IsReached => TennisPanel.IsReached;

    /// <param name="hands">The fingertips of both hands, for whoever may press with either.</param>
    /// <param name="with">Hears which of them has pressed, before the hand is asked for.</param>
    public static bool TryPressed(bool canPress, float now, out PanelButton button, Vector3[] hands = null, Action<int> with = null)
    {
        button = PanelButton.None;
        return TennisStand.Guest is IHallGuest guest && TennisPanel.TryPressed(guest.PressPoint, canPress, now, out button, hands, with);
    }

    /// <summary>Puts it away, if it is a guest's. The tennis's stays.</summary>
    public static void Clear()
    {
        if (TennisPanel.IsGuests)
        {
            TennisPanel.Clear();
        }
    }

    /// <summary>The hand that is nearer to what presses. Asked in the one moment in which something was pressed.</summary>
    internal static bool IsLeftPressing()
    {
        if (TennisStand.Guest is not IHallGuest guest || !TennisStand.TryToTable(out ToTable table))
        {
            return !HallHands.IsCueLeft;
        }
        HallHands.Read(0, out HallHands.Reading left);
        HallHands.Read(1, out HallHands.Reading right);
        return IsLeftNearer(guest.PressPoint, table.Point(left.Place), left.IsSeen, table.Point(right.Place), right.IsSeen);
    }

    internal static bool IsLeftNearer(Vector3 point, Vector3 left, bool isLeftSeen, Vector3 right, bool isRightSeen) =>
        isLeftSeen && (!isRightSeen || (left - point).sqrMagnitude < (right - point).sqrMagnitude);
}
