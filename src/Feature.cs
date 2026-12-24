using System;

namespace HundoBuddy;

/// <summary>Something that runs every frame, and turns itself off instead of failing over and over.</summary>
internal sealed class Feature
{
    private const int MaxFailures = 5;

    private readonly string _name;
    private readonly Action _tick, _reset;
    private int _failures;

    public Feature(string name, Action tick, Action reset)
    {
        _name = name;
        _tick = tick;
        _reset = reset;
    }

    public void Tick()
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            _tick();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("social-" + _name, $"{_name}: something went wrong. It turns itself off if this keeps happening. {e}");
            if (++_failures > MaxFailures)
            {
                Plugin.Log.LogWarning($"{_name}: turned off after repeated errors.");
                Reset(); // Leaves nothing behind, such as a beam in mid-air.
            }
        }
    }

    public void Reset()
    {
        try
        {
            _reset();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("social-reset-" + _name, $"{_name}: cleaning up failed. {e}");
        }
    }
}
