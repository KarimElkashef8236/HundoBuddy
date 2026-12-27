using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The lit alcove beside a terminal's screen, as you see it: two shutters, and on a turning plate the thing you chose, as
/// the game's own model of it. It is only a picture. The thing lies in its locker until you take it, see AlcoveHands.
/// </summary>
internal sealed class StoreAlcove
{
    // Degrees a second, seconds, metres.
    private static float _turns = 20f, _grows = 0.35f, _rises = 0.02f, _refills = 0.25f;
    private static readonly Color GlowColour = new(0.62f, 0.92f, 1f);

    private readonly Transform _plate, _up, _down;
    private readonly Vector3 _upHome, _downHome;
    private readonly LightSheet _glow;
    private readonly AlcoveDoor _door = new();
    private GameObject _picture;
    private TechType _shown;
    private Vector3 _place, _size;
    private float _grown, _waits, _angle, _isAt = -1f;

    public StoreAlcove(ModelThing housing)
    {
        _plate = housing.Find("Plate");
        _up = housing.Find("ShutterUp");
        _down = housing.Find("ShutterDown");
        _upHome = _up.localPosition;
        _downHome = _down.localPosition;
        _glow = new LightSheet(housing.Find("Glow"));
        _glow.Show(Color.black);
    }

    /// <summary>What a hand can take out of it now. None while the shutters are closed.</summary>
    public TechType Offers => _door.Open > 0.6f ? _shown : TechType.None;

    /// <summary>From 0, closed, to 1.</summary>
    public float Open => _door.Open;

    /// <summary>Every frame while its terminal can be seen.</summary>
    /// <param name="wanted">What it is to show. None when there is nothing.</param>
    /// <param name="isExpecting">A hand comes to put something in.</param>
    /// <param name="isAwake">Whether this is the terminal you stand at. After that it only closes.</param>
    public void Tick(TechType wanted, bool isExpecting, bool isAwake, float seconds)
    {
        if (isAwake && wanted != _shown)
        {
            Clear();
            _shown = wanted;
        }
        if (_door.Step(isAwake && (wanted != TechType.None || isExpecting), seconds))
        {
            SoundStock.Play(SoundStock.Shutter, _plate.position);
        }
        if (_door.Open != _isAt)
        {
            Slide(_door.Open);
        }
        if (_door.Open <= 0f)
        {
            if (!isAwake && _shown != TechType.None)
            {
                Clear();
            }
            return;
        }
        if (_shown != TechType.None)
        {
            Turn(seconds);
        }
    }

    /// <summary>Somebody took the thing that stands there. The next one follows.</summary>
    public void Taken()
    {
        _grown = 0f;
        _waits = _refills;
        Grow();
    }

    private void Slide(float open)
    {
        _isAt = open;
        float way = TerminalRules.ShutterWay * open * open * (3f - 2f * open); // Sets off and stops softly.
        _up.localPosition = _upHome + new Vector3(0f, way, 0f);
        _down.localPosition = _downHome - new Vector3(0f, way, 0f);
        _glow.Show(GlowColour * open);
    }

    private void Turn(float seconds)
    {
        if (!_picture)
        {
            _picture = HandPicture.Stand(_shown, _plate); // Null until the game has loaded its model.
            if (!_picture)
            {
                return;
            }
            _place = _picture.transform.localPosition;
            _size = _picture.transform.localScale;
            _grown = 0f;
            Grow();
        }
        _waits -= seconds;
        if (_grown < 1f && _waits <= 0f && _door.Open > 0.3f)
        {
            _grown = Mathf.Min(1f, _grown + seconds / _grows);
            Grow();
        }
        _angle = (_angle + _turns * seconds) % 360f;
        _plate.localRotation = Quaternion.Euler(0f, _angle, 0f);
    }

    private void Grow()
    {
        if (!_picture)
        {
            return;
        }
        float left = 1f - _grown, size = 1f - left * left * left;
        _picture.SetActive(size > 0f);
        _picture.transform.localScale = _size * size;
        _picture.transform.localPosition = _place * size - new Vector3(0f, _rises * (1f - size), 0f);
    }

    private void Clear()
    {
        if (_picture)
        {
            Object.Destroy(_picture);
        }
        _picture = null;
        _shown = TechType.None;
        _grown = _waits = 0f;
    }
}
