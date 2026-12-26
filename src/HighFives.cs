using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// High fives and fist bumps: when your hand really meets a friend's, both of you feel it in that hand.
///
/// Compares the middle of your own palm with the middle of the palm drawn on their avatar, so it happens where you see
/// it happen. An avatar's arm is shorter than a stretched-out real one, so the position they sent can be further away
/// than the hand you are aiming at. HandContact decides what counts, and HandTrail makes up for the delay.
/// </summary>
internal static class HighFives
{
    private const float ArmsLength = 2.5f; // Friends further away than this can't be touched.
    private const float OneBuzz = 0.3f;    // A hand that meets both of theirs at once feels it once.

    // Event data: which hands met, from the sender's side, how, and with whom. Everyone gets the message, so the upper
    // bits hold the end of the other player's number. That is enough to tell the players of one game apart.
    private const byte SendersLeft = 1, ReceiversLeft = 2, Fist = 4;
    private const int ReceiverShift = 3;

    private static readonly Dictionary<ushort, HandContact[]> Contacts = new();
    private static readonly FingerCurls MyFingers = new();
    private static readonly HandTrail LeftTrail = new(), RightTrail = new();
    private static readonly float[] BuzzedAt = { -10f, -10f }; // Per hand of yours: left, right.

    public static void Tick()
    {
        if (!Hooks.SubmersedVr || !Plugin.Vibration.Value || HandSync.DrawnHands.Count == 0 || !HandsFree(out bool left, out bool right))
        {
            return;
        }
        float now = Time.unscaledTime;
        Vector3 me = MainCamera.camera.transform.position;
        bool gotMine = false;
        foreach (KeyValuePair<ushort, RemoteVrHands> friend in HandSync.DrawnHands)
        {
            RemoteVrHands theirs = friend.Value;
            if (!theirs || (theirs.transform.position - me).sqrMagnitude > ArmsLength * ArmsLength)
            {
                continue;
            }
            if (!gotMine)
            {
                if (!HandSync.LocalHands(out Transform myLeft, out Transform myRight))
                {
                    return;
                }
                // Your hands and theirs are the same model, so the palm is in the same place from the wrist. Measured
                // from your eyes, so that swimming along isn't taken for a swing of the hand.
                LeftTrail.Add(now, myLeft.position + myLeft.rotation * theirs.PalmOffset(true) - me);
                RightTrail.Add(now, myRight.position + myRight.rotation * theirs.PalmOffset(false) - me);
                gotMine = true;
            }
            for (int pair = 0; pair < 4; pair++)
            {
                bool mineLeft = pair % 2 == 0, theirLeft = pair < 2;
                if (mineLeft ? left : right)
                {
                    Follow(friend.Key, theirs, mineLeft, theirLeft, me, now);
                }
            }
        }
    }

    private static void Follow(ushort friend, RemoteVrHands theirs, bool myLeft, bool theirLeft, Vector3 me, float now)
    {
        if (!theirs.TryPalm(theirLeft, out Vector3 palm))
        {
            return; // HandContact starts over once the hand is back.
        }
        HandContact contact = ContactOf(friend, myLeft, theirLeft);
        switch (contact.Step(now, (myLeft ? LeftTrail : RightTrail).Distance(now, palm - me)))
        {
            case HandContact.Result.Met:
                bool fist = theirs.IsFist(theirLeft) && MyFist(myLeft);
                Feel(myLeft, fist, now);
                PeerEvents.Send(PeerEvents.Touch, Pack(myLeft, theirLeft, fist, friend), palm, Quaternion.identity);
                break;
            case HandContact.Result.Told:
                Feel(myLeft, contact.ToldFist, now);
                break;
        }
    }

    /// <summary>A friend's game noticed that our hands met.</summary>
    public static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Unpack(data, out bool theirLeft, out bool myLeft, out bool fist);
        // Not when they met someone else's hand, or when this game hasn't been following theirs.
        if (NitroxBridge.InSession(out ushort me) && IsFor(data, me) && Contacts.ContainsKey(sender))
        {
            ContactOf(sender, myLeft, theirLeft).Tell(Time.unscaledTime, fist);
        }
    }

    internal static byte Pack(bool sendersLeft, bool receiversLeft, bool fist, ushort receiver) =>
        (byte)((sendersLeft ? SendersLeft : 0) | (receiversLeft ? ReceiversLeft : 0) | (fist ? Fist : 0) | (receiver << ReceiverShift));

    internal static bool IsFor(byte data, ushort player) => data >> ReceiverShift == (byte)(player << ReceiverShift) >> ReceiverShift;

    internal static void Unpack(byte data, out bool sendersLeft, out bool receiversLeft, out bool fist)
    {
        sendersLeft = (data & SendersLeft) != 0;
        receiversLeft = (data & ReceiversLeft) != 0;
        fist = (data & Fist) != 0;
    }

    /// <summary>Middle and ring finger closed. The index finger and thumb rest on buttons, so they say little.</summary>
    internal static bool IsFist(float[] curls) => curls[2] > 0.7f && curls[3] > 0.7f;

    public static void Reset() => Contacts.Clear();

    private static HandContact ContactOf(ushort friend, bool myLeft, bool theirLeft)
    {
        if (!Contacts.TryGetValue(friend, out HandContact[] pairs))
        {
            pairs = new[] { new HandContact(), new HandContact(), new HandContact(), new HandContact() };
            Contacts[friend] = pairs;
        }
        return pairs[(myLeft ? 0 : 1) + (theirLeft ? 0 : 2)];
    }

    private static void Feel(bool left, bool fist, float now)
    {
        int hand = left ? 0 : 1;
        if (now - BuzzedAt[hand] < OneBuzz)
        {
            return;
        }
        BuzzedAt[hand] = now;
        if (fist)
        {
            Haptics.Buzz((Haptics.Hand)hand, 0.05f, 80f, 1f);
        }
        else
        {
            Haptics.Buzz((Haptics.Hand)hand, 0.12f, 40f, 0.8f);
        }
    }

    private static bool MyFist(bool left) =>
        FingerCapture.Read(MyFingers)
        && (MyFingers.Flags & (left ? HandCodec.FlagLeft : HandCodec.FlagRight)) != 0
        && IsFist(left ? MyFingers.Left : MyFingers.Right);

    /// <summary>Which of your hands follow the controllers and hold nothing, so building or repairing side by side stays quiet.</summary>
    private static bool HandsFree(out bool left, out bool right)
    {
        left = right = false;
        Player player = Player.main;
        if (!player || !Inventory.main || !MainCamera.camera || WaitScreen.IsWaiting || player.currentMountedVehicle)
        {
            return false;
        }
        // At the helm of a Cyclops your hands are your own too, as long as they aren't on the wheel.
        bool atHelm = player.GetMode() == Player.Mode.Piloting && player.currentSub && player.currentSub.isCyclops;
        if (!atHelm && (player.cinematicModeActive || player.isPiloting))
        {
            return false;
        }
        PDA pda = player.GetPDA();
        left = !(pda && pda.isOpen) && !HelmWheel.IsHolding(true) && !ShipHands.IsHolding(true) && !HandDesk.Busy(0);
        right = Inventory.main.GetHeld() == null && !HelmWheel.IsHolding(false) && !ShipHands.IsHolding(false) && !HandDesk.Busy(1);
        return left || right;
    }
}
