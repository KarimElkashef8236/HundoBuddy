using System;
using System.Reflection;

namespace HundoBuddy;

/// <summary>
/// Stops one of the game's sounds. The game's own method takes a type of a sound library HundoBuddy isn't built with,
/// so it can't be called directly. The value it usually gets lets the sound fade out.
/// </summary>
internal static class Emitters
{
    private static MethodInfo _stop;
    private static object[] _fadeOut;

    internal static bool Resolve()
    {
        if (_stop == null)
        {
            MethodInfo stop = typeof(FMOD_CustomEmitter).GetMethod("Stop") ?? throw new MissingMethodException("FMOD_CustomEmitter.Stop");
            ParameterInfo how = stop.GetParameters()[0];
            _fadeOut = new[] { Enum.ToObject(how.ParameterType, how.DefaultValue) };
            _stop = stop;
        }
        return true;
    }

    public static void Stop(FMOD_CustomEmitter sound)
    {
        if (Resolve())
        {
            _stop.Invoke(sound, _fadeOut);
        }
    }
}
