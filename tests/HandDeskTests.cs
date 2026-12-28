using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy;

namespace HundoBuddyTests;

/// <summary>Whose a closing hand is, and the numbers of the messages.</summary>
internal static class HandDeskTests
{
    public static void Run()
    {
        Program.Check("hand desk: the first thing in reach gets the hand", HandDesk.Wins(HandDesk.Body, 0.3f, null, float.MaxValue));
        Program.Check("hand desk: a hand that closed early still takes a friend it comes to", Arrives(HandDesk.Friend, 0.5f) && Arrives(HandDesk.Urgent, 0.5f));
        Program.Check("hand desk: but no longer a thing", !Arrives(HandDesk.Body, 0.5f) && Arrives(HandDesk.Body, 0.3f));
        Program.Check("hand desk: a fist from long ago takes nobody", !Arrives(HandDesk.Friend, 0.7f) && !Arrives(HandDesk.Urgent, 0.7f));
        Program.Check("hand desk: a higher rank wins from further away", HandDesk.Wins(HandDesk.Friend, 0.3f, HandDesk.Body, 0f)
            && !HandDesk.Wins(HandDesk.Body, 0f, HandDesk.Friend, 0.3f));
        Program.Check("hand desk: among equals the nearer one wins", HandDesk.Wins(HandDesk.Thing, 0.1f, HandDesk.Thing, 0.2f)
            && !HandDesk.Wins(HandDesk.Thing, 0.2f, HandDesk.Thing, 0.1f));
        object bat = new(), torch = new();
        Program.Check("hand desk: one thing per hand, and only its owner takes it out again", HandDesk.Occupy(0, torch) && !HandDesk.Occupy(0, bat)
            && Kept(bat, torch) && Left(torch));
        Program.Check("hand desk: a game with both hands ends only by itself", HandDesk.TakeBoth(bat) && !HandDesk.TakeBoth(torch) && GoesOn(torch) && Ends(bat));

        List<byte> types = typeof(PeerEvents).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral && f.FieldType == typeof(byte))
            .Select(f => (byte)f.GetRawConstantValue()).ToList();
        Program.Check("events: each has its own number, and all of them are read", types.Count > 50 && types.Distinct().Count() == types.Count
            && types.All(HandCodec.IsEvent), $"{types.Count} types");
        Program.Check("events: no number means a pose, a greeting or a mail as well", new[] { HandCodec.TypePoseLeft, HandCodec.TypePoseRight,
            HandCodec.TypeFingers, HandCodec.TypeHello, HandCodec.TypeHelloReply, HandCodec.TypeMail }.All(t => !HandCodec.IsEvent(t)));
        byte[] id = HandCodec.EncodeEvent(PeerEvents.TennisHit, 700, 9);
        Program.Check("events: a new one comes back whole", HandCodec.TryDecodeEvent(id, out byte type, out ushort sender, out byte data)
            && type == PeerEvents.TennisHit && sender == 700 && data == 9);
    }

    private static bool Kept(object other, object owner)
    {
        HandDesk.Vacate(0, other);
        return ReferenceEquals(HandDesk.Occupant(0), owner);
    }

    private static bool Left(object owner)
    {
        HandDesk.Vacate(0, owner);
        return HandDesk.Occupant(0) == null;
    }

    private static bool GoesOn(object other)
    {
        HandDesk.GiveBack(other);
        return HandDesk.Busy(0) && HandDesk.Busy(1);
    }

    private static bool Ends(object owner)
    {
        HandDesk.GiveBack(owner);
        object next = new();
        bool free = HandDesk.TakeBoth(next);
        HandDesk.GiveBack(next);
        return free;
    }

    /// <summary>A hand closes on nothing, and comes to something of this rank so many seconds later. Whether it gets it.</summary>
    private static bool Arrives(int rank, float after)
    {
        var grip = new WheelGrip();
        for (int frame = 0; frame < 200; frame++)
        {
            float now = frame / 72f;
            bool isNear = now >= 1f + after;
            if (grip.Step(now >= 1f, isNear, true, now, HandDesk.EarlyFor(isNear ? rank : null)))
            {
                return true;
            }
        }
        return false;
    }
}
