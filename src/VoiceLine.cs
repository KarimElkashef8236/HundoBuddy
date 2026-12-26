using System;

namespace HundoBuddy;

/// <summary>
/// One friend's voice on its way from the network to the ear. Pure code, for testing.
///
/// Pieces leave the friend's game every 20 milliseconds, but arrive in bunches, late or not at all. So they don't play
/// at once: this is a ring of pieces that the sound engine goes round and round in, and each piece is put a little ahead
/// of where it plays now, at the place its number says. What was played is wiped, so when nothing comes there is
/// silence. When pieces keep coming too late, the whole line moves back a little; when they come early for a while, it
/// catches up in a quiet moment. A missing piece is filled with a fading echo of the last one, which nobody notices for
/// 20 milliseconds, while a hole would click.
/// </summary>
internal sealed class VoiceLine
{
    /// <summary>One second.</summary>
    public const int Slots = 50;

    // All in pieces of 20 ms. The engine already has a little more than it says it has played, so the nearest one that
    // can still be changed is the second from now.
    private const int Reachable = 2;
    private const int Ahead = 3;         // Where the first piece goes. Two old ones come before the first new one.
    private const int MostExtra = 2;     // How far the line may move back. Then the delay is 140 ms at the most.
    private const int AllLate = 5;       // So many in a row mean that something has changed, and it starts afresh.
    private const int GivenUp = 15;      // Without a word that it ends.
    private const int Filled = 2;        // How many missing pieces are filled in.
    private const int Watch = 100;
    private const int Smooth = 48;       // Samples over which a real piece takes over from a filled-in one.
    private const int TailLong = 4;

    private readonly short[][] _ring = new short[Slots][];
    private readonly bool[] _changed = new bool[Slots];
    private readonly short[] _last = new short[VoiceCodec.Samples];
    private long _samples;
    private long _start;      // Where a piece with the number _startNumber would be.
    private ushort _startNumber;
    private long _until = -1; // The last place with sound in it.
    private long _lastReal;
    private int _missing, _lateInARow, _extra, _spare, _watched;
    private uint _noise = 12345;

    public VoiceLine()
    {
        for (int i = 0; i < Slots; i++)
        {
            _ring[i] = new short[VoiceCodec.Samples];
        }
    }

    // For tests, and for the log when somebody hears nothing.
    public int Heard { get; private set; }
    public int Late { get; private set; }
    public int FilledIn { get; private set; }

    /// <summary>The place that plays now, counted from the beginning.</summary>
    public long Playing => _samples / VoiceCodec.Samples;

    /// <summary>Whether the friend is in the middle of saying something.</summary>
    public bool Talking { get; private set; }

    /// <summary>Whether there is still something to play.</summary>
    public bool Busy => Talking || _until >= Playing;

    /// <summary>How many pieces the last one waits before it plays.</summary>
    public int Delay => (int)Math.Max(0, _lastReal - Playing);

    /// <summary>A piece has arrived.</summary>
    /// <param name="sound">Is copied.</param>
    public void Take(ushort number, byte flags, short[] sound)
    {
        if (!Talking || (flags & VoicePacket.Start) != 0)
        {
            Begin(number);
        }
        long place = PlaceOf(number);
        if (place > Playing + Slots / 2)
        {
            Begin(number); // Their game stood still for a while.
            place = PlaceOf(number);
        }
        long tooLate = Playing + Reachable - place;
        if (tooLate > 0)
        {
            Late++;
            if (++_lateInARow >= AllLate)
            {
                Begin(number);
            }
            else if (_extra + tooLate <= MostExtra)
            {
                _extra += (int)tooLate;
                _start += tooLate;
            }
            else
            {
                EndIfLast(flags);
                return;
            }
            place = PlaceOf(number);
        }
        else
        {
            _lateInARow = 0;
            if (CanCatchUp(place, sound))
            {
                _start--;
                _extra = Math.Max(0, _extra - 1);
                EndIfLast(flags);
                return; // Leaving out a quiet piece is how it catches up.
            }
        }
        while (_until < place - 1)
        {
            FillIn(_until + 1); // Sequenced as the packets are, those between can't come any more.
        }
        Put(place, sound);
        Heard++;
        EndIfLast(flags);
    }

    /// <summary>The noise after a radio message. Goes behind the last piece.</summary>
    public void Click()
    {
        long from = Math.Max(_until + 1, Playing + Reachable);
        for (int i = 0; i < TailLong; i++)
        {
            VoiceSound.Click(At(from + i), i, TailLong, ref _noise);
        }
        _until = from + TailLong - 1;
    }

    /// <summary>The engine has played on.</summary>
    public void Played(int samples)
    {
        long before = Playing;
        _samples += samples;
        for (long place = Math.Max(before, Playing - Slots); place < Playing; place++)
        {
            Array.Clear(At(place), 0, VoiceCodec.Samples);
        }
        if (Talking && Playing - _lastReal > GivenUp)
        {
            Talking = false;
        }
        while (Talking && _until < Playing + Reachable)
        {
            FillIn(_until + 1);
        }
    }

    /// <summary>The next piece of the ring that isn't as the engine has it, or -1.</summary>
    public int NextChanged(out short[] sound)
    {
        for (int i = 0; i < Slots; i++)
        {
            if (_changed[i])
            {
                _changed[i] = false;
                sound = _ring[i];
                return i;
            }
        }
        sound = null;
        return -1;
    }

    /// <summary>Silence, at once.</summary>
    public void Clear()
    {
        for (int i = 0; i < Slots; i++)
        {
            Array.Clear(At(i), 0, VoiceCodec.Samples);
        }
        Talking = false;
        _until = Playing - 1;
    }

    private void Begin(ushort number)
    {
        // Never over the end of what is still to be heard.
        _start = Math.Max(Playing + Ahead, _until + 1);
        if (_start > Playing + Ahead + TailLong)
        {
            _start = Playing + Ahead;
        }
        _startNumber = number;
        _until = _start - 1;
        _lastReal = _start;
        _missing = _lateInARow = _extra = _watched = 0;
        _spare = Slots;
        Talking = true;
    }

    // The numbers go round after 65535, so what counts is how far apart they are.
    private long PlaceOf(ushort number) => _start + (short)(number - _startNumber);

    private short[] At(long place)
    {
        int slot = (int)(place % Slots);
        _changed[slot] = true;
        return _ring[slot];
    }

    private void Put(long place, short[] sound)
    {
        short[] into = At(place);
        Array.Copy(sound, into, VoiceCodec.Samples);
        if (place <= _until)
        {
            // Just in time: this one was already given up.
            FilledIn -= _missing > 0 && _missing <= Filled ? 1 : 0;
            _missing = Math.Max(0, _missing - 1);
        }
        if (_missing > 0)
        {
            // From where the filled-in sound is now to the real one.
            short from = _ring[(int)((place - 1) % Slots)][VoiceCodec.Samples - 1];
            for (int i = 0; i < Smooth; i++)
            {
                into[i] = (short)(from + (into[i] - from) * i / Smooth);
            }
        }
        _missing = 0;
        Array.Copy(sound, _last, VoiceCodec.Samples);
        _until = Math.Max(_until, place);
        _lastReal = place;
    }

    // Backwards first, as that starts where the last piece ended, then forwards again, and quieter all the time.
    private void FillIn(long place)
    {
        _until = place;
        if (place < Playing + Reachable)
        {
            return; // Too late for that too.
        }
        short[] into = At(place);
        if (++_missing > Filled || Heard == 0)
        {
            Array.Clear(into, 0, VoiceCodec.Samples);
            return;
        }
        FilledIn++;
        for (int i = 0; i < VoiceCodec.Samples; i++)
        {
            float loud = 1f - (_missing - 1 + (float)i / VoiceCodec.Samples) / Filled;
            into[i] = (short)(_last[_missing % 2 == 1 ? VoiceCodec.Samples - 1 - i : i] * loud);
        }
    }

    /// <summary>Whether every piece came with time to spare for two seconds, and this one is quiet enough to leave out.</summary>
    private bool CanCatchUp(long place, short[] sound)
    {
        _spare = (int)Math.Min(_spare, place - Playing - Reachable);
        if (++_watched < Watch)
        {
            return false;
        }
        bool early = _spare > Ahead && Quiet(sound);
        if (early || _spare <= Ahead)
        {
            _watched = 0;
            _spare = Slots;
        }
        return early;
    }

    private static bool Quiet(short[] sound)
    {
        foreach (short x in sound)
        {
            if (x > 700 || x < -700)
            {
                return false;
            }
        }
        return true;
    }

    private void EndIfLast(byte flags)
    {
        if ((flags & VoicePacket.End) != 0)
        {
            Talking = false;
        }
    }
}
