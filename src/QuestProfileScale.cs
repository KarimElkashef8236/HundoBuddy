using System;

namespace HundoBuddy;

/// <summary>
/// How large the picture is drawn, going by how long the graphics card needs for it. Plain numbers, for testing.
///
/// A headset only shows whole pictures: one that takes a little longer than there is time for waits for the next turn, and
/// the rate is halved. So when the graphics card needs more than nine tenths of the time twice in a row, the picture is
/// drawn one step smaller. After five calm minutes it goes one step up again.
///
/// Where not even the smallest picture would be ready in time, a small one is only blurred and nothing is gained. There
/// the time of two pictures is what counts, or of three.
///
/// It only says what it wants. Making the picture larger or smaller takes a moment, so that is done when it is dark.
/// </summary>
internal sealed class QuestProfileScale
{
    /// <summary>Shares of the size that SteamVR asks for.</summary>
    internal const float Lowest = 0.70f, First = 0.85f, Step = 0.05f;

    /// <summary>Shares of the time there is, and how many looks in a row it takes. One look is half a minute.</summary>
    internal const float TooMuch = 0.90f, Calm = 0.65f;
    internal const int Twice = 2, CalmLooks = 10;

    private const int MostTurns = 4;
    private const int TryAgain = 40; // Looks. By then you are somewhere else. If it is in vain again, twice as long.
    private const float Tiny = 0.001f;

    private float _own = 1f, _frame;
    private int _over, _under, _calm;
    private int _goal;          // For which rate the picture was last made smaller, as in Turns.
    private int _least, _patience; // Fewer turns than this were tried in vain, and for how many looks that counts.
    private int _lastPatience;
    private bool _hasBegun;     // Before the first size is there, nothing is judged.

    /// <summary>The size that the picture has now.</summary>
    public float Now { get; private set; } = 1f;

    /// <summary>The size that it should get at the next dark moment.</summary>
    public float Wanted { get; private set; } = 1f;

    public bool IsWaiting => Math.Abs(Wanted - Now) > Tiny;

    /// <param name="own">The player's own size. It is never exceeded.</param>
    public void Start(float own)
    {
        _own = own;
        Now = own;
        Wanted = Math.Min(own, First);
        _frame = 0f;
        _hasBegun = !IsWaiting;
    }

    /// <summary>The picture has the wanted size now.</summary>
    public void Done()
    {
        if (Wanted > Now)
        {
            _goal = 0;
        }
        Now = Wanted;
        _hasBegun = true;
        _over = _under = _calm = 0;
    }

    /// <summary>Half a minute is over.</summary>
    /// <param name="gpu">What the graphics card usually needed for a picture. Milliseconds.</param>
    /// <param name="frame">The time from one picture of the headset to the next. Milliseconds.</param>
    public void See(float gpu, float frame)
    {
        if (!_hasBegun || gpu <= 0f || frame <= 0f)
        {
            return;
        }
        if (Math.Abs(frame - _frame) > 0.1f)
        {
            _frame = frame; // Another rate was chosen in the headset, so everything begins anew.
            _over = _under = _calm = _goal = _least = _lastPatience = 0;
        }
        if (_least > 0 && --_patience < 0)
        {
            _least = 0;
        }
        int turns = Turns(gpu);
        float share = gpu / (frame * turns);
        _over = share > TooMuch ? _over + 1 : 0;
        _under = share > TooMuch ? 0 : _under + 1;
        _calm = share < Calm ? _calm + 1 : 0;
        if (_goal > 0 && turns > _goal)
        {
            InVain(turns); // Smaller, and still too far away: less of the time goes into the size than was hoped.
        }
        if (Wanted < Now - Tiny && _under >= Twice)
        {
            Wanted = Now; // It was only heavy for a while, and it never got dark.
        }
        else if (Wanted > Now + Tiny && _calm == 0)
        {
            Wanted = Now;
        }
        else if (_over >= Twice)
        {
            _over = 0;
            if (Now > Lowest + Tiny)
            {
                _goal = turns;
                Wanted = Math.Max(Lowest, Below(Now));
            }
            else if (share > 1f)
            {
                InVain(turns + 1);
            }
        }
        else if (_calm >= CalmLooks)
        {
            _calm = 0;
            Wanted = Math.Max(Now, Math.Min(Above(Now), Math.Min(_own, turns > 1 ? First : 1f)));
        }
    }

    /// <summary>How many turns of the headset one picture may take, at best: 1 for the full rate, 2 for half of it.</summary>
    private int Turns(float gpu)
    {
        // As if all of the time went into the size. Less than that it can't become.
        float ratio = Math.Min(1f, Lowest / Now), best = gpu * ratio * ratio;
        int turns = 1;
        // What was tried in vain only counts again when the picture is ready in time as it is.
        while (turns < MostTurns && (best > _frame * turns || (turns < _least && gpu > _frame * turns * TooMuch)))
        {
            turns++;
        }
        return turns;
    }

    private void InVain(int turns)
    {
        _least = turns;
        _goal = 0;
        _patience = _lastPatience = _lastPatience == 0 ? TryAgain : _lastPatience * 2;
    }

    // The steps are round numbers, also when the player's own size isn't.
    private static float Below(float size) => (float)Math.Round(Math.Ceiling((size - Tiny) / Step - 1.0) * Step, 2);

    private static float Above(float size) => (float)Math.Round(Math.Floor((size + Tiny) / Step + 1.0) * Step, 2);
}
