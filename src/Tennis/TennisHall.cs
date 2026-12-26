using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HundoBuddy.Tennis;

[Flags]
internal enum QuietStep : byte { None = 0, CullFar = 1, HideShip = 2, NoWater = 4, NoFog = 8, All = 15 }

/// <summary>
/// The calm hall around the table, for this player only. It fades in over the room, and while it is fully there, what lies
/// behind it isn't drawn at all (TennisQuiet). Things that stand in its way are hidden from the middle of the fade on,
/// where that is seen the least.
/// </summary>
internal static class TennisHall
{
    private const int LeftAloneAfter = 60; // Pictures without a Tick.

    private static readonly HookGuard Guard = new("the calm hall around the tennis table");
    private static readonly TennisMade Made = new();
    private static readonly TennisRoom Room = new();
    private static readonly HallFade Blend = new();
    private static readonly List<Transform> Kept = new();
    private static readonly List<ushort> Friends = new();

    private static SubRoot _ship;
    private static TennisPiece _hall;
    private static Transform _hallPlace;
    private static Material _look;
    private static bool _isSolid;
    private static int _lastTick;
    private static float _nextKept;

    /// <summary>What isn't drawn behind the hall. Can be switched one by one, to measure what each of them saves.</summary>
    public static QuietStep Steps { get; set; } = QuietStep.All;

    /// <summary>From the end of the fade in to the start of the fade out. Only then the steps are on.</summary>
    public static bool IsFull => _hall != null && Blend.IsFull;

    /// <summary>The hall is to be seen, but nobody has called Tick for a while.</summary>
    internal static bool IsLeftAlone => _hall != null && Blend.Share > 0f && Time.frameCount - _lastTick > LeftAloneAfter;

    /// <summary>Queues the hook.</summary>
    public static void Register() => TennisQuiet.Register();

    /// <summary>The hall of a ship, not to be seen yet.</summary>
    public static void Build(SubRoot ship)
    {
        if (_ship && ReferenceEquals(_ship, ship) && _hallPlace)
        {
            return;
        }
        Clear();
        try
        {
            _ship = ship;
            _look = Made.Plain(2990, hides: true);
            GameObject thing = Made.Thing("Hall", ship.transform);
            _hallPlace = thing.transform;
            _hall = new TennisPiece(Made, "Walls", _hallPlace, Made.Keep(TennisShapes.Hall().ToMesh("HundoBuddyTennisHall")), _look);
            _hall.Show(false);
        }
        catch (Exception e)
        {
            Clear();
            Plugin.LogOnce("tennis-hall", $"The calm hall can't be drawn. You play in the room as it is. {e}");
        }
    }

    /// <param name="seconds">For the whole way. 0: at once.</param>
    public static void Fade(bool isShown, float seconds)
    {
        Blend.Go(isShown, seconds);
        _lastTick = Time.frameCount;
        if (seconds <= 0f)
        {
            Tick();
        }
    }

    /// <summary>Every frame, also while you only wait for the fade out.</summary>
    public static void Tick()
    {
        _lastTick = Time.frameCount;
        if (_hall == null)
        {
            return;
        }
        if (!_ship || !_hallPlace || !Guard.On)
        {
            Clear();
            return;
        }
        try
        {
            Blend.Step(Time.unscaledDeltaTime);
            if (Blend.HidesRoom)
            {
                KeepInSight(isUrgent: Blend.IsFull != _isSolid); // The whole ship is about to be hidden.
                Room.Hide(_ship.transform, Kept, Time.unscaledTime);
            }
            else
            {
                Room.Give();
            }
            TennisQuiet.Use(Blend.IsFull ? Steps : QuietStep.None, _ship, Kept);
            Draw();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            GiveBack();
        }
    }

    private static void Draw()
    {
        _hall.Show(Blend.Share > 0f);
        _hall.Paint(new Color(1f, 1f, 1f, Blend.Solid));
        if (_isSolid != Blend.IsFull)
        {
            // Fully there, nothing behind it has to be read and mixed in.
            _isSolid = Blend.IsFull;
            _look.SetInt("_SrcBlend", (int)(_isSolid ? BlendMode.One : BlendMode.SrcAlpha));
            _look.SetInt("_DstBlend", (int)(_isSolid ? BlendMode.Zero : BlendMode.OneMinusSrcAlpha));
        }
    }

    /// <summary>Everybody who is aboard, and all that belongs to the table. Asked before something is about to be hidden.</summary>
    private static void KeepInSight(bool isUrgent)
    {
        if (Time.unscaledTime < _nextKept && !isUrgent)
        {
            return;
        }
        _nextKept = Time.unscaledTime + 0.5f;
        Kept.Clear();
        Kept.Add(_hallPlace);
        Kept.Add(TennisPlace.TableRoot);
        if (Player.main)
        {
            Kept.Add(Player.main.transform);
        }
        if (!NitroxBridge.InSession(out _))
        {
            return;
        }
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            GameObject body = NitroxBridge.BodyOf(NitroxBridge.FindRemote(id));
            if (body)
            {
                Kept.Add(body.transform);
            }
        }
    }

    /// <summary>The one place where all that was hidden comes back. One part that fails can't keep the other from it.</summary>
    private static void GiveBack()
    {
        try
        {
            TennisQuiet.Use(QuietStep.None, null, Kept);
        }
        finally
        {
            Room.Give();
        }
    }

    /// <summary>The hall gone and everything visible again, in this very frame. Also when the ship was destroyed before.</summary>
    public static void Clear()
    {
        try
        {
            GiveBack();
        }
        finally
        {
            // Whatever happened: nobody may be left between these walls.
            Blend.Go(false, 0f);
            Made.Drop();
            _ship = null;
            _hall = null;
            _hallPlace = null;
            _look = null;
            _isSolid = false;
            Kept.Clear();
            _nextKept = 0f;
        }
    }
}

/// <summary>How far the hall has come in. Plain numbers.</summary>
internal sealed class HallFade
{
    private bool _isShown;
    private float _seconds = 0.5f;

    /// <summary>0 not there, 1 fully there.</summary>
    public float Share { get; private set; }

    /// <summary>How solid it is, with a soft start and end.</summary>
    public float Solid => Share * Share * (3f - 2f * Share);

    /// <summary>Not any more from the moment on that it is to go.</summary>
    public bool IsFull => _isShown && Share >= 1f;

    /// <summary>In the middle of the fade things appear and disappear in the least visible way.</summary>
    public bool HidesRoom => Share >= 0.5f;

    public void Go(bool isShown, float seconds)
    {
        _isShown = isShown;
        _seconds = seconds;
        if (seconds <= 0f)
        {
            Share = isShown ? 1f : 0f;
        }
    }

    public void Step(float seconds) => Share = _seconds <= 0f
        ? (_isShown ? 1f : 0f)
        : Mathf.Clamp01(Share + (_isShown ? seconds : -seconds) / _seconds);
}
