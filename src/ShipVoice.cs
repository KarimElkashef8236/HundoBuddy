using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Cyclops says "power low". The voice line is in the game's sounds, next to all the others the ship says, but the
/// game never plays it: the first thing you hear about power is that there is none. It goes through the ship's own list
/// of things to say, so it waits for its turn. Every game works it out from the ship's power, which Nitrox shares.
/// </summary>
internal static class ShipVoice
{
    private const string Line = "event:/sub/cyclops/AI_power_low";
    private const float LookEvery = 1f;

    private static readonly LowPower Rule = new();
    private static VoiceNotification _line;
    private static float _nextLook;
    private static bool _missing;

    public static void Tick()
    {
        if (Time.time < _nextLook)
        {
            return;
        }
        _nextLook = Time.time + LookEvery;
        SubRoot ship = ShipLife.PowerLowVoice.Value && !_missing ? ShipLife.Aboard() : null;
        if (!ship || !ship.powerRelay || !ship.voiceNotificationManager || !GameModeUtils.RequiresPower())
        {
            return;
        }
        float most = ship.powerRelay.GetMaxPower();
        if (!(most > 0f) || !Rule.Tick(ship.powerRelay.GetPower() / most, Time.time))
        {
            return;
        }
        if (!_line)
        {
            if (!GameSounds.Exists(Line))
            {
                _missing = true;
                Plugin.LogOnce("power-low", "The game doesn't have the Cyclops's line about low power, so it isn't said.");
                return;
            }
            // Not a part of the ship: the ship's list may still hold it when that ship is gone.
            _line = new GameObject("HundoBuddy power low").AddComponent<VoiceNotification>();
            _line.text = "CYCLOPS: Power low."; // Subtitles show a text they don't know as it is.
            _line.sound = GameSounds.Asset(Line);
        }
        ship.voiceNotificationManager.PlayVoiceNotification(_line);
    }

    public static void Reset()
    {
        Rule.Clear();
        _missing = false;
    }
}

/// <summary>Speaks up once when the power falls below 20 percent, and again only after it was above 25 and 5 minutes later.</summary>
internal sealed class LowPower
{
    private const float Low = 0.2f, Fine = 0.25f, Between = 300f;

    private bool _said;
    private float _next = float.NegativeInfinity;

    /// <param name="share">How full the ship's power cells are, 0 to 1. At 0 the game has a line of its own.</param>
    public bool Tick(float share, float now)
    {
        if (share > Fine)
        {
            _said = false;
        }
        if (_said || share >= Low || !(share > 0f) || now < _next)
        {
            return false;
        }
        _said = true;
        _next = now + Between;
        return true;
    }

    public void Clear()
    {
        _said = false;
        _next = float.NegativeInfinity;
    }
}
