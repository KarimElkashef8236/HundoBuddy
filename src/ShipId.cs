using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Says which Cyclops a message is about. There can be several, and they move, so a place isn't enough.
///
/// Nitrox gives every ship the same random id in every game and also writes it into the game's own identifier, where it
/// can be read without Nitrox. A message has room for a few floats, and a float holds whole numbers of 24 bits exactly,
/// so 48 bits of the id travel in two of them. That is plenty to tell a handful of ships apart.
/// </summary>
internal static class ShipId
{
    /// <summary>The largest whole number that may travel with an id, plus one.</summary>
    public const int Limit = 1 << 24;

    /// <summary>0 when the ship has no id yet.</summary>
    public static long Of(SubRoot ship)
    {
        var identifier = ship ? ship.GetComponent<UniqueIdentifier>() : null;
        return identifier && Guid.TryParse(identifier.Id, out Guid id) ? From(id) : 0;
    }

    internal static long From(Guid id)
    {
        byte[] bytes = id.ToByteArray();
        long number = 0;
        for (int i = 5; i >= 0; i--)
        {
            number = (number << 8) | bytes[i];
        }
        return number;
    }

    /// <summary>The id and one more whole number, below Limit, as something a message can carry.</summary>
    public static Vector3 Pack(long ship, int number) => new(ship & (Limit - 1), (ship >> 24) & (Limit - 1), number);

    public static bool Unpack(Vector3 packed, out long ship, out int number)
    {
        ship = 0;
        number = 0;
        if (!IsWhole(packed.x) || !IsWhole(packed.y) || !IsWhole(packed.z))
        {
            return false;
        }
        ship = (long)packed.x | ((long)packed.y << 24);
        number = (int)packed.z;
        return ship != 0;
    }

    private static bool IsWhole(float value) => value >= 0f && value < Limit && value == (int)value;
}
