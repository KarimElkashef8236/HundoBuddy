using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Messages about things in the world that are neither yours nor the ship's: crates, pets, creatures and shared air.
/// They all travel as the one event WorldState. Its data byte says which kind it is, with four flags to spare.
///
/// An event has room for seven numbers. Each one carries three bytes, which a number of that type holds exactly. That
/// is enough for the whole of Nitrox's id of a thing (16 bytes) and 5 more.
/// </summary>
internal static class WorldNews
{
    public const byte Opened = 1, Pet = 2, Petted = 3, Fed = 4, AirOffer = 5, AirTaken = 6;

    public const long MostExtra = (1L << 40) - 1;
    private const int Bytes = 21, IdBytes = 16;

    /// <param name="flags">0 to 15.</param>
    /// <param name="extra">0 to MostExtra.</param>
    public delegate void Handler(ushort sender, int flags, Guid id, long extra);

    private static readonly Dictionary<int, Handler> Handlers = new();

    public static void Register() => PeerEvents.Listen(PeerEvents.WorldState, Received);

    public static void Listen(byte kind, Handler handler) => Handlers[kind] = handler;

    /// <summary>Tells every other player. False when nobody else has HundoBuddy.</summary>
    public static bool Send(byte kind, Guid id, long extra = 0, int flags = 0)
    {
        if (!HandSync.AnyPeer)
        {
            return false;
        }
        Pack(id, extra, out Vector3 position, out Quaternion rotation);
        return PeerEvents.Send(PeerEvents.WorldState, (byte)(kind | flags << 4), position, rotation);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        // A kind this version doesn't know comes from a newer one.
        if (Handlers.TryGetValue(data & 15, out Handler handler) && TryUnpack(position, rotation, out Guid id, out long extra))
        {
            handler(sender, data >> 4, id, extra);
        }
    }

    internal static void Pack(Guid id, long extra, out Vector3 position, out Quaternion rotation)
    {
        var all = new byte[Bytes];
        id.ToByteArray().CopyTo(all, 0);
        for (int i = IdBytes; i < Bytes; i++)
        {
            all[i] = (byte)(extra >> (8 * (i - IdBytes)));
        }
        float At(int number) => all[number * 3] | all[number * 3 + 1] << 8 | all[number * 3 + 2] << 16;
        position = new Vector3(At(0), At(1), At(2));
        rotation = new Quaternion(At(3), At(4), At(5), At(6));
    }

    /// <summary>False when the numbers can't have come from Pack.</summary>
    internal static bool TryUnpack(Vector3 position, Quaternion rotation, out Guid id, out long extra)
    {
        id = default;
        extra = 0;
        var numbers = new[] { position.x, position.y, position.z, rotation.x, rotation.y, rotation.z, rotation.w };
        var all = new byte[Bytes];
        for (int i = 0; i < numbers.Length; i++)
        {
            float number = numbers[i];
            if (!(number >= 0f && number < 1 << 24) || number != (int)number)
            {
                return false;
            }
            for (int part = 0; part < 3; part++)
            {
                all[i * 3 + part] = (byte)((int)number >> (8 * part));
            }
        }
        var idBytes = new byte[IdBytes];
        Array.Copy(all, idBytes, IdBytes);
        id = new Guid(idBytes);
        for (int i = IdBytes; i < Bytes; i++)
        {
            extra |= (long)all[i] << (8 * (i - IdBytes));
        }
        return true;
    }
}
