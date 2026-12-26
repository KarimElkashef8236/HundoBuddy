using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Where your friends' heads, chests and hands are. Asking Nitrox for them is too slow for every frame, so they are looked
/// up once a second. A place in this list can be gone already, so look before you use it.
/// </summary>
internal static class FriendBodies
{
    internal sealed class Friend
    {
        public ushort Id;
        public object Remote;
        public Transform Eyes, Chest;
        public Transform Hand; // Where Nitrox puts what they hold.
    }

    private const string ChestPath = "export_skeleton/head_rig/neck/chest";
    private const float LookEvery = 1f;

    private static readonly List<ushort> Ids = new();
    private static readonly List<Friend> Known = new();
    private static float _nextLook;

    public static List<Friend> All => Known;

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        Ids.Clear();
        if (HandSync.AnyPeer)
        {
            NitroxBridge.RemotePlayerIds(Ids);
        }
        for (int i = Known.Count - 1; i >= 0; i--)
        {
            if (!Ids.Contains(Known[i].Id))
            {
                Known.RemoveAt(i);
            }
        }
        foreach (ushort id in Ids)
        {
            LookAt(id);
        }
    }

    private static void LookAt(ushort id)
    {
        Friend friend = Find(id);
        if (friend == null)
        {
            friend = new Friend { Id = id };
            Known.Add(friend);
        }
        friend.Remote = NitroxBridge.FindRemote(id);
        GameObject body = NitroxBridge.BodyOf(friend.Remote);
        if (friend.Eyes && body && friend.Eyes == body.transform && friend.Chest)
        {
            return;
        }
        GameObject model = NitroxBridge.ModelOf(friend.Remote);
        friend.Eyes = body ? body.transform : null; // A player's place is where the eyes are.
        friend.Chest = model ? model.transform.Find(ChestPath) : null;
        friend.Hand = NitroxBridge.HandOf(friend.Remote);
    }

    public static Friend Find(ushort id)
    {
        foreach (Friend friend in Known)
        {
            if (friend.Id == id)
            {
                return friend;
            }
        }
        return null;
    }

    /// <summary>Whether this friend is there, and not further away than this.</summary>
    public static bool IsNear(Friend friend, Vector3 place, float metres) =>
        friend != null && friend.Eyes && (friend.Eyes.position - place).sqrMagnitude < metres * metres;

    /// <summary>What this friend's game itself holds in their right hand, such as a tool. Null when there is nothing.</summary>
    public static Pickupable Held(Friend friend)
    {
        Transform hand = friend.Hand;
        if (hand)
        {
            for (int i = hand.childCount - 1; i >= 0; i--)
            {
                Transform thing = hand.GetChild(i);
                if (thing.gameObject.activeInHierarchy && thing.TryGetComponent(out Pickupable held))
                {
                    return held;
                }
            }
        }
        return null;
    }

    /// <summary>The player's name, for a message.</summary>
    public static string NameOf(ushort id) => ChatText.Literal(NitroxBridge.NameOf(NitroxBridge.FindRemote(id), id));

    public static void Reset()
    {
        Known.Clear();
        _nextLook = 0f;
    }
}
