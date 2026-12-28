using System;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HundoBuddy;

/// <summary>
/// The hand on the ear, like somebody with a radio in the helmet, or a key on the keyboard.
///
/// The microphone needs a moment to open. So it opens while the hand is still on its way, and what it hears is only
/// sent once the hand is there.
/// </summary>
internal static class VoiceButton
{
    // In metres, from the middle of the palm to the ear.
    private static float OnItsWay = 0.36f, There = 0.15f, Gone = 0.21f;
    private static float RestsFor = 0.1f;  // Seconds, so that a hand that only passes by doesn't count.
    private static float StaysOpen = 4f;   // Seconds after the last word.
    // From your eyes, for the right ear.
    private static Vector3 Ear = new(0.085f, -0.02f, -0.09f);

    private static Transform _left, _right;
    private static float _there, _openUntil, _nextLook, _distance;
    private static int _hand = -1;
    private static Key _key;
    private static string _keyName;

    /// <summary>Whether you hold it, with the hand on the ear or on the key.</summary>
    public static bool Held { get; private set; }

    /// <summary>Whether you hold it or are about to.</summary>
    public static bool Near => Time.unscaledTime < _openUntil;

    /// <summary>Whether this hand is at the ear, and nearer to it than to something else that reacts to hands.</summary>
    /// <param name="other">How far the hand is from that, in metres.</param>
    internal static bool HasNearer(int hand, float other) => _hand == hand && _distance < other;

    /// <summary>Called every frame while something may be held.</summary>
    /// <param name="key">The name of the key, or null when the keyboard doesn't count.</param>
    public static void Tick(string key)
    {
        float now = Time.unscaledTime;
        bool before = Held;
        bool pressed = key != null && Pressed(key);
        bool ear = Hooks.SubmersedVr && AtEar(now);
        Held = pressed || ear;
        if (Held)
        {
            _openUntil = now + StaysOpen;
        }
        if (ear && !before)
        {
            Haptics.Buzz(_hand == 0 ? Haptics.Hand.Left : Haptics.Hand.Right, 0.04f, 120f, 0.5f);
        }
    }

    public static void Reset()
    {
        Held = false;
        _hand = -1;
        _there = _openUntil = 0f;
    }

    // ---------- The hand ----------

    private static bool AtEar(float now)
    {
        Camera eyes = MainCamera.camera;
        if (!eyes || !FindHands(now))
        {
            _hand = -1;
            return false;
        }
        if (_hand >= 0)
        {
            float still = Distance(_hand, eyes.transform, now);
            if (still < Gone)
            {
                _distance = still;
                _there += Time.unscaledDeltaTime;
                return _there >= RestsFor;
            }
            _hand = -1;
        }
        for (int hand = 0; hand < 2; hand++)
        {
            float distance = Distance(hand, eyes.transform, now);
            if (distance < OnItsWay)
            {
                _openUntil = Mathf.Max(_openUntil, now + 1f);
            }
            if (distance < There)
            {
                _hand = hand;
                _distance = distance;
                _there = 0f;
                break;
            }
        }
        return false;
    }

    // Both are taken from the same moment. Measured against the ship, a hand would be behind the head by what the ship
    // moves in a frame.
    private static float Distance(int hand, Transform eyes, float now)
    {
        if (!IsFree(hand) || !HelmWheelHands.IsTracked(hand, now))
        {
            return float.MaxValue;
        }
        Transform wrist = hand == 0 ? _left : _right;
        Vector3 palm = eyes.InverseTransformPoint(wrist.position + wrist.rotation * HelmWheelHands.Palm(hand));
        return FromEar(hand, palm);
    }

    /// <summary>How far a palm is from the ear on its own side. From the other one it would be across your face.</summary>
    /// <param name="palm">From your eyes: right, up and ahead.</param>
    internal static float FromEar(int hand, Vector3 palm) => (palm - new Vector3(hand == 0 ? -Ear.x : Ear.x, Ear.y, Ear.z)).magnitude;

    /// <summary>
    /// Whether this hand has something else to do. A game of table tennis takes both, but the one without the bat may
    /// still go to the ear. The bat's own one can't, or a wide swing would open the microphone. Who only watches has no bat.
    /// </summary>
    internal static bool IsTaken(int hand) => TennisStand.IsLocked && ((hand == 0) != TennisHands.IsLeft || HallWatcher.Kind != HallKind.None)
        ? HandDesk.Occupant(hand) != null
        : HandDesk.Busy(hand);

    private static bool IsFree(int hand)
    {
        if (IsTaken(hand) || ShipHands.IsHolding(hand == 0) || HelmWheel.IsHolding(hand == 0))
        {
            return false;
        }
        if (hand == 0)
        {
            PDA pda = Player.main.GetPDA();
            return !(pda && pda.isInUse);
        }
        return Inventory.main && Inventory.main.GetHeld() == null;
    }

    private static bool FindHands(float now)
    {
        if (_left && _right)
        {
            return Player.main;
        }
        if (now < _nextLook)
        {
            return false;
        }
        _nextLook = now + 1f;
        return HandSync.LocalHands(out _left, out _right) && Player.main;
    }

    // ---------- The key ----------

    private static bool Pressed(string name)
    {
        if (!ReferenceEquals(name, _keyName))
        {
            _keyName = name;
            string known = KeyName(name);
            if (known == null)
            {
                GameMessages.Show($"\"{name}\" isn't a key HundoBuddy knows, so you talk with V.");
            }
            _key = (Key)Enum.Parse(typeof(Key), known ?? "V");
        }
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && Application.isFocused && !HelmControls.Typing() && keyboard[_key].isPressed;
    }

    /// <summary>What the game's input calls a key, or null when there is no such key.</summary>
    internal static string KeyName(string name)
    {
        name = name.Trim();
        if (name.Length == 1 && char.IsDigit(name[0]))
        {
            name = "Digit" + name; // A bare number would be taken for a place in the list of keys.
        }
        string known = Array.Find(Enum.GetNames(typeof(Key)), key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase));
        return known == nameof(Key.None) ? null : known;
    }
}
