namespace HundoBuddy.Tennis;

/// <summary>
/// The way to everybody who looks on at the table tennis, through Nitrox: the ball, the bats and the score of the player.
/// It all goes to everybody in the session, and only who looks on reads it. 0.9.0 knows neither the event nor the two kinds
/// of entry, and leaves them alone.
/// </summary>
internal sealed class CrowdLink : ISeenLink
{
    private const int Most = 3;

    private readonly byte[][] _ids = new byte[Most][];
    private readonly float[] _going = new float[Most * 7];

    public void Event(SeenKind kind, in Seven floats, bool isUrgent)
    {
        TennisWire.SendSeen(kind, floats);
        if (isUrgent)
        {
            NitroxBridge.Tennis.WakeNetwork();
        }
    }

    public void Stream(double head, bool hasBat, in Seven bat, bool hasOther, in Seven other, in Seven ball)
    {
        if (!NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        int entries = 0;
        if (hasBat)
        {
            TennisWire.Add(_ids, _going, NitroxBridge.Tennis.Bat, me, bat, ref entries);
        }
        if (hasOther)
        {
            TennisWire.Add(_ids, _going, NitroxBridge.Tennis.OtherBat, me, other, ref entries);
        }
        TennisWire.Add(_ids, _going, NitroxBridge.Tennis.Ball, me, ball, ref entries);
        NitroxBridge.Tennis.SendStream(head, _ids, _going, entries);
    }
}
