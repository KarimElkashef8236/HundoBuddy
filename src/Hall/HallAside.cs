using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>
/// Whoever looks on from the ship can walk wherever he likes, also right through my table and into the way of the ball. So
/// as long as I play, nobody is drawn who stands in the place of the game and has no bat and no cue himself. Only for me:
/// everybody else sees him. My opponent isn't its business.
/// </summary>
internal static class HallAside
{
    private const double LookEvery = 0.2; // Seconds. Nitrox can only be asked the slow way.
    private static float _again = 0.15f;  // Metres that he has to be out of it to be drawn again.

    // From the middle to both sides. At the pool nobody shall vanish who stands where onlookers are put, a step from the cushion.
    private static readonly Vector2 Tennis = HallRoom.ForTennis, Pool = new(HallRoom.ForPool.x, HallRoom.ForPool.y - 0.25f);

    private static readonly HookGuard Guard = new("friends who stand in the way of your game");
    private static readonly List<Transform> Nobody = new();
    private static readonly List<ushort> Players = new(), AtTable = new();
    private static readonly Dictionary<ushort, Gone> Hidden = new();
    private static readonly List<ushort> Back = new();
    private static double _nextLook;

    private sealed class Gone
    {
        public readonly TennisHidden Parts = new();
        public GameObject Body;
    }

    /// <summary>Every frame.</summary>
    /// <param name="mine">What I play myself.</param>
    public static void Tick(HallKind mine, double now)
    {
        if (mine == HallKind.None || !Guard.On)
        {
            Clear();
            return;
        }
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        try
        {
            Look(TennisPlace.Ship, mine);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            Clear();
        }
    }

    private static void Look(SubRoot ship, HallKind mine)
    {
        Players.Clear();
        AtTable.Clear();
        if (ship && NitroxBridge.InSession(out _))
        {
            NitroxBridge.RemotePlayerIds(Players);
            (mine == HallKind.Pool ? HallGames.FriendsAtPool : HallGames.FriendsAtTennis)?.Invoke(AtTable);
        }
        foreach (ushort player in Hidden.Keys)
        {
            if (!Players.Contains(player))
            {
                Back.Add(player);
            }
        }
        foreach (ushort player in Players)
        {
            object remote = NitroxBridge.FindRemote(player);
            GameObject body = NitroxBridge.SubRootOf(remote) == ship ? NitroxBridge.BodyOf(remote) : null;
            bool isHidden = Hidden.TryGetValue(player, out Gone gone);
            bool isInTheWay = body && !AtTable.Contains(player)
                && IsInTheWay(HallSums.Ground(ship.transform.InverseTransformPoint(body.transform.position)), mine, isHidden);
            if (isHidden && (!isInTheWay || gone.Body != body))
            {
                gone.Parts.Give();
                Back.Add(player);
                isHidden = false;
            }
            if (isInTheWay && !isHidden)
            {
                gone = new Gone { Body = body };
                gone.Parts.Take(body, Nobody, alsoCanvases: true);
                Back.Remove(player);
                Hidden[player] = gone;
            }
        }
        foreach (ushort player in Back)
        {
            Hidden[player].Parts.Give();
            Hidden.Remove(player);
        }
        Back.Clear();
    }

    /// <summary>Whether somebody stands where this game is played.</summary>
    /// <param name="at">In the ship: x to starboard, y to the bow.</param>
    internal static bool IsInTheWay(Vector2 at, HallKind game, bool isHidden) =>
        WatchPlan.DepthIn(at, game == HallKind.Pool ? Pool : Tennis, isHidden ? _again : 0f) > 0f;

    /// <summary>Everybody is drawn again. Safe to call at any time.</summary>
    public static void Clear()
    {
        _nextLook = 0;
        if (Hidden.Count == 0)
        {
            return;
        }
        foreach (Gone gone in Hidden.Values)
        {
            gone.Parts.Give();
        }
        Hidden.Clear();
        Back.Clear();
    }
}
