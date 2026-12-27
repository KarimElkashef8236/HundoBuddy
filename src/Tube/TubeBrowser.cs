using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HundoBuddy.Tube;

/// <summary>What has become of the browser window.</summary>
internal enum TubeWindowIs : byte
{
    Opening,
    Open,
    /// <summary>There is neither Edge nor Chrome on this PC.</summary>
    NoBrowser,
    /// <summary>Its folder is in use by a browser that somebody else started. Another folder has to do.</summary>
    InUse,
    /// <summary>Windows didn't let it start, or no window came.</summary>
    Failed,
    /// <summary>The player closed it.</summary>
    ClosedByHand,
    /// <summary>It ended without anybody wanting it to.</summary>
    Crashed,
}

/// <param name="pixels">The smaller copies of the picture come right behind it, each half as big, down to one pixel.</param>
/// <param name="count">Bytes, all of them together.</param>
internal delegate void TubePictureUse(IntPtr pixels, int count, int width, int height);

/// <summary>The window with YouTube's player. An interface, so that the tests need no browser.</summary>
internal interface ITubeWindow : IDisposable
{
    TubeWindowIs Is { get; }

    /// <summary>What the page says of its own size, in pixels of the screen.</summary>
    void PageSize(int width, int height);

    /// <summary>Milliseconds from one copy of the picture to the next. 0: none.</summary>
    int PictureEvery { set; }

    /// <summary>Hands over the newest picture, if there is one that wasn't handed over yet.</summary>
    bool TakePicture(TubePictureUse use);
}

/// <summary>
/// A browser window of our own: the Edge that is part of Windows, or else Chrome, without its bars, with a folder of its
/// own, so it has nothing to do with the player's own browser. It belongs to the game: Windows ends it when the game ends,
/// however that happens. That is a "job": everything in it ends when nobody holds it any more, and only the game does.
///
/// It must not take the keyboard from the game. Windows is asked to let nobody come to the front while it opens, and
/// should it have done so all the same, the game is put back once. Then the window goes behind all others.
///
/// Its picture is copied for the screen aboard, whole; only the browser's own title bar is cut off. All of it on a thread
/// of its own, because starting a program and copying a window take many milliseconds.
/// </summary>
internal sealed class TubeBrowser : ITubeWindow
{
    /// <summary>The size of the page, in pixels. What a screen aboard can show, and YouTube chooses its quality by it.</summary>
    internal const int PageWidth = 854, PageHeight = 480;

    /// <summary>For tests: the browser is silent. Set it before the window opens.</summary>
    internal static bool Mute;

    /// <summary>For tests: more for the browser's command line, such as rules that take its internet away.</summary>
    internal static string TestArguments = "";

    // Milliseconds.
    private const int WindowIn = 20000, LooksEvery = 250, LockedFor = 3000, EndsIn = 1500, FitsEvery = 500, SettlesIn = 3000;
    private const int LongestTitleBar = 120, WidestFrame = 40;

    private readonly string _address, _profile;
    private readonly AutoResetEvent _wake = new(false);
    private readonly object _gate = new();
    private readonly StringBuilder _story = new();
    private readonly Stopwatch _since = Stopwatch.StartNew();
    private readonly IntPtr _home; // The window of the game, if that was in front.
    private readonly Thread _thread;

    private volatile bool _over;
    private volatile int _every, _is, _pageWidth, _pageHeight;
    private IntPtr _process, _job, _window;
    private TubePixels _front, _back;
    private bool _isFresh;

    public TubeWindowIs Is => (TubeWindowIs)_is;

    /// <summary>What happened, for the log. Without a name or a path.</summary>
    public string Story
    {
        get
        {
            lock (_story)
            {
                return _story.ToString();
            }
        }
    }

    /// <summary>How many pictures were copied, and the milliseconds each took.</summary>
    internal int Pictures;
    internal double PictureTime, SlowestPicture;

    /// <param name="address">Of TubePage.</param>
    /// <param name="profile">The browser's folder. Made when it isn't there.</param>
    public TubeBrowser(string address, string profile)
    {
        _address = address;
        _profile = profile;
        _home = OwnWindowInFront();
        _thread = new Thread(Run) { IsBackground = true, Name = "HundoBuddy YouTube", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    public int PictureEvery
    {
        set
        {
            if (value != _every)
            {
                bool isMore = _every == 0 || (value != 0 && value < _every);
                _every = value;
                if (isMore)
                {
                    _wake.Set();
                }
            }
        }
    }

    public void PageSize(int width, int height)
    {
        _pageWidth = width;
        _pageHeight = height;
    }

    public bool TakePicture(TubePictureUse use)
    {
        lock (_gate)
        {
            if (!_isFresh)
            {
                return false;
            }
            _isFresh = false;
            use(_front.At, _front.Count, _front.Width, _front.Height);
            return true;
        }
    }

    /// <summary>Closes the window, and ends what is left of it after a moment. Doesn't wait for that.</summary>
    public void Dispose()
    {
        if (_over)
        {
            return;
        }
        _over = true;
        _wake.Set();
        new Thread(End) { IsBackground = true, Name = "HundoBuddy YouTube" }.Start();
    }

    // ---------- Everything from here on is on threads of its own ----------

    private void Run()
    {
        SeeRealPixels();
        try
        {
            if (Start() && FindWindow())
            {
                Watch();
            }
        }
        catch (Exception e)
        {
            Tell(e.GetType().Name);
            _is = (int)TubeWindowIs.Failed;
        }
        Unlock(); // However it went: nobody else may be kept from coming to the front.
    }

    private void Tell(string what)
    {
        lock (_story)
        {
            _story.Append(_since.ElapsedMilliseconds).Append(" ms ").Append(what).Append("; ");
        }
    }

    private bool Start()
    {
        string exe = TubeRules.BrowserIn(File.Exists, Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
            Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetEnvironmentVariable("ProgramFiles"),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if (exe == null)
        {
            _is = (int)TubeWindowIs.NoBrowser;
            return false;
        }
        Directory.CreateDirectory(_profile);
        if (IsInUse(_profile))
        {
            Tell("folder in use");
            _is = (int)TubeWindowIs.InUse;
            return false;
        }
        bool isLocked = _home != IntPtr.Zero && LockSetForegroundWindow(Lock);
        string line = "\"" + exe + "\" " + TubeRules.Arguments(_address, _profile, PageWidth, PageHeight, Mute)
            + (TestArguments.Length > 0 ? " " + TestArguments : "");
        var start = new StartupInfo { Size = Marshal.SizeOf(typeof(StartupInfo)), Flags = UseShowWindow, ShowWindow = ShowNoActivate };
        _job = CreateJobObjectW(IntPtr.Zero, null);
        var limits = new JobLimits { Flags = KillOnJobClose };
        if (_job == IntPtr.Zero || !SetInformationJobObject(_job, ExtendedLimits, ref limits, Marshal.SizeOf(typeof(JobLimits)))
            || !CreateProcessW(exe, new StringBuilder(line), IntPtr.Zero, IntPtr.Zero, false, Suspended, IntPtr.Zero, null, ref start, out ProcessInfo made))
        {
            Tell("not started, " + Marshal.GetLastWin32Error());
            _is = (int)TubeWindowIs.Failed;
            return false;
        }
        _process = made.Process;
        // It is put into the job before it runs its first step, so nothing it starts can get away.
        bool isIn = AssignProcessToJobObject(_job, _process);
        if (isIn)
        {
            ResumeThread(made.Thread);
        }
        else
        {
            Tell("no job, " + Marshal.GetLastWin32Error());
            TerminateProcess(_process, 1);
            _is = (int)TubeWindowIs.Failed;
        }
        CloseHandle(made.Thread);
        Tell(isLocked ? "started, front held" : "started");
        return isIn;
    }

    /// <summary>A browser keeps this file open, for itself alone, as long as it uses the folder.</summary>
    private static bool IsInUse(string profile)
    {
        string file = Path.Combine(profile, "lockfile");
        if (!File.Exists(file))
        {
            return false;
        }
        try
        {
            using FileStream open = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private bool FindWindow()
    {
        IntPtr found = IntPtr.Zero;
        var name = new StringBuilder(64);
        EachWindow look = (window, _) =>
        {
            if (!IsWindowVisible(window) || GetClassNameW(window, name, name.Capacity) == 0
                || !name.ToString().StartsWith("Chrome_WidgetWin", StringComparison.Ordinal) || !IsOurs(window))
            {
                return true;
            }
            found = window;
            return false;
        };
        while (!_over)
        {
            EnumWindows(look, IntPtr.Zero);
            if (found != IntPtr.Zero)
            {
                break;
            }
            bool isGone = Running() == 0;
            if (isGone || _since.ElapsedMilliseconds > WindowIn)
            {
                // One that finds another browser in its folder hands its window over to that one, and ends.
                Tell(isGone ? "ended without a window" : "no window");
                _is = (int)(isGone ? TubeWindowIs.InUse : TubeWindowIs.Failed);
                Unlock();
                return false;
            }
            _wake.WaitOne(20);
        }
        GC.KeepAlive(look);
        if (_over)
        {
            return false;
        }
        _window = found;
        IntPtr front = GetForegroundWindow();
        bool isInFront = front != IntPtr.Zero && IsOurs(front);
        if (isInFront && _home != IntPtr.Zero)
        {
            SetForegroundWindow(_home); // Once. After that it is the player who wants it there.
        }
        SetWindowPos(_window, Bottom, 0, 0, 0, 0, NoSize | NoMove | NoActivate | DontWait);
        Tell(isInFront ? "window, came to the front" : "window");
        _is = (int)TubeWindowIs.Open;
        return true;
    }

    private void Watch()
    {
        long unlockAt = _since.ElapsedMilliseconds + LockedFor, fitAt = 0, pictureAt = 0, settledAt = _since.ElapsedMilliseconds + SettlesIn;
        bool isLocked = _home != IntPtr.Zero;
        using var copy = new WindowCopy();
        while (!_over)
        {
            if (!IsWindow(_window))
            {
                Gone();
                break;
            }
            long now = _since.ElapsedMilliseconds;
            if (isLocked && now >= unlockAt)
            {
                isLocked = false;
                Unlock();
            }
            bool fits = _pageWidth == PageWidth && _pageHeight == PageHeight;
            if (now >= fitAt)
            {
                fitAt = now + FitsEvery;
                Straighten(fits);
            }
            int every = _every;
            if (every > 0 && now >= pictureAt && (fits || now >= settledAt))
            {
                Copy(copy);
                int took = (int)(_since.ElapsedMilliseconds - now);
                pictureAt = now + Math.Max(every, took * 3); // Never more than a third of a core.
                now += took;
            }
            _wake.WaitOne((int)Math.Max(1, Math.Min(every > 0 ? pictureAt - now : LooksEvery, LooksEvery)));
        }
        if (isLocked)
        {
            Unlock();
        }
    }

    private void Unlock()
    {
        if (_home != IntPtr.Zero)
        {
            LockSetForegroundWindow(Free);
        }
    }

    /// <summary>
    /// The window is as big as the page needs, and it isn't minimized: then it would have no picture, and YouTube doesn't
    /// want to play where nobody sees it.
    /// </summary>
    private void Straighten(bool fits)
    {
        if (IsIconic(_window) || IsZoomed(_window))
        {
            ShowWindowAsync(_window, ShowNoActivate);
            SetWindowPos(_window, Bottom, 0, 0, 0, 0, NoSize | NoMove | NoActivate | DontWait);
        }
        else if (!fits && _pageWidth > 0 && _pageHeight > 0 && GetWindowRect(_window, out Rect now))
        {
            SetWindowPos(_window, IntPtr.Zero, 0, 0, now.Right - now.Left + PageWidth - _pageWidth, now.Bottom - now.Top + PageHeight - _pageHeight,
                NoMove | NoOrder | NoActivate | DontWait);
        }
    }

    private void Copy(WindowCopy copy)
    {
        if (!GetClientRect(_window, out Rect all) || IsIconic(_window)
            || !TubeRules.Cut(all.Right, all.Bottom, _pageWidth, _pageHeight, WidestFrame, LongestTitleBar, out int left))
        {
            return;
        }
        double before = TubeClock.Now;
        if (!copy.Take(_window, all.Right, all.Bottom))
        {
            return;
        }
        int width = _pageWidth, height = _pageHeight;
        if (_back == null || _back.Width != width || _back.Height != height)
        {
            _back?.Dispose();
            _back = new TubePixels(width, height);
        }
        _back.Fill(copy.Bits, all.Right, left);
        lock (_gate)
        {
            (_front, _back) = (_back, _front);
            _isFresh = true;
        }
        double took = (TubeClock.Now - before) * 1000;
        Pictures++;
        PictureTime += took;
        SlowestPicture = Math.Max(SlowestPicture, took);
    }

    /// <summary>The window isn't there any more, and it wasn't us. When a browser is closed, it ends well.</summary>
    private void Gone()
    {
        WaitForSingleObject(_process, EndsIn);
        bool isWell = !GetExitCodeProcess(_process, out uint code) || code == 0 || code == StillRuns;
        Tell("window gone, " + code);
        _is = (int)(isWell ? TubeWindowIs.ClosedByHand : TubeWindowIs.Crashed);
    }

    private void End()
    {
        _thread.Join(100); // It has the handles in use, unless the browser hangs and it waits for a picture.
        if (_process != IntPtr.Zero)
        {
            if (_window != IntPtr.Zero && IsWindow(_window))
            {
                PostMessageW(_window, CloseMessage, IntPtr.Zero, IntPtr.Zero);
                WaitForSingleObject(_process, EndsIn);
            }
            TerminateJobObject(_job, 0); // Whatever is left, and only what we started.
        }
        _thread.Join();
        CloseHandle(_process);
        CloseHandle(_job);
        lock (_gate)
        {
            _isFresh = false;
            _front?.Dispose();
            _back?.Dispose();
        }
    }

    /// <summary>How many programs of ours there are.</summary>
    private int Running() =>
        QueryInformationJobObject(_job, BasicAccounting, out JobCount count, Marshal.SizeOf(typeof(JobCount)), IntPtr.Zero) ? count.Active : 1;

    /// <summary>A browser may start itself once more, for example after an update. So everything in the job counts.</summary>
    private bool IsOurs(IntPtr window)
    {
        GetWindowThreadProcessId(window, out uint id);
        IntPtr process = OpenProcess(AskLittle, false, id);
        if (process == IntPtr.Zero)
        {
            return false;
        }
        bool isIn = IsProcessInJob(process, _job, out bool answer) && answer;
        CloseHandle(process);
        return isIn;
    }

    private static IntPtr OwnWindowInFront()
    {
        IntPtr front = GetForegroundWindow();
        GetWindowThreadProcessId(front, out uint id);
        return front != IntPtr.Zero && id == GetCurrentProcessId() ? front : IntPtr.Zero;
    }

    /// <summary>With a scaled desktop Windows tells a program smaller sizes than there are, unless it says that it can take them.</summary>
    private static void SeeRealPixels()
    {
        try
        {
            SetThreadDpiAwarenessContext(new IntPtr(-4));
        }
        catch (EntryPointNotFoundException)
        {
            // An older Windows 10.
        }
    }

    /// <summary>A place in memory that Windows can draw a window into.</summary>
    private sealed class WindowCopy : IDisposable
    {
        private readonly IntPtr _dc = CreateCompatibleDC(IntPtr.Zero);
        private IntPtr _bitmap, _before;
        private int _width, _height;

        /// <summary>The lowest line first, each pixel blue, green, red and one more.</summary>
        public IntPtr Bits;

        public bool Take(IntPtr window, int width, int height)
        {
            if (width != _width || height != _height)
            {
                Free();
                var info = new BitmapInfo { Size = 40, Width = width, Height = height, Planes = 1, BitCount = 32 };
                _bitmap = CreateDIBSection(IntPtr.Zero, ref info, 0, out Bits, IntPtr.Zero, 0);
                if (_bitmap == IntPtr.Zero)
                {
                    return false;
                }
                _before = SelectObject(_dc, _bitmap);
                _width = width;
                _height = height;
            }
            return PrintWindow(window, _dc, OnlyInside | WithGraphics);
        }

        private void Free()
        {
            if (_bitmap != IntPtr.Zero)
            {
                SelectObject(_dc, _before);
                DeleteObject(_bitmap);
                _bitmap = IntPtr.Zero;
                _width = _height = 0;
            }
        }

        public void Dispose()
        {
            Free();
            DeleteDC(_dc);
        }
    }

    // ---------- Windows ----------

    private const uint Suspended = 4, KillOnJobClose = 0x2000, Lock = 1, Free = 2, AskLittle = 0x1000, CloseMessage = 0x10, StillRuns = 259;
    private const uint NoSize = 1, NoMove = 2, NoOrder = 4, NoActivate = 0x10, DontWait = 0x4000, OnlyInside = 1, WithGraphics = 2;
    private const int BasicAccounting = 1, ExtendedLimits = 9, UseShowWindow = 1, ShowNoActivate = 4;
    private static readonly IntPtr Bottom = new(1);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, PerMetreX, PerMetreY, Used, Important, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved, Desktop, Title;
        public int X, Y, Width, Height, CharsX, CharsY, Fill, Flags;
        public short ShowWindow, Reserved2;
        public IntPtr Reserved3, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public IntPtr Process, Thread;
        public uint ProcessId, ThreadId;
    }

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION. Only the flags are set.
    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public UIntPtr LeastMemory, MostMemory;
        public uint MostProcesses;
        public UIntPtr Affinity;
        public uint Priority, Scheduling;
        public ulong Io1, Io2, Io3, Io4, Io5, Io6;
        public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }

    // JOBOBJECT_BASIC_ACCOUNTING_INFORMATION.
    [StructLayout(LayoutKind.Sequential)]
    private struct JobCount
    {
        public long UserTime, KernelTime, UserPeriod, KernelPeriod;
        public int Faults, Total, Active, Ended;
    }

    private delegate bool EachWindow(IntPtr window, IntPtr more);

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string exe, StringBuilder line, IntPtr a, IntPtr b, bool inherits, uint flags, IntPtr environment,
        string folder, ref StartupInfo start, out ProcessInfo made);

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr security, string name);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int which, ref JobLimits limits, int size);

    [DllImport("kernel32")]
    private static extern bool QueryInformationJobObject(IntPtr job, int which, out JobCount count, int size, IntPtr got);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32")]
    private static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool isIn);

    [DllImport("kernel32")]
    private static extern bool TerminateJobObject(IntPtr job, uint code);

    [DllImport("kernel32")]
    private static extern bool TerminateProcess(IntPtr process, uint code);

    [DllImport("kernel32")]
    private static extern uint ResumeThread(IntPtr thread);

    [DllImport("kernel32")]
    private static extern IntPtr OpenProcess(uint what, bool inherits, uint id);

    [DllImport("kernel32")]
    private static extern bool GetExitCodeProcess(IntPtr process, out uint code);

    [DllImport("kernel32")]
    private static extern uint WaitForSingleObject(IntPtr what, uint milliseconds);

    [DllImport("kernel32")]
    private static extern bool CloseHandle(IntPtr what);

    [DllImport("kernel32")]
    private static extern uint GetCurrentProcessId();

    [DllImport("user32")]
    private static extern bool EnumWindows(EachWindow each, IntPtr more);

    [DllImport("user32")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr window, StringBuilder name, int most);

    [DllImport("user32")]
    private static extern bool IsWindow(IntPtr window);

    [DllImport("user32")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32")]
    private static extern bool IsZoomed(IntPtr window);

    [DllImport("user32")]
    private static extern bool ShowWindowAsync(IntPtr window, int how);

    [DllImport("user32")]
    private static extern bool GetClientRect(IntPtr window, out Rect inside);

    [DllImport("user32")]
    private static extern bool GetWindowRect(IntPtr window, out Rect all);

    [DllImport("user32")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32")]
    private static extern bool PostMessageW(IntPtr window, uint message, IntPtr a, IntPtr b);

    [DllImport("user32")]
    private static extern bool PrintWindow(IntPtr window, IntPtr into, uint how);

    [DllImport("user32")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32")]
    private static extern bool LockSetForegroundWindow(uint how);

    [DllImport("user32")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr how);

    [DllImport("gdi32")]
    private static extern IntPtr CreateCompatibleDC(IntPtr like);

    [DllImport("gdi32")]
    private static extern IntPtr CreateDIBSection(IntPtr like, ref BitmapInfo info, uint colours, out IntPtr bits, IntPtr section, uint offset);

    [DllImport("gdi32")]
    private static extern IntPtr SelectObject(IntPtr into, IntPtr what);

    [DllImport("gdi32")]
    private static extern bool DeleteObject(IntPtr what);

    [DllImport("gdi32")]
    private static extern bool DeleteDC(IntPtr what);
}

/// <summary>
/// One picture and its smaller copies, in a piece of memory that stays where it is. From across the room a screen is only
/// a few hundred pixels wide in the headset, and without the smaller copies its letters would crawl.
/// </summary>
internal sealed class TubePixels : IDisposable
{
    private readonly int[] _pixels;
    private GCHandle _held;

    public readonly int Width, Height;

    public IntPtr At => _held.AddrOfPinnedObject();

    public int Count => _pixels.Length * 4;

    internal int[] Pixels => _pixels;

    public TubePixels(int width, int height)
    {
        Width = width;
        Height = height;
        _pixels = new int[TubeRules.PixelsWithCopies(width, height)];
        _held = GCHandle.Alloc(_pixels, GCHandleType.Pinned);
    }

    /// <summary>Takes the lower part of a bigger picture that begins with its lowest line. What is above is the browser's title bar.</summary>
    /// <param name="across">Pixels in a line of the bigger one.</param>
    /// <param name="left">Pixels to leave out at the start of each line.</param>
    public void Fill(IntPtr from, int across, int left)
    {
        for (int y = 0; y < Height; y++)
        {
            Marshal.Copy(IntPtr.Add(from, (y * across + left) * 4), _pixels, y * Width, Width);
        }
        TubeRules.MakeCopies(_pixels, Width, Height);
    }

    public void Dispose()
    {
        if (_held.IsAllocated)
        {
            _held.Free();
        }
    }
}
