using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Says which thing a message is about, whatever it is, by its whole id in Nitrox. ShipId sends less than half of an
/// id, which will do for a handful of ships, but not for everything there is in the sea.
///
/// A float holds whole numbers of 24 bits exactly. So the 16 bytes of an id travel in six of a message's seven
/// floats, and the last one is free for one more value.
/// </summary>
internal static class ItemId
{
    private const int Limit = 1 << 24;

    public static void Pack(Guid id, float value, out Vector3 position, out Quaternion rotation)
    {
        byte[] b = id.ToByteArray();
        position = new Vector3(Three(b, 0), Three(b, 3), Three(b, 6));
        rotation = new Quaternion(Three(b, 9), Three(b, 12), b[15], value);
    }

    /// <summary>False when it isn't an id.</summary>
    public static bool Unpack(Vector3 position, Quaternion rotation, out Guid id, out float value)
    {
        id = default;
        value = rotation.w;
        if (!IsWhole(position.x, Limit) || !IsWhole(position.y, Limit) || !IsWhole(position.z, Limit)
            || !IsWhole(rotation.x, Limit) || !IsWhole(rotation.y, Limit) || !IsWhole(rotation.z, 256))
        {
            return false;
        }
        var b = new byte[16];
        Put(b, 0, position.x);
        Put(b, 3, position.y);
        Put(b, 6, position.z);
        Put(b, 9, rotation.x);
        Put(b, 12, rotation.y);
        b[15] = (byte)rotation.z;
        id = new Guid(b);
        return id != default;
    }

    private static float Three(byte[] b, int at) => b[at] | (b[at + 1] << 8) | (b[at + 2] << 16);

    private static void Put(byte[] b, int at, float three)
    {
        int bits = (int)three;
        b[at] = (byte)bits;
        b[at + 1] = (byte)(bits >> 8);
        b[at + 2] = (byte)(bits >> 16);
    }

    private static bool IsWhole(float value, int limit) => value >= 0f && value < limit && value == (int)value;
}
