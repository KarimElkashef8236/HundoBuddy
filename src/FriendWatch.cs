using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Tells you when a friend is running out of air or badly hurt, while there may still be time to help, and shows how
/// deep they are on their marker. Until now the first news of trouble was Nitrox's message that they had died.
///
/// Nitrox already sends everyone's oxygen and health every 3 seconds for the bars above their head. This listens in,
/// so it works for friends without HundoBuddy too. A warning is one line on screen, a double heartbeat in both
/// controllers, and a red marker until they have recovered.
///
/// The marker is Nitrox's own. Its text can be changed freely, but a colour set the normal way is sent to the server
/// as your own choice, so it is only changed on screen.
/// </summary>
internal static class FriendWatch
{
    private const float RefreshEvery = 1f;
    private const int MaxFailures = 5;

    private sealed class Friend
    {
        public readonly TroubleWatch Trouble = new();
        public PingInstance Marker;
        public string Label;    // As Nitrox made it.
        public int Depth;       // What it says now; 0 for nothing.
        public bool Red;
        public string Alarm;    // Said instead of the depth, see below. Null for nothing.
        public float Oxygen;    // Seconds, as of the last message.
    }

    private static readonly Dictionary<ushort, Friend> Friends = new();
    private static readonly List<ushort> Gone = new();
    private static float _nextRefresh;
    private static int _failures;

    // Postfix on Nitrox's PlayerStatsProcessor.Process.
    public static void Stats_Postfix(object __0)
    {
        // Not behind the loading screen: your own place isn't known yet, and the warning would be used up before you can
        // see it. The next message is never more than a few seconds away.
        if (_failures > MaxFailures || WaitScreen.IsWaiting)
        {
            return;
        }
        try
        {
            if (!NitroxBridge.InSession(out _) || !FriendInfo.ReadStats(__0, out ushort id, out float oxygen, out float capacity, out float health)
                || !(NitroxBridge.FindRemote(id) is object remote))
            {
                return;
            }
            if (!Friends.TryGetValue(id, out Friend friend))
            {
                Friends[id] = friend = new Friend();
            }
            friend.Oxygen = oxygen;
            Trouble news = friend.Trouble.Update(Time.unscaledTime, oxygen, capacity, health);
            if (news != Trouble.None && Plugin.WarnWhenFriendInTrouble.Value)
            {
                Warn(remote, id, news);
            }
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("friend-stats", $"Couldn't check on another player; that stops if it keeps happening. {e}");
        }
    }

    /// <summary>How many seconds of air a friend has left. False until their game has said so.</summary>
    internal static bool TryAir(ushort id, out float seconds)
    {
        bool known = Friends.TryGetValue(id, out Friend friend);
        seconds = known ? friend.Oxygen : 0f;
        return known;
    }

    private static void Warn(object remote, ushort id, Trouble trouble)
    {
        GameObject body = NitroxBridge.BodyOf(remote);
        float distance = body && Player.main ? Vector3.Distance(body.transform.position, Player.main.transform.position) : -1f;
        GameMessages.ShowUrgent(FriendTexts.Warning(NitroxBridge.NameOf(remote, id), trouble, distance));
        // Two heartbeats.
        for (int beat = 0; beat < 2; beat++)
        {
            Haptics.Buzz(Haptics.Hand.Both, 0.1f, 40f, 0.6f, beat);
            Haptics.Buzz(Haptics.Hand.Both, 0.15f, 40f, 0.35f, beat + 0.25f);
        }
    }

    /// <summary>Something is really wrong with this friend: their marker is red and says what, until this is called with null.</summary>
    internal static void Alarm(ushort id, string text)
    {
        if (!Friends.TryGetValue(id, out Friend friend))
        {
            if (text == null)
            {
                return;
            }
            Friends[id] = friend = new Friend();
        }
        friend.Alarm = text;
        _nextRefresh = 0f;
    }

    public static void Tick()
    {
        if (Friends.Count == 0 || Time.unscaledTime < _nextRefresh)
        {
            return;
        }
        _nextRefresh = Time.unscaledTime + RefreshEvery;
        foreach (KeyValuePair<ushort, Friend> entry in Friends)
        {
            object remote = NitroxBridge.FindRemote(entry.Key);
            if (remote == null)
            {
                Gone.Add(entry.Key);
                continue;
            }
            RefreshMarker(remote, entry.Value);
        }
        foreach (ushort id in Gone)
        {
            Friends.Remove(id);
        }
        Gone.Clear();
    }

    private static void RefreshMarker(object remote, Friend friend)
    {
        GameObject model = NitroxBridge.ModelOf(remote), body = NitroxBridge.BodyOf(remote);
        if (!model || !body)
        {
            return;
        }
        if (!friend.Marker)
        {
            PingInstance marker = FindMarker(model);
            if (!marker || !marker.Initialized || string.IsNullOrEmpty(marker.GetLabel()))
            {
                return;
            }
            friend.Marker = marker;
            friend.Label = marker.GetLabel();
            friend.Depth = 0;
            friend.Red = false;
        }

        int depth = Plugin.ShowFriendDepth.Value ? FriendTexts.Depth(friend.Depth, Ocean.GetDepthOf(body)) : 0;
        if (friend.Alarm != null)
        {
            friend.Depth = int.MinValue; // So the label is made anew afterwards.
            friend.Marker.SetLabel($"{friend.Label}, {friend.Alarm}");
        }
        else if (depth != friend.Depth)
        {
            friend.Depth = depth;
            friend.Marker.SetLabel(FriendTexts.Label(friend.Label, depth));
        }

        bool red = friend.Alarm != null || (Plugin.WarnWhenFriendInTrouble.Value && friend.Trouble.InTrouble);
        if (red != friend.Red)
        {
            friend.Red = red;
            Color color = Color.red;
            if (red || FriendInfo.TryColor(remote, out color))
            {
                PingManager.onColor?.Invoke(friend.Marker.Id, color);
            }
        }
    }

    /// <summary>
    /// Nitrox adds it a little after the avatar, straight under the model. A beacon in the friend's hand has an icon
    /// too, so it goes by the name Nitrox gives it.
    /// </summary>
    private static PingInstance FindMarker(GameObject model)
    {
        foreach (Transform child in model.transform)
        {
            if (child.name.StartsWith("signal_", StringComparison.Ordinal))
            {
                return child.GetComponent<PingInstance>();
            }
        }
        return null;
    }

    public static void Reset()
    {
        Friends.Clear();
        Gone.Clear();
    }
}
