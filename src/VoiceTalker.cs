using System;

namespace HundoBuddy;

/// <summary>
/// Decides which pieces of the microphone's sound are somebody talking, and makes everybody about equally loud. Pure
/// code, for testing.
///
/// A microphone never gives silence: there is a fan, a street, the game out of a loudspeaker. So this learns how loud
/// the room is when nobody talks, and only lets through what is clearly louder. It keeps the last two pieces before
/// that, or the first letter of every sentence would be missing, and goes on for a moment after it, so a pause between
/// two words doesn't chop them. In between, nothing is sent at all.
/// </summary>
internal sealed class VoiceTalker
{
    /// <summary>Takes one piece that is to be sent. The sound is only good until the next one.</summary>
    public delegate void Sender(short[] sound, byte flags);

    // In decibels, where 0 is the loudest a microphone can give.
    private static float OpenAbove = 10f, StayAbove = 5f;         // Over the room.
    private static float HeldOpenAbove = 6f, HeldStayAbove = 3f;  // With a hand on the ear, when you do mean to talk.
    private static float EchoExtra = 9f;                          // While a friend's voice plays, which it may hear too.
    private static float NeverBelow = -58f, QuietestRoom = -75f;
    private static float RoomRises = 0.03f, RoomRisesInTalk = 0.04f, RoomFalls = 0.3f; // For each piece.
    private static float Loudness = -21f, MostLouder = 20f, MostQuieter = -8f, GainFollows = 0.05f;
    private static int StayFor = 20, StayForHeld = 40, AfterLettingGo = 8; // In pieces of 20 ms.

    private const int Before = 2;    // How many pieces are kept.
    private const int Learning = 15; // How many it takes to know a new room.
    private const float Rumble = 0.955f; // Takes away what is below about 120 Hz.

    private readonly short[][] _before = { new short[VoiceCodec.Samples], new short[VoiceCodec.Samples] };
    private int _kept, _next, _quietFor, _letGoFor, _learnt;
    private float _speech = -30f, _gain = 1f;
    private float _lastIn, _lastOut;

    /// <summary>Whether what comes in now is sent.</summary>
    public bool Talking { get; private set; }

    /// <summary>How loud the last piece was, in decibels.</summary>
    public float Level { get; private set; } = -90f;

    /// <summary>How loud the room is, in decibels.</summary>
    public float Room { get; private set; } = -50f;

    /// <summary>The microphone was off for a while. The room is still the same.</summary>
    public void Restart()
    {
        Talking = false;
        _kept = 0;
        _lastIn = _lastOut = 0f;
    }

    /// <param name="sound">One piece from the microphone, from -1 to 1. It is changed.</param>
    /// <param name="wanted">Whether anything may be sent now: always with an open microphone, or while it is held.</param>
    /// <param name="held">Whether the player holds a key or a hand to the ear for it.</param>
    /// <param name="echo">Whether a friend can be heard right now.</param>
    public void Take(float[] sound, bool wanted, bool held, bool echo, Sender send)
    {
        TakeRumbleAway(sound);
        Level = LevelOf(sound);
        LearnTheRoom();
        float extra = echo && !held ? EchoExtra : 0f;
        // Who holds it and speaks at once would be taken for the room.
        float room = held && _learnt < Learning ? QuietestRoom : Room;
        bool startsNow = Level > Math.Max(room + (held ? HeldOpenAbove : OpenAbove), NeverBelow) + extra;
        bool goesOn = Level > Math.Max(room + (held ? HeldStayAbove : StayAbove), NeverBelow) + extra;

        if (Talking)
        {
            _quietFor = goesOn ? 0 : _quietFor + 1;
            _letGoFor = wanted ? 0 : _letGoFor + 1; // A hand often leaves the ear just before the last word is over.
            bool ends = _quietFor >= (held ? StayForHeld : StayFor) || _letGoFor >= AfterLettingGo;
            send(Finish(sound, goesOn), ends ? VoicePacket.End : (byte)0);
            Talking = !ends;
            _kept = 0; // What was sent isn't sent again.
        }
        else if (wanted && startsNow && (held || _learnt >= Learning))
        {
            byte flags = VoicePacket.Start;
            for (; _kept > 0; _kept--)
            {
                send(_before[(_next + Before - _kept) % Before], flags);
                flags = 0;
            }
            send(Finish(sound, true), flags);
            Talking = true;
            _quietFor = _letGoFor = 0;
        }
        else
        {
            Finish(sound, false);
            _kept = Math.Min(Before, _kept + 1);
        }
    }

    // It goes down at once when it gets quieter, and up only slowly, as talking is also "louder". A noise that stays, such
    // as a fan that starts, is part of the room after a while.
    private void LearnTheRoom()
    {
        if (_learnt < Learning)
        {
            Room = _learnt++ == 0 ? Level : Math.Min(Room + 1f, Level);
        }
        else if (Level < Room)
        {
            Room += (Level - Room) * RoomFalls;
        }
        else
        {
            Room += Talking ? RoomRisesInTalk : RoomRises;
        }
        Room = Math.Max(Room, QuietestRoom);
    }

    private void TakeRumbleAway(float[] sound)
    {
        for (int i = 0; i < sound.Length; i++)
        {
            float x = sound[i];
            _lastOut = Rumble * (_lastOut + x - _lastIn);
            _lastIn = x;
            sound[i] = _lastOut;
        }
    }

    /// <summary>Makes it louder or quieter, and keeps it in the row of the last pieces.</summary>
    private short[] Finish(float[] sound, bool speech)
    {
        if (speech)
        {
            _speech += (Level - _speech) * GainFollows;
        }
        float from = _gain;
        _gain = (float)Math.Pow(10, Math.Max(MostQuieter, Math.Min(MostLouder, Loudness - _speech)) / 20);
        short[] piece = _before[_next];
        _next = (_next + 1) % Before;
        for (int i = 0; i < sound.Length; i++)
        {
            float loud = sound[i] * (from + (_gain - from) * i / sound.Length);
            piece[i] = VoiceSound.Whole(Soften(loud) * short.MaxValue);
        }
        return piece;
    }

    /// <summary>Bends what is too loud, instead of cutting it off, which crackles.</summary>
    internal static float Soften(float x)
    {
        const float from = 0.7f;
        float size = Math.Abs(x);
        return size <= from ? x : Math.Sign(x) * (from + (1f - from) * (float)Math.Tanh((size - from) / (1f - from)));
    }

    internal static float LevelOf(float[] sound)
    {
        double sum = 0;
        foreach (float x in sound)
        {
            sum += x * x;
        }
        return (float)(10 * Math.Log10(sum / sound.Length + 1e-9));
    }
}
