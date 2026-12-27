using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace HundoBuddy;

/// <summary>What a key of the radio does in another program.</summary>
internal enum PcKey : byte { None, Play, Pause, Next, Back }

/// <summary>What the last look at the other programs found. Never changed once it is there.</summary>
internal sealed class PcLook
{
    public static readonly PcLook Nothing = new();

    public PcPlayer[] All = Array.Empty<PcPlayer>();

    /// <summary>False until the first look is done.</summary>
    public bool IsDone;

    /// <summary>Windows has no such thing, or refuses it. It is tried again now and then.</summary>
    public bool IsRefused;

    /// <summary>Spotify could be started: it is installed and doesn't run.</summary>
    public bool CanOpenSpotify;
}

/// <summary>
/// The other programs on this PC that play music, through what Windows shows beside its volume (the media sessions of
/// Windows 10 1809 and later): which there are, what one of them plays, and its keys for play, pause, next and back.
///
/// The game's Mono knows nothing of WinRT, but that is only COM with other names, so it is called by hand. All of it on
/// a thread of its own that only lives while the radio stands there. The game reads what it left the last time.
/// </summary>
internal sealed unsafe class MediaSessions
{
    private const string ManagerName = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";

    // Milliseconds. How often it looks, also right after a key, and how long it waits for another program's answer.
    private const int LookEvery = 500, LookSoon = 120, SoonFor = 2500, AnswerIn = 400, ManagerIn = 2000, TryAgain = 5000, SpotifyEvery = 2000;
    private const int AloneFor = 10000; // Nobody has read what it found for so long: the game hangs, or this was forgotten.
    private const int LongestText = 200, SlowFor = 20; // Letters, looks.

    // The places in the tables of the objects. The first six are the same in all of WinRT.
    private const int IsPlaying = 4, Completed = 1;

    private static readonly Guid Statics = new("2050C4EE-11A0-57DE-AED7-C97C70338245"), AsyncInfo = new("00000036-0000-0000-C000-000000000046");

    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(IntPtr name, Guid* iid, IntPtr* factory);

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string text, int length, out IntPtr made);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr text);

    [DllImport("combase.dll")]
    private static extern char* WindowsGetStringRawBuffer(IntPtr text, out uint length);

    private struct Order
    {
        public PcKey Key;
        public PcPlayer Whom;
    }

    private readonly AutoResetEvent _wake = new(false);
    private readonly Queue<Order> _orders = new();
    private readonly Dictionary<string, int> _slow = new(); // Programs that didn't answer, and for how many looks they aren't asked again.
    private volatile PcLook _now = PcLook.Nothing;
    private volatile string _reads;
    private volatile bool _over, _hasEnded;
    private volatile int _readAt = Environment.TickCount;
    private bool _isSpotifyThere, _canOpenSpotify, _isInstalled;

    public MediaSessions()
    {
        new Thread(Work) { IsBackground = true, Name = "HundoBuddy music", Priority = ThreadPriority.BelowNormal }.Start();
    }

    /// <summary>What there is now. Never null. Read it every frame: it ends when nobody does.</summary>
    public PcLook Now
    {
        get
        {
            _readAt = Environment.TickCount;
            return _now;
        }
    }

    /// <summary>It doesn't look any more, for whatever reason. For more there has to be a new one.</summary>
    public bool HasEnded => _hasEnded;

    /// <summary>Whose title and artist it asks for. Nobody else's are read.</summary>
    public void Read(string app)
    {
        if (_reads != app)
        {
            _reads = app;
            _wake.Set();
        }
    }

    /// <summary>Presses a key in a program.</summary>
    public void Press(PcKey key, PcPlayer whom)
    {
        lock (_orders)
        {
            _orders.Enqueue(new Order { Key = key, Whom = whom });
        }
        _wake.Set();
    }

    /// <summary>No more looking. It ends by itself after what it is doing.</summary>
    public void Close()
    {
        _over = true;
        _wake.Set();
    }

    // ---------- On its own thread ----------

    private void Work()
    {
        IntPtr manager = IntPtr.Zero;
        bool hasCom = false;
        try
        {
            hasCom = Com.BeginThread();
            _isInstalled = PcPrograms.OnlyOne == null && SpotifyProgram.IsInstalled();
            var clock = Stopwatch.StartNew();
            long spotifyAt = 0, soonUntil = 0, managerAt = 0;
            while (!_over && unchecked(Environment.TickCount - _readAt) < AloneFor)
            {
                long now = clock.ElapsedMilliseconds;
                if (manager == IntPtr.Zero && now >= managerAt)
                {
                    manager = Manager();
                    managerAt = now + TryAgain;
                }
                if (now >= spotifyAt)
                {
                    spotifyAt = now + SpotifyEvery;
                    _isSpotifyThere = _isInstalled && !Array.Exists(_now.All, one => PcPrograms.IsSpotify(one.App) && !one.IsMute)
                        && SpotifyProgram.WindowOf(PcPrograms.Spotify) != IntPtr.Zero;
                    _canOpenSpotify = _isInstalled && !_isSpotifyThere;
                }
                if (Look(manager, out bool isLost))
                {
                    soonUntil = clock.ElapsedMilliseconds + SoonFor; // It takes the program a moment, and you wait to see it.
                }
                if (isLost)
                {
                    Com.Free(ref manager);
                }
                _wake.WaitOne(clock.ElapsedMilliseconds < soonUntil ? LookSoon : LookEvery);
            }
        }
        catch (Exception)
        {
            _now = new PcLook { IsDone = true, IsRefused = true }; // An older Windows without some of it. The radio says so.
        }
        finally
        {
            _hasEnded = true;
            Com.Free(ref manager);
            if (hasCom)
            {
                Com.EndThread();
            }
        }
    }

    private static IntPtr Manager()
    {
        IntPtr factory = IntPtr.Zero, manager = IntPtr.Zero;
        if (WindowsCreateString(ManagerName, ManagerName.Length, out IntPtr name) >= 0)
        {
            Guid iid = Statics;
            if (RoGetActivationFactory(name, &iid, &factory) >= 0)
            {
                manager = Wait(Com.Get(factory, 6), ManagerIn);
            }
            WindowsDeleteString(name);
        }
        Com.Free(ref factory);
        return manager;
    }

    /// <summary>Passes on the keys, and then sees who is there and what the wanted one plays.</summary>
    /// <returns>Whether a key was pressed.</returns>
    private bool Look(IntPtr manager, out bool isLost)
    {
        PcPlayer[] before = _now.All;
        var found = new List<PcPlayer>(before.Length + 1);
        var sessions = new List<IntPtr>();
        bool hasPressed = false;
        IntPtr list = Com.Get(manager, 7);
        isLost = list == IntPtr.Zero;
        try
        {
            uint count = 0;
            if (!isLost)
            {
                isLost = ((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)Com.At(list, 7))(list, &count) < 0;
            }
            for (uint i = 0; i < count; i++)
            {
                IntPtr session = IntPtr.Zero;
                if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Com.At(list, 6))(list, i, &session) >= 0 && session != IntPtr.Zero)
                {
                    PcPlayer one = StateOf(session);
                    if (PcPrograms.OnlyOne != null && one.App != PcPrograms.OnlyOne)
                    {
                        Com.Free(ref session);
                        continue;
                    }
                    sessions.Add(session);
                    found.Add(one);
                }
            }
            if (_isSpotifyThere && !found.Exists(one => PcPrograms.IsSpotify(one.App)))
            {
                found.Add(Array.Find(before, one => one.IsMute) ?? new PcPlayer { App = PcPrograms.Spotify, IsMute = true });
            }
            while (TryOrder(out Order order))
            {
                Obey(order, sessions, found);
                hasPressed = true;
            }
            for (int i = 0; i < sessions.Count; i++)
            {
                found[i] = _reads != null && PcPrograms.IsSame(found[i].App, _reads) ? Asked(sessions[i], found[i], before) : Known(found[i], before);
            }
        }
        finally
        {
            for (int i = 0; i < sessions.Count; i++)
            {
                IntPtr session = sessions[i];
                Com.Free(ref session);
            }
            Com.Free(ref list);
        }
        _now = new PcLook
        {
            IsDone = true, IsRefused = isLost, CanOpenSpotify = _canOpenSpotify && !found.Exists(one => PcPrograms.IsSpotify(one.App)),
            All = Array.TrueForAll(before, one => found.Contains(one)) && before.Length == found.Count ? before : found.ToArray(),
        };
        return hasPressed;
    }

    private bool TryOrder(out Order order)
    {
        lock (_orders)
        {
            bool any = _orders.Count > 0;
            order = any ? _orders.Dequeue() : default;
            return any;
        }
    }

    private static void Obey(Order order, List<IntPtr> sessions, List<PcPlayer> found)
    {
        if (order.Whom.IsMute)
        {
            if (order.Key != PcKey.Pause) // It is silent. The key would start it.
            {
                SpotifyProgram.PressPlay(order.Whom.App);
            }
            return;
        }
        // Two windows of a browser with different users can have the same name. Then it is the one that sounds, or is to.
        int at = found.FindIndex(one => one.App == order.Whom.App && !one.IsMute && one.Plays != (order.Key == PcKey.Play));
        at = at >= 0 ? at : found.FindIndex(one => one.App == order.Whom.App && !one.IsMute);
        if (at < 0)
        {
            return;
        }
        int slot = order.Key switch { PcKey.Play => 10, PcKey.Pause => 11, PcKey.Next => 16, _ => 17 };
        IntPtr doing = Com.Get(sessions[at], slot);
        IsDone(doing, AnswerIn);
        Com.Free(ref doing);
    }

    /// <summary>Who it is and whether it plays. Nothing about what.</summary>
    private static PcPlayer StateOf(IntPtr session)
    {
        var one = new PcPlayer { App = Text(session, 6, null) };
        IntPtr info = Com.Get(session, 9);
        if (info != IntPtr.Zero)
        {
            int state = 0;
            ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Com.At(info, 7))(info, &state);
            one.Plays = state == IsPlaying;
            IntPtr rate = Com.Get(info, 10);
            double speed = 1;
            if (rate != IntPtr.Zero && ((delegate* unmanaged[Stdcall]<IntPtr, double*, int>)Com.At(rate, 6))(rate, &speed) >= 0)
            {
                one.Speed = speed;
            }
            Com.Free(ref rate);
            Com.Free(ref info);
        }
        return one;
    }

    /// <summary>The same object as before while nothing has changed, so that nobody has to compare.</summary>
    private static PcPlayer Known(PcPlayer one, PcPlayer[] before) => Array.Find(before, was => was.IsSame(one)) ?? one;

    /// <summary>The same with what it plays.</summary>
    private PcPlayer Asked(IntPtr session, PcPlayer one, PcPlayer[] before)
    {
        PcPlayer was = Array.Find(before, other => other.App == one.App);
        IntPtr line = Com.Get(session, 8);
        if (line != IntPtr.Zero)
        {
            long begins = Long(line, 6);
            one.Length = Math.Max(0, (Long(line, 7) - begins) * 1e-7);
            one.At = Math.Max(0, (Long(line, 10) - begins) * 1e-7);
            one.SaidAt = Math.Max(0, Long(line, 11));
            Com.Free(ref line);
        }
        _slow.TryGetValue(one.App, out int waits);
        IntPtr about = waits > 0 ? IntPtr.Zero : Wait(Com.Get(session, 7), AnswerIn);
        if (about != IntPtr.Zero)
        {
            one.Title = Text(about, 6, was?.Title);
            one.Artist = Text(about, 9, was?.Artist);
            Com.Free(ref about);
        }
        else
        {
            _slow[one.App] = waits > 0 ? waits - 1 : SlowFor; // It hangs. Keys are more important than its title.
            one.Title = was?.Title ?? "";
            one.Artist = was?.Artist ?? "";
        }
        return Known(one, before);
    }

    // ---------- WinRT by hand ----------

    private static long Long(IntPtr obj, int slot)
    {
        long got = 0;
        return ((delegate* unmanaged[Stdcall]<IntPtr, long*, int>)Com.At(obj, slot))(obj, &got) >= 0 ? got : 0;
    }

    /// <param name="was">What it was the last time. Given back when it is the same, so that nothing new is made.</param>
    private static string Text(IntPtr obj, int slot, string was)
    {
        IntPtr text = Com.Get(obj, slot);
        if (text == IntPtr.Zero)
        {
            return ""; // That is how WinRT writes an empty one.
        }
        char* letters = WindowsGetStringRawBuffer(text, out uint count);
        int length = (int)Math.Min(count, LongestText);
        bool isSame = was != null && was.Length == length;
        for (int i = 0; isSame && i < length; i++)
        {
            isSame = was[i] == letters[i];
        }
        string made = isSame ? was : new string(letters, 0, length);
        WindowsDeleteString(text);
        return made;
    }

    /// <summary>Waits until it is done, or gives it up.</summary>
    private static bool IsDone(IntPtr doing, int milliseconds)
    {
        IntPtr info = Com.Ask(doing, AsyncInfo);
        if (info == IntPtr.Zero)
        {
            return false;
        }
        int state = 0;
        var clock = Stopwatch.StartNew();
        while (((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Com.At(info, 7))(info, &state) >= 0 && state == 0
            && clock.ElapsedMilliseconds < milliseconds)
        {
            Thread.Sleep(1);
        }
        if (state == 0)
        {
            ((delegate* unmanaged[Stdcall]<IntPtr, int>)Com.At(info, 9))(info); // Cancel.
        }
        Com.Free(ref info);
        return state == Completed;
    }

    private static IntPtr Wait(IntPtr doing, int milliseconds)
    {
        IntPtr got = IsDone(doing, milliseconds) ? Com.Get(doing, 8) : IntPtr.Zero;
        Com.Free(ref doing);
        return got;
    }
}
