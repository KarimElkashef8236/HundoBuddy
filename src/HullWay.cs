using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Clears the way for a vehicle that the clamps move. Nothing stops it then, so another vehicle in between was squeezed,
/// shot off, and hit the one on its way again and again until that broke. So the two go through each other instead, and
/// touch again only when they are well apart.
/// </summary>
internal static class HullWay
{
    /// <summary>Metres between the middles. The longest vehicle reaches 2.5 m from its middle, and both may be moving.</summary>
    internal const float Opens = 6f, Closes = 6.5f;

    private sealed class Pair
    {
        public Vehicle Moved, Other;
        public readonly List<Collider> MovedParts = new(), OtherParts = new();
    }

    private static readonly List<Pair> Pairs = new();

    /// <summary>In every frame in which the clamps move it.</summary>
    public static void Clear(Vehicle moved)
    {
        Vector3 at = moved.transform.position;
        foreach (Vehicle other in VehicleList.All())
        {
            if (other && !ReferenceEquals(other, moved) && (other.transform.position - at).sqrMagnitude < Opens * Opens && !Knows(moved, other))
            {
                var pair = new Pair { Moved = moved, Other = other };
                HullPeace.Solid(moved.gameObject, pair.MovedParts);
                HullPeace.Solid(other.gameObject, pair.OtherParts);
                Pass(pair, true);
                Pairs.Add(pair);
            }
        }
    }

    /// <summary>A few times a second: solid again for each other, once they are apart.</summary>
    public static void Look()
    {
        for (int i = Pairs.Count - 1; i >= 0; i--)
        {
            Pair pair = Pairs[i];
            if (!pair.Moved || !pair.Other)
            {
                Pairs.RemoveAt(i);
            }
            else if ((pair.Moved.transform.position - pair.Other.transform.position).sqrMagnitude > Closes * Closes)
            {
                Pass(pair, false);
                Pairs.RemoveAt(i);
            }
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        foreach (Pair pair in Pairs)
        {
            Pass(pair, false);
        }
        Pairs.Clear();
    }

    private static bool Knows(Vehicle one, Vehicle two)
    {
        foreach (Pair pair in Pairs)
        {
            if ((ReferenceEquals(pair.Moved, one) && ReferenceEquals(pair.Other, two)) || (ReferenceEquals(pair.Moved, two) && ReferenceEquals(pair.Other, one)))
            {
                return true;
            }
        }
        return false;
    }

    private static void Pass(Pair pair, bool pass)
    {
        foreach (Collider part in pair.MovedParts)
        {
            foreach (Collider other in pair.OtherParts)
            {
                if (part && other)
                {
                    Physics.IgnoreCollision(part, other, pass);
                }
            }
        }
    }
}
