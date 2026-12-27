using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace HundoBuddy;

/// <summary>
/// Turns another program louder and quieter, as if it stood in the ship: the music that the ship's radio plays with the
/// player's own Spotify or browser.
///
/// It turns the channels of the program's sound, all alike. The slider in Windows' mixer is another thing and stays yours.
/// But Windows remembers the channels of every program for ever and shows them nowhere, so a program that is left quiet
/// would be quiet for good, and nobody would know why. So what they were is written down before the first change (see
/// LoudnessNotes). It is given back when the radio stops, when the game ends or hangs, and after a crash as soon as the
/// game runs again and the program has sound. Should even that note be lost, the numbers themselves say that they are
/// ours. And it never goes below a quarter, so that whatever goes wrong, it stays something you can hear.
///
/// All of it on a thread of its own, because each step waits for Windows.
/// </summary>
internal sealed class PlayerLoudness
{
    /// <summary>The least there ever is of a program's own loudness.</summary>
    internal const float Least = 0.25f;

    internal const double SilentFor = 10; // Seconds without a word from the game. Then it hangs, and everything is given back.

    // Seconds. Windows mixes in pieces of 10 ms, and each change is a step, so many small ones are heard as a slope.
    private const double StepEvery = 0.01, LookEvery = 2, LookSoon = 0.25, SoonFor = 10, LookLater = 15, AfterTrouble = 5;
    private const float Settle = 0.35f, Near = 0.0005f;

    private sealed class One
    {
        public ISoundSession Session;
        public float[] Was;
        public float Loud = 1f; // Its share of that now.
    }

    private readonly Func<List<ISoundSession>> _find;
    private readonly Func<LoudnessNotes> _open;
    private readonly List<One> _held = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEvent _done = new(false);
    private readonly Func<double> _clock;
    private readonly bool _isByHand;
    private readonly object _gate = new();

    private Thread _thread;
    private volatile string _app;
    private volatile float _loud = 1f;
    private volatile bool _over, _isFound;
    private volatile string _trouble;
    private double _saidAt;

    // Only for its own thread.
    private LoudnessNotes _notes;
    private string _holds;
    private double _now, _lookAt, _soonUntil;
    private bool _areOthers;

    /// <param name="find">Everything that has sound.</param>
    /// <param name="open">Makes the notes. Asked on its own thread, because that reads the disk.</param>
    /// <param name="clock">Seconds, for the tests. With one of their own there is no thread, and they call Step.</param>
    public PlayerLoudness(Func<List<ISoundSession>> find, Func<LoudnessNotes> open, Func<double> clock = null)
    {
        _find = find;
        _open = open;
        _isByHand = clock != null;
        Stopwatch watch = Stopwatch.StartNew();
        _clock = clock ?? (() => watch.Elapsed.TotalSeconds);
    }

    /// <summary>The sound of the program that it was told to hold has been found.</summary>
    public bool IsFound => _isFound;

    /// <summary>What went wrong the last time, or null. Without any names or paths in it.</summary>
    public string Trouble => _trouble;

    // ---------- For the game's thread. None of it waits, only Close ----------

    /// <summary>Gives back what a game that was killed left behind. Without anything left behind, no thread is started.</summary>
    public void Mend(string folder)
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                if (LoudnessNotes.AnyIn(folder))
                {
                    Begin();
                }
            }
            catch (Exception)
            {
                // There is no such folder, so there is nothing in it.
            }
        });
    }

    /// <summary>Call it every frame.</summary>
    /// <param name="app">The program, as MediaSessions names it. Null gives everything back.</param>
    /// <param name="loud">Its share of its own loudness.</param>
    public void Hold(string app, float loud)
    {
        double now = _clock();
        bool wasAway = now - Interlocked.Exchange(ref _saidAt, now) > 1; // Then it may have been given back meanwhile.
        loud = Within(loud);
        if (_app == app && (app == null || (Math.Abs(loud - _loud) <= Near && !wasAway)))
        {
            return;
        }
        _loud = loud;
        _app = app;
        if (app != null)
        {
            Begin();
        }
        _wake.Set();
    }

    /// <summary>The game ends: gives everything back, and waits for it, but not for long.</summary>
    public void Close(int milliseconds)
    {
        lock (_gate)
        {
            _over = true;
            if (_thread == null)
            {
                return;
            }
        }
        _wake.Set();
        _done.WaitOne(milliseconds);
    }

    private void Begin()
    {
        lock (_gate)
        {
            if (_thread == null && !_over && !_isByHand)
            {
                _thread = new Thread(Work) { IsBackground = true, Name = "HundoBuddy loudness" };
                _thread.Start();
            }
        }
    }

    // ---------- On its own thread ----------

    private void Work()
    {
        bool hasCom = false;
        try
        {
            hasCom = Com.BeginThread();
            while (!_over)
            {
                double wait = Step(_clock());
                _wake.WaitOne(double.IsInfinity(wait) ? Timeout.Infinite : Math.Max(1, (int)(wait * 1000)));
            }
            GiveBack();
        }
        catch (Exception e)
        {
            _trouble = e.GetType().Name; // Not even the parts of Windows that this needs. Then nothing was turned either.
        }
        finally
        {
            _done.Set();
            if (hasCom)
            {
                Com.EndThread();
            }
        }
    }

    /// <summary>Does what is to be done now.</summary>
    /// <returns>How many seconds it can wait for the next one. It is woken when the game wants something else.</returns>
    internal double Step(double now)
    {
        double passed = Math.Max(0, now - _now);
        _now = now;
        try
        {
            string app = _app;
            if (app != null && now - Volatile.Read(ref _saidAt) > SilentFor)
            {
                app = null;
            }
            if (app != _holds)
            {
                GiveBack();
                _holds = app;
                _lookAt = now;
                _soonUntil = now + SoonFor;
            }
            if (_notes == null)
            {
                LoudnessNotes notes = _open();
                _areOthers = notes.TakeOver();
                _notes = notes;
            }
            if (now >= _lookAt)
            {
                Look();
                bool isSoon = _holds != null && _held.Count == 0 && now < _soonUntil;
                _lookAt = now + (isSoon ? LookSoon : _holds != null ? LookEvery : LookLater);
            }
            bool moves = Turn(1f - (float)Math.Exp(-Math.Min(passed, 0.05) / Settle));
            bool isIdle = _holds == null && _notes.Owed.Count == 0 && !_areOthers;
            return moves ? StepEvery : isIdle ? double.PositiveInfinity : Math.Max(StepEvery, _lookAt - now);
        }
        catch (Exception e)
        {
            _trouble = e.GetType().Name;
            _lookAt = now + AfterTrouble;
            return AfterTrouble;
        }
    }

    private void Look()
    {
        if (_areOthers)
        {
            _areOthers = _notes.TakeOver();
        }
        if (_holds == null && _notes.Owed.Count == 0)
        {
            return;
        }
        List<ISoundSession> all = _find();
        int at = 0;
        try
        {
            for (; at < all.Count; at++)
            {
                ISoundSession session = all[at];
                if (session.Id == null || session.Channels <= 0 || session.IsOver || _held.Exists(one => one.Session.Instance == session.Instance)
                    || !Take(session))
                {
                    session.Free();
                }
            }
        }
        finally
        {
            for (; at < all.Count; at++)
            {
                all[at].Free(); // Something went wrong in the middle.
            }
        }
        for (int i = _held.Count - 1; i >= 0; i--)
        {
            if (_held[i].Session.IsOver)
            {
                Release(i); // You closed the program. It would be quiet the next time you open it.
            }
        }
        _isFound = _held.Count > 0;
        _trouble = null;
    }

    /// <summary>One that has sound now. True when it is kept.</summary>
    private bool Take(ISoundSession session)
    {
        bool isWanted = _holds != null && PcPrograms.IsSoundOf(session.Id, _holds);
        bool isOwed = _notes.Owed.TryGetValue(session.Id, out float[] was);
        if (isOwed && was.Length != session.Channels)
        {
            was = LoudnessOf(session); // The device was set to more or fewer speakers since.
        }
        if (!isWanted)
        {
            if (isOwed && was != null && PutBack(session, was))
            {
                _notes.Paid(session.Id); // Left behind by a game that was killed, or by a device that was unplugged.
            }
            return false;
        }
        if (!isOwed)
        {
            was = LoudnessOf(session);
            if (was != null)
            {
                _notes.Add(session.Id, was); // Before anything is turned. Throws when it can't be written, and then nothing is.
            }
        }
        if (was == null)
        {
            return false;
        }
        _held.Add(new One { Session = session, Was = was, Loud = was[0] > 0f ? Within(session.Get(0) / was[0]) : 1f });
        return true;
    }

    /// <summary>How loud its channels are by themselves. Null when it doesn't say.</summary>
    private static float[] LoudnessOf(ISoundSession session)
    {
        var was = new float[session.Channels];
        bool isOurs = false, isElse = false;
        for (int i = 0; i < was.Length; i++)
        {
            was[i] = session.Get(i);
            if (!(was[i] >= 0f && was[i] <= 1f))
            {
                return null;
            }
            isOurs |= HasMark(was[i]);
            isElse |= was[i] != 0f && !HasMark(was[i]);
        }
        for (int i = 0; isOurs && !isElse && i < was.Length; i++)
        {
            was[i] = 1f; // We turned it down once, and the note about it was lost. As good as every program has them at 1.
        }
        return was;
    }

    private bool Turn(float share)
    {
        bool moves = false;
        float goal = _loud;
        for (int i = _held.Count - 1; i >= 0; i--)
        {
            One one = _held[i];
            if (one.Loud == goal)
            {
                continue;
            }
            one.Loud += (goal - one.Loud) * share;
            one.Loud = Math.Abs(goal - one.Loud) < Near ? goal : one.Loud;
            moves |= one.Loud != goal;
            for (int c = 0; c < one.Was.Length; c++)
            {
                if (!one.Session.Set(c, one.Loud == 1f ? one.Was[c] : Mark(one.Was[c] * one.Loud)))
                {
                    one.Session.Free(); // The device is gone. It stays owed, for when that is there again.
                    _held.RemoveAt(i);
                    break;
                }
            }
        }
        return moves;
    }

    private void GiveBack()
    {
        for (int i = _held.Count - 1; i >= 0; i--)
        {
            Release(i);
        }
        _isFound = false;
    }

    private void Release(int at)
    {
        One one = _held[at];
        _held.RemoveAt(at);
        bool isBack = PutBack(one.Session, one.Was);
        one.Session.Free();
        // The same program can have two of them that are remembered as one.
        if (isBack && !_held.Exists(other => other.Session.Id == one.Session.Id))
        {
            try
            {
                _notes.Paid(one.Session.Id);
            }
            catch (Exception e)
            {
                _trouble = e.GetType().Name; // The note stays, so the next game gives it back once more. That changes nothing.
            }
        }
    }

    private static bool PutBack(ISoundSession session, float[] was)
    {
        bool isBack = true;
        for (int c = 0; c < was.Length; c++)
        {
            isBack &= session.Set(c, was[c]) && session.Get(c) == was[c];
        }
        return isBack;
    }

    // ---------- Numbers ----------

    private static float Within(float loud) => loud >= Least ? Math.Min(loud, 1f) : Least; // Also when it isn't a number.

    private const int MarkBits = 0x3FF, MarkIs = 0x2A5;

    /// <summary>The nearest number that says it is ours. Nobody hears the difference of a ten thousandth.</summary>
    internal static unsafe float Mark(float loud)
    {
        int bits = (*(int*)&loud & ~MarkBits) | MarkIs;
        return loud > 0f ? *(float*)&bits : 0f;
    }

    internal static unsafe bool HasMark(float loud) => (*(int*)&loud & MarkBits) == MarkIs;
}
