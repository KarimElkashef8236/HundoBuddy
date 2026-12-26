using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Shows the PDA in a friend's hand while they read theirs.
///
/// Nitrox doesn't tell other players that a PDA is open, so a friend reading theirs just stood there with an empty
/// hand held up. Every avatar is a copy of your own body, and that has the PDA in its left hand all the time,
/// hidden. So HundoBuddy sends one extra bit with the hands, and this shows that PDA and lets the avatar hold it the
/// way the game does.
///
/// Only the device is shown. What is on the screen belongs to your one real PDA, so the copy is never opened. What they
/// read is on a card next to it: see PdaCard.
/// </summary>
internal sealed class RemotePda
{
    private const int MaxFailures = 5;
    private static readonly int UsingPda = Animator.StringToHash("using_pda");
    private static int _failures;

    private readonly GameObject _pda;
    private readonly Transform _screen;
    private readonly Animator _animator;
    private bool _shown;

    private RemotePda(PDA pda, Animator animator)
    {
        _pda = pda.gameObject;
        _screen = pda.screenAnchor;
        _animator = animator;
    }

    /// <summary>Null when this avatar has no PDA to show.</summary>
    /// <param name="view">The avatar's player_view.</param>
    public static RemotePda Create(GameObject view)
    {
        PDA pda = view.GetComponentInChildren<PDA>(true);
        Animator animator = view.GetComponent<Animator>();
        return pda && animator ? new RemotePda(pda, animator) : null;
    }

    /// <summary>
    /// Hides the PDA on a fresh copy of your body. If yours was open at that moment, the copy's was too, and every
    /// avatar made from it would hold one forever.
    /// </summary>
    public static void HideOn(GameObject body)
    {
        PDA pda = body.GetComponentInChildren<PDA>(true);
        if (pda)
        {
            pda.gameObject.SetActive(false);
        }
    }

    /// <summary>The middle of its screen, or null while it isn't shown.</summary>
    public Transform Screen => _shown && _screen ? _screen : null;

    /// <summary>Called every frame.</summary>
    public void Follow(bool reading)
    {
        if ((!reading && !_shown) || _failures > MaxFailures || !_pda || !_animator)
        {
            return;
        }
        try
        {
            if (reading != _shown)
            {
                _shown = reading;
                _pda.SetActive(reading);
            }
            // Every frame while it shows, because Nitrox resets an avatar's animations now and then.
            _animator.SetBool(UsingPda, reading);
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("remote-pda", $"Couldn't show a PDA in another player's hand: {e}");
        }
    }
}
