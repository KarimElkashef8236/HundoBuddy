using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The speed lever as you see it: an engine telegraph like on an old steamer, on the walkway beside the wheel. A brass drum
/// with the five orders on it for whoever stands behind it, a dial with a pointer on the side of the pilot, a lever that
/// swings over the drum, and a light behind the order that counts. Lit like everything else in the ship. It has nothing to
/// bump into, so it is never in anybody's way.
/// </summary>
internal sealed class LeverLook
{
    /// <summary>The model (art/models/lever.py). There is no lever before it is ready.</summary>
    public const string Model = "lever";

    /// <summary>How much further than the lever the pointer on the dial turns.</summary>
    private const float Gear = 1.75f;

    /// <summary>The upright grip at the end of the lever, in the axes of Arm.</summary>
    internal static readonly HandBar Grip = new(new Vector3(0f, 0.213f, 0f), Vector3.up, room: 0.008f, thick: 0.034f);

    private readonly ModelThing _thing;
    private readonly Transform _pointer, _light, _dialLight;

    public LeverLook(SubRoot ship)
    {
        _thing = ModelStock.Make(Model, ship.transform).LitByPlace();
        _thing.Root.name = "HundoBuddySpeedLever";
        _thing.Root.localPosition = LeverRules.Pivot;
        _thing.Root.localRotation = Quaternion.Euler(0f, 180f, 0f); // The ship's bow is at negative z, the model's at positive.
        Arm = _thing.Find("Lever");
        _pointer = _thing.Find("Pointer");
        _light = _thing.Find("Light");
        _dialLight = _thing.Find("DialLight");
    }

    /// <summary>Whether it is still there. It goes with the ship.</summary>
    public bool Exists => _thing.Root;

    /// <summary>What swings.</summary>
    public Transform Arm { get; }

    public Vector3 Place => _thing.Root.position;

    public void Turn(float angle)
    {
        Arm.localRotation = Quaternion.Euler(angle, 0f, 0f);
        _pointer.localRotation = Quaternion.Euler(angle * Gear, 0f, 0f);
    }

    /// <summary>Lights the order it is at.</summary>
    public void Light(SpeedOrder place)
    {
        float angle = LeverRules.AngleOf(place);
        _light.localRotation = Quaternion.Euler(angle, 0f, 0f);
        _dialLight.localRotation = Quaternion.Euler(angle * Gear, 0f, 0f);
    }

    public void Remove() => _thing.Remove();
}
