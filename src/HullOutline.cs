using UnityEngine;

namespace HundoBuddy;

/// <summary>The glowing outline of a vehicle at a free place on the hull: two soft lines around it, one lying and one standing.</summary>
internal sealed class HullOutline
{
    private const int Points = 48;

    private static float _width = 0.035f;
    private static Color _far = new(0.25f, 0.8f, 1f, 0.2f), _wait = new(1f, 0.65f, 0.2f, 0.4f), _ready = new(0.3f, 0.9f, 1f, 0.55f);
    private static float _breath = 0.25f; // How much it comes and goes, once in two seconds.

    private readonly GameObject _root;
    private readonly Material _look;

    public HullOutline(bool suit)
    {
        Suit = suit;
        _look = Markers.SolidMaterial(_far);
        _look.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        _look.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        _look.SetInt("_ZWrite", 0);
        _look.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
        _look.renderQueue = 3000;
        _root = new GameObject("HundoBuddyHullOutline");
        Line(suit, lying: true);
        Line(suit, lying: false);
    }

    public bool Suit { get; }

    private void Line(bool suit, bool lying)
    {
        var holder = new GameObject("Line");
        holder.transform.SetParent(_root.transform, false);
        var line = holder.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        line.sharedMaterial = _look;
        line.startWidth = line.endWidth = _width;
        line.numCornerVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = Points;
        for (int i = 0; i < Points; i++)
        {
            line.SetPosition(i, Point(suit, lying, i / (float)Points));
        }
    }

    /// <summary>
    /// One point of the outline, in the vehicle's own axes. The lying line goes around it as seen from above, the standing
    /// one as seen from the side, or from the front for the Prawn Suit.
    /// </summary>
    /// <param name="share">Once around, from 0 to 1.</param>
    internal static Vector3 Point(bool suit, bool lying, float share)
    {
        float angle = share * 2f * Mathf.PI, x = Rounded(Mathf.Cos(angle)), y = Rounded(Mathf.Sin(angle));
        if (suit)
        {
            return lying ? new Vector3(1.7f * x, 0.6f, 0.2f + 1.7f * y) : new Vector3(1.5f * x, 0.05f + 2.5f * y, 0f);
        }
        return lying ? new Vector3(1.7f * x, -0.3f, 0.25f + 2.2f * y) : new Vector3(0f, -0.15f + 1.05f * y, 0.25f + 2.2f * x);
    }

    /// <summary>Between a circle and a square.</summary>
    private static float Rounded(float value) => Mathf.Sign(value) * Mathf.Pow(Mathf.Abs(value), 0.7f);

    public void Show(Pose ship, Vector3 place, HullApproach.State state)
    {
        if (!_root)
        {
            return;
        }
        if (!_root.activeSelf)
        {
            _root.SetActive(true);
        }
        _root.transform.SetPositionAndRotation(HullRide.Outside(ship, place), ship.rotation * HullPlaces.Facing);
        Color color = state == HullApproach.State.Ready ? _ready : state == HullApproach.State.Far ? _far : _wait;
        color.a *= 1f - _breath * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI));
        _look.SetColor(ShaderPropertyID._Color, color);
    }

    public void Hide()
    {
        if (_root && _root.activeSelf)
        {
            _root.SetActive(false);
        }
    }

    public void Remove()
    {
        if (_root) Object.Destroy(_root);
        if (_look) Object.Destroy(_look);
    }
}
