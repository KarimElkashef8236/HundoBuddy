using System;
using System.Threading.Tasks;
using HundoBuddy.Art;

namespace HundoBuddy.Pool;

internal enum PoolNote : byte
{
    /// <summary>Ball on ball. Speed along the line between them.</summary>
    Ball,
    /// <summary>The cue meets the white ball. Speed of the cue.</summary>
    Tip,
    /// <summary>It slips off. Speed of the cue.</summary>
    Miscue,
    /// <summary>Ball on cushion. Speed straight into it.</summary>
    Cushion,
    /// <summary>Into a pocket of leather or net. Speed of the ball.</summary>
    Pocket,
    /// <summary>Into a pocket and down a gully inside the table, 2.2 s in all. Speed of the ball.</summary>
    Gully,
    /// <summary>A ball rolls. This one goes round and round: see PoolBank.Rolling.</summary>
    Roll,
    /// <summary>The balls are pushed together in the triangle. Any speed.</summary>
    Rack,
}

/// <summary>Which sound to play, and how.</summary>
internal struct PoolSound
{
    /// <summary>Its number in the bank.</summary>
    public int Number;
    /// <summary>For the channel. 1 is the hardest break.</summary>
    public float Loud, Pitch;
}

/// <summary>
/// The sounds of the pool table, each for a few speeds and in a few versions, made once on another thread. This doesn't
/// play them. Whoever does asks like this:
///
///   PoolBank.Want();                                       when somebody comes near a table
///   if (PoolBank.IsReady) sounds[i] = EffectsGroup.Hand(system, PoolBank.Packed(i), PoolBank.Rate, near, far, PoolBank.Loops(i));
///                                                          a few of the PoolBank.Count sounds in each frame
///   PoolSound one = PoolBank.Pick(PoolNote.Ball, speed);   for each touch
///   if (EffectsGroup.TryBegin(sounds[one.Number], out Channel channel)) ...
///                                                          setVolume(one.Loud * EffectsGroup.Loudness), setPitch(one.Pitch), and
///                                                          the place, the delay and the priority like TennisSound.Start
///
/// Chalk on the tip and the cue going into its rack are recorded: SoundStock.Play(SoundStock.Chalk, place), CueIn, CueOut.
///
/// Really the hardest click is 34 dB louder than one of 0.25 m/s. With that one would hear either nothing of the soft ones
/// or be hurt by a break, so it is squeezed to 20 dB here: 4 dB for each doubling of the speed.
/// </summary>
internal static class PoolBank
{
    internal const int Rate = SoundMaking.Rate;

    private sealed class Set
    {
        public int First, Versions;
        public double[] Speeds;
        public double Loud;     // dB against ball on ball at the same speed.
        public int[] Last;      // The version that was heard last, for each speed.
        public Func<int, uint, SoundFile, float[]> Make;
    }

    // Not constants, so they can be tried out while the game runs.
    private static double _loudest = 8.0, _squeezed = 4.0 / 6.02; // Metres a second. And how much of a doubling is left.
    private static double _wanders = 0.02;
    private static double _rollLoudest = 3.0, _rollLoud = 0.30;

    private const double Level = 0.05;  // How loud each is stored, as SoundMaking.Loudness has it.
    private const double Highest = 0.89;

    private static readonly Set[] Sets = MakeSets();
    private static readonly Random Chance = new();
    private static Task<byte[][]> _making;

    /// <summary>How many sounds there are.</summary>
    public static int Count { get; private set; }

    public static bool IsReady => _making is { Status: TaskStatus.RanToCompletion };

    /// <summary>Why there are none, or null.</summary>
    public static Exception Failure => _making?.Exception?.InnerException;

    /// <summary>Begins to make them, if nobody has yet. Takes about a second on another thread.</summary>
    public static void Want() => _making ??= Task.Run(() => MakeAll(Recorded()));

    private static SoundFile Recorded()
    {
        try
        {
            return SoundStock.Reading().Result;
        }
        catch (Exception)
        {
            return null; // SoundStock says so in the log.
        }
    }

    /// <summary>One sound, one ear, 16 bits. Only when they are ready.</summary>
    public static byte[] Packed(int number) => _making.Result[number];

    /// <summary>Whether it has to be played round and round.</summary>
    public static bool Loops(int number) => number == Sets[(int)PoolNote.Roll].First;

    /// <summary>Which of its versions, how loud and how high. Makes no garbage. Only on the game's thread.</summary>
    /// <param name="speed">Metres a second, see PoolNote.</param>
    /// <param name="radius">Of the balls. Smaller ones sound higher.</param>
    public static PoolSound Pick(PoolNote note, double speed, double radius = PoolNotes.PoolBall)
    {
        Set set = Sets[(int)note];
        int step = Nearest(set.Speeds, speed);
        set.Last[step] = SoundStock.Another(set.Last[step], set.Versions, Chance.NextDouble());
        double pitch = 1.0 + _wanders * (2.0 * Chance.NextDouble() - 1.0);
        return new PoolSound
        {
            Number = set.First + step * set.Versions + set.Last[step],
            Loud = (float)(set.Speeds.Length > 1 ? Loud(speed) * SoundMaking.Times(set.Loud) : SoundMaking.Times(set.Loud)),
            Pitch = (float)(note == PoolNote.Ball ? pitch * PoolNotes.PoolBall / radius : pitch),
        };
    }

    /// <summary>
    /// How the murmur of a rolling ball is played now: ask every frame, for each table once, and set the channel to it. 0
    /// when nothing rolls.
    /// </summary>
    /// <param name="speed">Of the fastest ball that rolls, metres a second.</param>
    public static PoolSound Rolling(double speed)
    {
        double share = speed > 0.0 ? Math.Min(1.0, speed / _rollLoudest) : 0.0; // 0 too for what isn't a number.
        return new PoolSound { Number = Sets[(int)PoolNote.Roll].First, Loud = (float)(_rollLoud * share), Pitch = (float)(0.75 + 0.6 * Math.Sqrt(share)) };
    }

    /// <summary>0 to 1.</summary>
    internal static double Loud(double speed) => speed > 0.0 ? Math.Pow(Math.Min(1.0, speed / _loudest), _squeezed) : 0.0;

    private static int Nearest(double[] speeds, double speed)
    {
        int best = 0;
        for (int i = 1; i < speeds.Length; i++)
        {
            best = speed * speed > speeds[i] * speeds[i - 1] ? i : best; // Twice as fast is as far as half as fast.
        }
        return best;
    }

    private static Set[] MakeSets()
    {
        double[] balls = { 0.25, 0.5, 1.0, 2.0, 4.0, 8.0 }, tips = { 0.5, 1.2, 3.0, 7.0 }, slips = { 1.5, 5.0 }, rails = { 0.4, 1.0, 2.5, 6.0 },
            pockets = { 0.5, 1.5, 4.0 }, any = { 1.0 };
        var sets = new Set[Enum.GetValues(typeof(PoolNote)).Length];
        void Have(PoolNote note, double[] speeds, int versions, double loud, Func<int, uint, SoundFile, float[]> make)
        {
            var last = new int[speeds.Length];
            for (int i = 0; i < last.Length; i++)
            {
                last[i] = -1;
            }
            sets[(int)note] = new Set { First = Count, Versions = versions, Speeds = speeds, Loud = loud, Last = last, Make = make };
            Count += speeds.Length * versions;
        }
        Have(PoolNote.Ball, balls, 2, 0, (step, seed, _) => PoolNotes.BallHit(balls[step], seed));
        Have(PoolNote.Tip, tips, 2, -2, (step, seed, _) => PoolNotes.TipHit(tips[step], false, seed));
        Have(PoolNote.Miscue, slips, 2, 2, (step, seed, _) => PoolNotes.TipHit(slips[step], true, seed));
        Have(PoolNote.Cushion, rails, 2, -5, (step, seed, _) => PoolNotes.Cushion(rails[step], seed));
        Have(PoolNote.Pocket, pockets, 2, 0, (step, seed, file) => PoolNotes.Pocket(pockets[step], file?.Find(SoundStock.Leather)?.Versions[0], seed));
        Have(PoolNote.Gully, any, 2, -7, (_, seed, file) => PoolNotes.Gully(1.85, file?.Find(SoundStock.Tube)?.Versions, seed));
        Have(PoolNote.Roll, any, 1, 0, (_, seed, _) => PoolNotes.Roll(seed));
        Have(PoolNote.Rack, any, 2, -9, (_, seed, _) => PoolNotes.Rack(seed));
        return sets;
    }

    /// <param name="file">The recorded parts, or null: then it goes without them.</param>
    internal static byte[][] MakeAll(SoundFile file)
    {
        var all = new byte[Count][];
        foreach (Set set in Sets)
        {
            for (int i = 0; i < set.Speeds.Length * set.Versions; i++)
            {
                all[set.First + i] = EffectsGroup.Packed(Even(set.Make(i / set.Versions, 7919u * (uint)(set.First + i + 3), file)));
            }
        }
        return all;
    }

    /// <summary>All equally loud. How loud one is heard is said by Pick.</summary>
    private static float[] Even(float[] samples)
    {
        double loud = SoundMaking.Loudness(Array.ConvertAll(samples, one => (double)one), out double tip), by = Math.Min(Level / loud, Highest / tip);
        return Array.ConvertAll(samples, one => (float)(one * by));
    }
}
