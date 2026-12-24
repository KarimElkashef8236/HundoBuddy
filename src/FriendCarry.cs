using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The power cell or decoy in a friend's hand.
///
/// What you carry aboard is in your bag, as far as the game and Nitrox know, so your friend saw an empty fist going to
/// the slot. Now your game says what your hand picks up and when it is empty again, and theirs hangs the same picture in
/// your avatar's hand. It goes with your real hands: ShareMyHands on your side, ShowOtherHands on theirs.
/// </summary>
internal static class FriendCarry
{
    private sealed class Load
    {
        public ushort Friend;
        public bool Left;
        public TechType Type;
        public float KeepUntil;
        public GameObject Picture;
    }

    private const float TellAfter = 2f; // Seconds. A newcomer's game has to load first.
    // How long to wait for a friend's hands to be drawn, and how long after they are gone, as when a friend drops out.
    private const float NotYet = 60f, NoMore = 5f;

    // The place in this list is what travels, so only add at the end. An empty hand comes first.
    private static readonly TechType[] Things = { TechType.None, TechType.PowerCell, TechType.PrecursorIonPowerCell, TechType.CyclopsDecoy };

    private static readonly byte[] Told = new byte[2];
    private static readonly List<Load> Loads = new();
    private static float _tellAt = float.PositiveInfinity;

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.Carried, Received);
        HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter;
    }

    /// <summary>What your hand carries from now on. None for an empty hand.</summary>
    public static void Tell(int hand, TechType type)
    {
        byte thing = Number(Plugin.ShareMyHands.Value ? type : TechType.None);
        if (thing != Told[hand])
        {
            Told[hand] = thing;
            Send(hand);
        }
    }

    private static void Send(int hand) =>
        PeerEvents.Send(PeerEvents.Carried, Pack(hand == 0, Told[hand]), Vector3.zero, Quaternion.identity);

    internal static byte Number(TechType type) => (byte)Math.Max(0, Array.IndexOf(Things, type));

    internal static byte Pack(bool left, byte thing) => (byte)((left ? 0 : 1) | (thing << 1));

    /// <summary>A thing that only a newer version knows counts as an empty hand.</summary>
    internal static void Unpack(byte data, out bool left, out TechType type)
    {
        left = (data & 1) == 0;
        type = data >> 1 < Things.Length ? Things[data >> 1] : TechType.None;
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Unpack(data, out bool left, out TechType type);
        for (int i = Loads.Count - 1; i >= 0; i--)
        {
            if (Loads[i].Friend == sender && Loads[i].Left == left)
            {
                Remove(i);
            }
        }
        if (type != TechType.None)
        {
            Loads.Add(new Load { Friend = sender, Left = left, Type = type, KeepUntil = Time.unscaledTime + NotYet });
        }
    }

    public static void Tick(float now)
    {
        if (now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            for (int hand = 0; hand < Told.Length; hand++)
            {
                if (Told[hand] != 0)
                {
                    Send(hand);
                }
            }
        }
        for (int i = Loads.Count - 1; i >= 0; i--)
        {
            Load load = Loads[i];
            Transform wrist = null;
            Vector3 palm = default;
            bool shown = false;
            if (HandSync.DrawnHands.TryGetValue(load.Friend, out RemoteVrHands hands) && hands)
            {
                load.KeepUntil = now + NoMore;
                shown = hands.TryHand(load.Left, out wrist, out palm);
            }
            else if (now > load.KeepUntil)
            {
                Remove(i);
                continue;
            }
            if (shown && !load.Picture) // Also after they got a new body.
            {
                load.Picture = HandPicture.Make(load.Type, wrist, palm, load.Left);
            }
            if (load.Picture && load.Picture.activeSelf != shown)
            {
                load.Picture.SetActive(shown);
            }
        }
    }

    private static void Remove(int index)
    {
        if (Loads[index].Picture)
        {
            UnityEngine.Object.Destroy(Loads[index].Picture);
        }
        Loads.RemoveAt(index);
    }

    public static void Reset()
    {
        for (int i = Loads.Count - 1; i >= 0; i--)
        {
            Remove(i);
        }
        Told[0] = Told[1] = 0;
        _tellAt = float.PositiveInfinity;
    }
}
