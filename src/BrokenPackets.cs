using System;

namespace HundoBuddy;

/// <summary>
/// Keeps one unreadable message from taking others with it.
///
/// Nitrox's server packs everything for a player in one buffer, and more than one of its threads does so. When two send in
/// the same instant, the messages end up in each other. That is rare, but Nitrox gives up on the first message that it can't
/// read, and with it on all others that came in the same moment, such as a door or something you were handed.
///
/// So only the broken one is left out.
/// </summary>
internal static class BrokenPackets
{
    /// <summary>How many since the game was started.</summary>
    public static int Dropped { get; private set; }

    public static void Register() =>
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.NetworkingLayer.LiteNetLib.LiteNetLibClient", "ReceivedNetworkData", typeof(BrokenPackets),
            finalizer: nameof(Read_Finalizer));

    public static Exception Read_Finalizer(Exception __exception)
    {
        if (__exception != null)
        {
            Dropped++;
            Plugin.LogOnce("broken-packet", $"A message from the server was unreadable and is left out. That happens now and then. {__exception}");
        }
        return null;
    }
}
