using System;
using HundoBuddy.Tennis;
using TMPro;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>
/// "Watch" and "Play" at the games wall, for as long as a friend plays. Without them nobody found out that one can look on.
/// A fingertip presses them, the laser, or the crosshair on a monitor, as everything else on the walls of the ship.
/// They hang in front of the folded table, or before the free wall when that is in use, well below the bats and the cues:
/// so a hand that presses here never takes one of those. Around a doorway they are under the sign.
/// </summary>
internal static class WatchKey
{
    // In units of 0.4 mm.
    private const float Width = 860f, Height = 300f;
    private static readonly HelmPadLayout.Spot Line = new(0f, 85f, 800f, 90f), Watch = new(-210f, -50f, 390f, 150f), Play = new(210f, -50f, 390f, 150f);

    // Metres, in the axes of the wall: up from the floor, and out of the wall.
    private const float High = 1.27f, OnTable = 0.44f, OnWall = 0.06f, UnderSign = 2.19f, InDoor = -0.05f;
    private static float _reach = 1.6f; // From your eyes, within which your fingertips are looked at.

    private static readonly HookGuard Guard = new("the buttons for watching at the games wall");
    private static readonly WallPanel Panel = new("HundoBuddyWatchKey");

    private static HallKind _kind;
    private static byte _spot;
    private static string _name;
    private static bool _isShown, _wantsWatch, _wantsPlay;
    private static TextMeshProUGUI _line;
    private static WallButton _watch, _play;

    /// <summary>Every frame.</summary>
    public static void Tick(float now)
    {
        if (!Guard.On)
        {
            return;
        }
        try
        {
            SubRoot ship = TennisPlace.Ship;
            HallKind kind = ship && !TennisStand.IsHeld ? HallGames.TheirGame(out _) : HallKind.None;
            if (kind == HallKind.None)
            {
                Remove();
                return;
            }
            if (!Panel.Exists || kind != _kind || _spot != TennisPlace.Spot)
            {
                Build(ship, kind);
            }
            HallGames.TheirGame(out ushort player);
            Say(HallGames.NameOf(player));
            _watch.IsOff = !HallGames.TrySee(kind, out _);
            Camera camera = MainCamera.camera;
            Panel.Tick(now, camera && (camera.transform.position - Panel.Root.position).sqrMagnitude < _reach * _reach);
            Carry();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            Remove();
        }
    }

    /// <summary>Not in the middle of the press itself: the hall needs both hands, and one of them is still busy with that.</summary>
    private static void Carry()
    {
        bool isWatch = _wantsWatch, isPlay = _wantsPlay;
        _wantsWatch = _wantsPlay = false;
        if (isPlay)
        {
            HallGames.Took(_kind, TennisHands.IsLeft ? 0 : 1);
        }
        else if (isWatch && _watch.IsOff)
        {
            GameMessages.Show(TooOld + ".");
        }
        else if (isWatch)
        {
            HallWatcher.Come(_kind);
        }
    }

    private static void Build(SubRoot ship, HallKind kind)
    {
        Remove();
        _kind = kind;
        _spot = TennisPlace.Spot;
        _isShown = true;
        Quaternion wall = Quaternion.Euler(0f, TennisPlace.Turns[_spot], 0f);
        Panel.Open(ship, TennisPlace.Spots[_spot] + wall * PlaceOn(_spot, kind), wall * Quaternion.Euler(0f, 180f, 0f), Width, Height);
        _line = WallPanel.Text(Panel.Root, Line, 52f, TextAlignmentOptions.Midline);
        _line.richText = false; // There is a name in it.
        _watch = AddButton(Watch, "Watch", WatchHint, () => _wantsWatch = true);
        _play = AddButton(Play, "Play", PlayHint, () => _wantsPlay = true);
        _name = null;
    }

    private static WallButton AddButton(HelmPadLayout.Spot spot, string words, Func<string> hint, Action pressed)
    {
        WallButton button = Panel.Button(spot, hint, () => pressed());
        WallPanel.Text(Panel.Root, spot, 60f, TextAlignmentOptions.Midline).text = words;
        return button;
    }

    private const string TooOld = "Your friend needs the newest HundoBuddy, or you can't see his game";

    /// <summary>The laser may still ask in the picture in which the buttons are taken away.</summary>
    private static string WatchHint() => _watch && _watch.IsOff ? TooOld : "Watch your friend play";

    private static string PlayHint() => "Play with your friend";

    /// <summary>Where it hangs in the axes of the wall. The pool leaves the folded table where it is.</summary>
    internal static Vector3 PlaceOn(byte spot, HallKind kind) => spot == TennisPlace.NoRoom ? new Vector3(0f, UnderSign, InDoor)
        : new Vector3(0f, High, kind == HallKind.Pool ? OnTable : OnWall);

    private static void Say(string name)
    {
        if (name != _name)
        {
            _name = name;
            _line.text = $"{name} plays {HallGames.WordFor(_kind)}";
        }
    }

    public static void Remove()
    {
        if (_isShown)
        {
            _isShown = false;
            Panel.Remove();
        }
        _kind = HallKind.None;
        _wantsWatch = _wantsPlay = false;
        _line = null;
        _watch = _play = null;
    }
}
