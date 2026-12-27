using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace HundoBuddy;

/// <summary>
/// One program's sound in Windows' mixer. An interface, so that the tests can bring a Windows of their own.
/// </summary>
internal interface ISoundSession
{
    /// <summary>The device and the program, as Windows remembers the loudness by. Has a path in it, so it is never logged.</summary>
    string Id { get; }

    /// <summary>The same, for this one run of the program.</summary>
    string Instance { get; }

    int Channels { get; }

    /// <summary>The program has closed it. What is set now is remembered for the next time all the same.</summary>
    bool IsOver { get; }

    /// <summary>Below 0 when it can't be said.</summary>
    float Get(int channel);

    bool Set(int channel, float loud);

    void Free();
}

/// <summary>
/// The sound of other programs in Windows' own mixer. It only knows the loudness of the single channels. The slider that
/// you see in Windows is another one, and stays yours. All of it takes up to 20 milliseconds, so never on the game's thread.
/// </summary>
internal static unsafe class Mixer
{
    private const int Over = 2;

    private static readonly Guid Enumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    private static readonly Guid IManager = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
    private static readonly Guid IControl = new("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D");
    private static readonly Guid IChannels = new("1C158861-B533-4B30-B1CF-E853E51C59B8");

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr memory);

    private sealed class Session : ISoundSession
    {
        private IntPtr _control, _channels;

        public Session(IntPtr control)
        {
            _control = control;
            _channels = Com.Ask(control, IChannels);
            Id = Text(12);
            Instance = Text(13);
            uint count = 0;
            if (_channels != IntPtr.Zero && ((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)Com.At(_channels, 3))(_channels, &count) >= 0)
            {
                Channels = (int)Math.Min(count, 64);
            }
        }

        public string Id { get; }

        public string Instance { get; }

        public int Channels { get; }

        public bool IsOver
        {
            get
            {
                int state = Over;
                return _control == IntPtr.Zero || ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Com.At(_control, 3))(_control, &state) < 0
                    || state == Over;
            }
        }

        public float Get(int channel)
        {
            float loud = -1f;
            return _channels != IntPtr.Zero
                && ((delegate* unmanaged[Stdcall]<IntPtr, uint, float*, int>)Com.At(_channels, 5))(_channels, (uint)channel, &loud) >= 0 ? loud : -1f;
        }

        public bool Set(int channel, float loud)
        {
            Guid nobody = default;
            return _channels != IntPtr.Zero
                && ((delegate* unmanaged[Stdcall]<IntPtr, uint, float, Guid*, int>)Com.At(_channels, 4))(_channels, (uint)channel, loud, &nobody) >= 0;
        }

        public void Free()
        {
            Com.Free(ref _channels);
            Com.Free(ref _control);
        }

        private string Text(int slot)
        {
            IntPtr text = Com.Get(_control, slot);
            if (text == IntPtr.Zero)
            {
                return null;
            }
            string made = Marshal.PtrToStringUni(text);
            CoTaskMemFree(text);
            return made;
        }
    }

    /// <summary>All of it, on every device that plays. Free each one.</summary>
    public static List<ISoundSession> Find()
    {
        var found = new List<ISoundSession>();
        IntPtr all = Com.Make(Enumerator, IEnumerator), devices = IntPtr.Zero;
        // The first two numbers: for playing, and working right now.
        if (all != IntPtr.Zero && ((delegate* unmanaged[Stdcall]<IntPtr, int, uint, IntPtr*, int>)Com.At(all, 3))(all, 0, 1, &devices) >= 0)
        {
            uint count = 0;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)Com.At(devices, 3))(devices, &count);
            for (uint i = 0; i < count; i++)
            {
                IntPtr device = IntPtr.Zero;
                if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Com.At(devices, 4))(devices, i, &device) >= 0)
                {
                    On(device, found);
                    Com.Free(ref device);
                }
            }
        }
        Com.Free(ref devices);
        Com.Free(ref all);
        return found;
    }

    private static void On(IntPtr device, List<ISoundSession> found)
    {
        IntPtr manager = IntPtr.Zero;
        Guid iid = IManager;
        if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, IntPtr, IntPtr*, int>)Com.At(device, 3))(
                device, &iid, Com.AllContexts, IntPtr.Zero, &manager) < 0)
        {
            return;
        }
        IntPtr list = Com.Get(manager, 5);
        int count = 0;
        if (list != IntPtr.Zero)
        {
            ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Com.At(list, 3))(list, &count);
        }
        for (int i = 0; i < count; i++)
        {
            IntPtr one = IntPtr.Zero;
            if (((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, int>)Com.At(list, 4))(list, i, &one) >= 0)
            {
                IntPtr control = Com.Ask(one, IControl);
                Com.Free(ref one);
                if (control != IntPtr.Zero)
                {
                    found.Add(new Session(control));
                }
            }
        }
        Com.Free(ref list);
        Com.Free(ref manager);
    }
}
