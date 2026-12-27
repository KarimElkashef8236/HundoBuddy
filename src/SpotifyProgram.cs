using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HundoBuddy;

/// <summary>
/// Spotify's own program while Windows knows nothing of its music yet: whether it is installed, whether it runs, starting
/// it, and pressing Play in it. A program only shows Windows what it plays once it has played something. Until then the
/// key goes to its window, as the Play key of a keyboard does. Only ever to the window of this one program.
///
/// None of it for the game's thread: some of it takes a few milliseconds, and starting a program much longer.
/// </summary>
internal static unsafe class SpotifyProgram
{
    private const uint AllProcesses = 2, IsProtocol = 0x1000;
    private const int AsCommand = 1, MinimizedWithoutFocus = 7, MediaKey = 0x319, PlayOrPause = 14, OpensWithin = 15000;
    private const uint Lock = 1, Unlock = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessEntry
    {
        public uint Size, Usage, Id;
        public IntPtr Heap;
        public uint Module, Threads, Parent;
        public int Priority;
        public uint Flags;
        public fixed char File[260];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        public int Size, Flags, Show, SmallX, SmallY, FullX, FullY, Left, Top, Right, Bottom;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr CreateToolhelp32Snapshot(uint what, uint process);

    [DllImport("kernel32.dll")]
    private static extern int Process32FirstW(IntPtr snapshot, ProcessEntry* entry);

    [DllImport("kernel32.dll")]
    private static extern int Process32NextW(IntPtr snapshot, ProcessEntry* entry);

    [DllImport("kernel32.dll")]
    private static extern int CloseHandle(IntPtr handle);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryStringW(uint flags, int what, string name, string extra, StringBuilder text, ref uint length);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ShellExecuteW(IntPtr window, string verb, string file, string parameters, string folder, int show);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string kind, string title);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("user32.dll")]
    private static extern int IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr window, char* text, int length);

    [DllImport("user32.dll")]
    private static extern int GetWindowPlacement(IntPtr window, Placement* placement);

    [DllImport("user32.dll")]
    private static extern int PostMessageW(IntPtr window, uint message, IntPtr about, IntPtr what);

    [DllImport("user32.dll")]
    private static extern int LockSetForegroundWindow(uint what);

    /// <summary>Whether a spotify: link opens something here.</summary>
    public static bool IsInstalled()
    {
        uint length = 1024;
        var text = new StringBuilder((int)length);
        return AssocQueryStringW(IsProtocol, AsCommand, "spotify", null, text, ref length) == 0
            && text.ToString().IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>Starts it on a thread of its own, small, and without letting it take the keyboard from the game.</summary>
    public static void Open() => Open("spotify:");

    internal static void Open(string what)
    {
        var thread = new Thread(() =>
        {
            bool hasCom = Com.BeginThread(alone: true);
            LockSetForegroundWindow(Lock); // Only the program in front may, so it does nothing while the game isn't.
            ShellExecuteW(IntPtr.Zero, "open", what, null, null, MinimizedWithoutFocus);
            Thread.Sleep(OpensWithin);
            LockSetForegroundWindow(Unlock);
            if (hasCom)
            {
                Com.EndThread();
            }
        }) { IsBackground = true, Name = "HundoBuddy opens Spotify" };
        thread.Start();
    }

    /// <summary>
    /// The window of a program that would hear the Play key, or zero while it doesn't run or still starts. It can be hidden
    /// beside the clock, and every program has small ones that nobody ever sees. So it is one you see, or else the largest.
    /// </summary>
    /// <param name="exe">The name of its file.</param>
    public static IntPtr WindowOf(string exe)
    {
        List<uint> processes = Running(exe);
        IntPtr best = IntPtr.Zero;
        if (processes.Count == 0)
        {
            return best;
        }
        char* title = stackalloc char[2];
        double most = 0;
        for (IntPtr at = IntPtr.Zero; (at = FindWindowExW(IntPtr.Zero, at, null, null)) != IntPtr.Zero;)
        {
            GetWindowThreadProcessId(at, out uint process);
            var place = new Placement { Size = sizeof(Placement) };
            if (!processes.Contains(process) || GetWindowTextW(at, title, 2) <= 0 || GetWindowPlacement(at, &place) == 0)
            {
                continue;
            }
            // As large as it is when it isn't minimized.
            double size = (double)(place.Right - place.Left) * (place.Bottom - place.Top) + (IsWindowVisible(at) != 0 ? 1e12 : 0);
            if (size > most)
            {
                most = size;
                best = at;
            }
        }
        return best;
    }

    /// <summary>Presses its Play key. Only for one that plays nothing, because the same key is also Pause.</summary>
    public static bool PressPlay(string exe)
    {
        IntPtr window = WindowOf(exe);
        return window != IntPtr.Zero && PostMessageW(window, MediaKey, window, (IntPtr)(PlayOrPause << 16)) != 0;
    }

    private static List<uint> Running(string exe)
    {
        var found = new List<uint>();
        IntPtr all = CreateToolhelp32Snapshot(AllProcesses, 0);
        if (all == (IntPtr)(-1))
        {
            return found;
        }
        var entry = new ProcessEntry { Size = (uint)sizeof(ProcessEntry) };
        for (int more = Process32FirstW(all, &entry); more != 0; more = Process32NextW(all, &entry))
        {
            int i = 0;
            while (i < exe.Length && char.ToLowerInvariant(entry.File[i]) == char.ToLowerInvariant(exe[i]))
            {
                i++;
            }
            if (i == exe.Length && entry.File[i] == 0)
            {
                found.Add(entry.Id);
            }
        }
        CloseHandle(all);
        return found;
    }
}
