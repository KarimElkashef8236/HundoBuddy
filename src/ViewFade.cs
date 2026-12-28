using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A blink: the headset goes black at once and comes back within a third of a second.
///
/// SteamVR draws the black itself and keeps it until told otherwise, so nothing may forget to end it. It only starts
/// while Tick is being called, Tick ends it after a second at the latest, and so does turning the feature off.
/// </summary>
internal static class ViewFade
{
    internal const float Hold = 0.08f, Longest = 1f;
    internal const int Frames = 3; // The new place has to be drawn before it is shown.
    private const float ComeBack = 0.2f;

    private static bool _resolved, _dark, _stay;
    private static Action<Color, float> _view;
    private static float _since;
    private static int _frame, _ticked = -100;

    /// <summary>Nothing is to be seen just now, so what would jump or hang for a moment can be done.</summary>
    internal static bool IsDark => _dark;

    /// <summary>Whether this SteamVR plugin has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            MethodInfo view = Hooks.FindType("SteamVR", "Valve.VR.SteamVR_Fade")?.GetMethod("View",
                BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Color), typeof(float) }, null);
            if (view?.ReturnType == typeof(void))
            {
                _view = (Action<Color, float>)Delegate.CreateDelegate(typeof(Action<Color, float>), view);
            }
            else
            {
                Plugin.Log.LogWarning("SteamVR's fade wasn't found, so ladders and hatches move you without a blink.");
            }
        }
        return _view != null;
    }

    /// <param name="stay">Stay black until Lift is called, or for a second at most.</param>
    public static void Dark(bool stay)
    {
        if (Time.frameCount - _ticked > 2 || !Resolve())
        {
            return;
        }
        _dark = true;
        _stay = stay;
        _since = Time.unscaledTime;
        _frame = Time.frameCount;
        _view(Color.black, 0f);
    }

    public static void Lift()
    {
        _stay = false;
        _frame = Time.frameCount;
    }

    public static void Tick()
    {
        _ticked = Time.frameCount;
        if (_dark && IsOver(_stay, Time.unscaledTime - _since, Time.frameCount - _frame))
        {
            Clear();
        }
    }

    public static void Clear()
    {
        if (_dark)
        {
            _dark = false;
            _view(Color.clear, ComeBack);
        }
    }

    internal static bool IsOver(bool stay, float seconds, int frames) =>
        seconds >= Longest || (!stay && seconds >= Hold && frames >= Frames);
}
