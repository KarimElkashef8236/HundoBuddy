using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Whether the players have left a place on a wall of the ship free, so that something of ours can hang there: a terminal
/// of the lockers, or the large video screen.
///
/// What they have built is solid. A poster isn't: once it hangs, there is only a trigger around it. It is no building
/// either, but somebody has put it there, and behind a terminal nobody could take it down any more.
/// </summary>
internal static class FreeWall
{
    private static readonly Collider[] InTheWay = new Collider[64];

    /// <param name="middle">Of the box that has to be free, in the ship.</param>
    /// <param name="half">Half its size.</param>
    /// <param name="turn">How it is turned in the ship.</param>
    public static bool IsFree(SubRoot ship, Vector3 middle, Vector3 half, Quaternion turn)
    {
        Transform hull = ship.transform;
        int hits = Physics.OverlapBoxNonAlloc(hull.TransformPoint(middle), half, InTheWay, hull.rotation * turn, ~0, QueryTriggerInteraction.Collide);
        bool isFree = true;
        for (int hit = 0; hit < hits && isFree; hit++)
        {
            Collider one = InTheWay[hit];
            isFree = !Hangs(one, ship) && (one.isTrigger || !one.GetComponentInParent<Constructable>());
        }
        Array.Clear(InTheWay, 0, hits);
        return isFree;
    }

    /// <summary>A poster that somebody only holds hangs under their hand, and not under the ship.</summary>
    private static bool Hangs(Collider one, SubRoot ship)
    {
        PlaceTool thing = one.GetComponentInParent<PlaceTool>();
        Transform under = thing ? thing.transform.parent : null;
        return under && (under == ship.transform || under == ship.GetModulesRoot());
    }
}
