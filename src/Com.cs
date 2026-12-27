using System;
using System.Runtime.InteropServices;

namespace HundoBuddy;

/// <summary>
/// Windows' COM objects by hand: a pointer to a table of functions, called through the table. The game's Mono knows
/// neither WinRT nor how to wrap these, and this way there are no exceptions and no garbage either. Every pointer that
/// is got has to be given back with Free, and none is asked for anything after that.
/// </summary>
internal static unsafe class Com
{
    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr made);

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr reserved, uint model);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

    internal const uint AllContexts = 23;

    /// <summary>What a thread of ours does first. True when it has to end with EndThread.</summary>
    /// <param name="alone">Its objects are for this thread alone. Some of what opens links insists on that.</param>
    public static bool BeginThread(bool alone = false) => CoInitializeEx(IntPtr.Zero, alone ? 2u : 0u) >= 0;

    public static void EndThread() => CoUninitialize();

    /// <summary>A new object, or zero.</summary>
    public static IntPtr Make(Guid clsid, Guid iid) =>
        CoCreateInstance(ref clsid, IntPtr.Zero, AllContexts, ref iid, out IntPtr made) >= 0 ? made : IntPtr.Zero;

    /// <summary>The function at this place in the object's table.</summary>
    public static void* At(IntPtr obj, int slot) => (*(void***)obj)[slot];

    /// <summary>The same object with another table, or zero.</summary>
    public static IntPtr Ask(IntPtr obj, Guid iid)
    {
        IntPtr got = IntPtr.Zero;
        return obj != IntPtr.Zero && ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)At(obj, 0))(obj, &iid, &got) >= 0
            ? got : IntPtr.Zero;
    }

    /// <summary>What a function without any other parameter gives back: another object, or zero.</summary>
    public static IntPtr Get(IntPtr obj, int slot)
    {
        IntPtr got = IntPtr.Zero;
        return obj != IntPtr.Zero && ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)At(obj, slot))(obj, &got) >= 0
            ? got : IntPtr.Zero;
    }

    public static void Free(ref IntPtr obj)
    {
        if (obj != IntPtr.Zero)
        {
            IntPtr old = obj;
            obj = IntPtr.Zero;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint>)At(old, 2))(old);
        }
    }
}
