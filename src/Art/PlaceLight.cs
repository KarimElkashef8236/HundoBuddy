using UnityEngine;

namespace HundoBuddy.Art;

/// <summary>
/// Lets the light of the place that a thing stands in fall on it: the ship's rooms, a base, the lifepod or the sea.
///
/// The game's SkyApplier looks for that place when it starts, but only if it has no light yet. The game goes through all
/// of them once per picture, too, and when it comes to a new one before that one has started, it gives it the light of the
/// sea. Then the thing stayed dark aboard for good. So this looks again, when the thing hangs where it belongs.
/// </summary>
internal sealed class PlaceLight : MonoBehaviour
{
    public static SkyApplier FallOn(GameObject thing, Renderer[] drawn)
    {
        var light = thing.AddComponent<SkyApplier>();
        light.renderers = drawn;
        thing.AddComponent<PlaceLight>();
        return light;
    }

    private void Start()
    {
        var light = GetComponent<SkyApplier>();
        if (light && !light.InspectorEnvironmentSky) // Or it has been told already where it is.
        {
            light.SetSky(light.anchorSky);
        }
        Destroy(this);
    }
}
