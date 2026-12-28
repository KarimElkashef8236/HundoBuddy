using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Whether a hand at a place on your belt means it.
///
/// A hand is at your hip all the time without wanting anything: it hangs, rests in your lap, or passes on its way from one
/// thing to another. So a closing hand there says nothing by itself. It counts only when the hand came to the place from
/// somewhere else, slowed down there, and closes within a few seconds. After that it rests, and has to go away first.
/// Whether it closed too early for that is up to HandDesk, as with everything else you take.
///
/// A headset often loses sight of a hand beside the body. That is no reason to start over: the hand that is there
/// again a moment later never went away.
/// </summary>
internal sealed class BeltGate
{
    private const float Leaves = 0.09f; // Metres past the reach. Nearer than that it counts as still there: a hand on an armrest.

    private static float _calm = 0.5f;   // Metres per second.
    private static float _settles = 0.08f; // Seconds below that, before it counts.
    private static float _offers = 6f;   // Seconds from then on. You may have to look which tool it is.

    private int _at = -1;
    private float _slowFor, _offeredFor;
    private bool _spent;
    private bool _away; // It was seen somewhere else.

    /// <summary>The place the hand may close on now, or -1.</summary>
    public int Offer { get; private set; } = -1;

    /// <summary>Called once per frame.</summary>
    /// <param name="nearest">The place that is nearest to the hand.</param>
    /// <param name="distance">How far that is, in metres.</param>
    /// <param name="speed">Of the hand in the room, in metres per second.</param>
    public void Step(int nearest, float distance, float reach, float speed, float time)
    {
        Offer = -1;
        if (nearest < 0 || distance > reach + Leaves)
        {
            Clear();
            _away = true;
            return;
        }
        if (nearest != _at)
        {
            if (distance > reach)
            {
                return; // On its way in or out. What it came from still counts.
            }
            bool comes = _away || _at >= 0;
            Clear();
            _at = nearest;
            _spent = !comes;
        }
        if (_spent)
        {
            return;
        }
        if (_slowFor < _settles)
        {
            // One long frame is no proof of a hand that waits.
            _slowFor = speed <= _calm ? _slowFor + Mathf.Min(time, _settles / 3f) : 0f;
            return;
        }
        _offeredFor += time;
        _spent = _offeredFor > _offers;
        if (!_spent && distance <= reach)
        {
            Offer = _at;
        }
    }

    /// <summary>It closed there. The next time it has to come from somewhere else again.</summary>
    public void Used()
    {
        _spent = true;
        Offer = -1;
    }

    /// <summary>
    /// Called instead of Step while nobody sees the hand. What is known about it still counts when it is back, and what
    /// was offered to it runs out meanwhile.
    /// </summary>
    public void Lost(float time)
    {
        Offer = -1;
        if (_slowFor >= _settles)
        {
            _offeredFor += time;
            _spent |= _offeredFor > _offers;
        }
    }

    /// <summary>The hand did something else. It may be at one of the places by now, but it didn't go there for a tool.</summary>
    public void Clear()
    {
        _at = -1;
        _slowFor = _offeredFor = 0f;
        _spent = _away = false;
        Offer = -1;
    }
}
