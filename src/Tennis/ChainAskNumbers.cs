using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// One side's asks have numbers from 1 to 255, then 1 again. This knows which of them are done with, so that one that comes
/// twice, or after the rule that answered it, doesn't count again.
/// </summary>
internal sealed class ChainAskNumbers
{
    public const int Remembered = 32;

    private const int Last = 255, Half = Last / 2, Subjects = 64;

    private readonly bool[] _isDone = new bool[Last + 1];
    private readonly byte[] _overUntil = new byte[Subjects];

    /// <summary>0 before the first one.</summary>
    public byte Newest { get; private set; }

    public byte Next()
    {
        Saw((byte)(Newest % Last + 1));
        return Newest;
    }

    /// <summary>There is one with this number. Those half a round ahead of it are free again.</summary>
    public void Saw(byte number)
    {
        for (int left = number == 0 ? 0 : Newest == 0 ? number : After(number, Newest); left > 0; left--)
        {
            Newest = (byte)(Newest % Last + 1);
            byte free = (byte)((Newest + Half) % Last + 1);
            _isDone[free] = false;
            for (int i = 0; i < Subjects; i++)
            {
                _overUntil[i] = _overUntil[i] == free ? (byte)0 : _overUntil[i];
            }
        }
    }

    public bool IsDone(byte number) => _isDone[number];

    public void SetDone(byte number)
    {
        if (number != 0)
        {
            Saw(number);
            _isDone[number] = true;
        }
    }

    /// <summary>
    /// A rule about this one also ends all older ones of the same subject, and nobody says so for each of them.
    /// </summary>
    /// <param name="subject">The reason of a pause, or 0 for a wrong call.</param>
    public void SetOverUntil(byte subject, byte number) => _overUntil[subject % Subjects] = number;

    /// <summary>Is it older than that? The copy of a rule can overtake the asks that it ends.</summary>
    public bool IsOver(byte subject, byte number) => _overUntil[subject % Subjects] is not 0 and var until && After(until, number) > 0;

    /// <summary>The newest ones as bits, the lowest bit for the newest.</summary>
    public uint DoneBits
    {
        get
        {
            uint bits = 0;
            for (int i = 0; i < Remembered; i++)
            {
                bits |= Newest != 0 && _isDone[Before(i)] ? 1u << i : 0;
            }
            return bits;
        }
    }

    /// <summary>What the friend's PC knows of them. Only ever adds something.</summary>
    public void Learn(byte newest, uint doneBits)
    {
        Saw(newest);
        for (int i = 0; i < Remembered && newest != 0; i++)
        {
            byte number = (byte)((newest - 1 - i + Last) % Last + 1);
            _isDone[number] |= (doneBits >> i & 1) != 0;
        }
    }

    /// <summary>Was the first one asked before the other? They may arrive in another order.</summary>
    public static bool IsOlder(byte number, byte other) => After(other, number) > 0;

    private byte Before(int count) => (byte)((Newest - 1 - count + Last) % Last + 1);

    /// <summary>How many numbers later the first one is. 0 when it isn't later.</summary>
    private static int After(byte number, byte other)
    {
        int after = (number - other + Last) % Last;
        return after <= Half ? after : 0;
    }
}
