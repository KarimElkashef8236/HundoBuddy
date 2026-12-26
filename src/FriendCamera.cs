using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Takes the pictures of what a friend sees, with a camera at the eyes of their avatar. Nothing is sent for it: the
/// world around them is in your game as well.
///
/// It follows the head softly and never leans, because a picture that jerks with somebody else's head is hard to watch.
/// </summary>
internal static class FriendCamera
{
    // Not constants, so they can be tried out while the game runs.
    internal static int Width = 384, Height = 216;
    internal static float Fov = 62f, Furthest = 120f;
    /// <summary>The friend's own lamp shines in your game too, but hardly shows on a small picture.</summary>
    internal static float Lamp = 1.8f;
    private static float TurnsIn = 0.16f, MovesIn = 0.08f;

    private const float Jumps = 4f;       // Metres in one frame. That is no swimming.
    private const float LookAgain = 3f;

    /// <summary>How many were drawn, for tests in the game.</summary>
    internal static int Drawn;

    private static readonly List<Renderer> Face = new(), Found = new();
    private static readonly List<Canvas> Signs = new(); // Nitrox's name and bars above the head.
    private static Camera _camera;
    private static Light _lamp;
    private static RenderTexture _picture;
    private static GameObject _body;
    private static Vector3 _place;
    private static float _yaw, _down, _nextLook;
    private static bool _started;

    public static Texture Picture => _picture && _picture.IsCreated() ? _picture : null;

    /// <summary>Where it is now, for tests in the game.</summary>
    internal static Vector3 Place => _place;

    internal static Vector2 Look => new(_yaw, _down);

    /// <summary>Called every frame while a friend is watched.</summary>
    public static void Follow(Vector3 eyes, Quaternion head, float frame)
    {
        float yaw = _yaw;
        EyesRules.Level(head, ref yaw, out float down);
        if (!_started || (eyes - _place).sqrMagnitude > Jumps * Jumps)
        {
            _started = true;
            _place = eyes;
            _yaw = yaw;
            _down = down;
            return;
        }
        _place = Vector3.Lerp(_place, eyes, EyesRules.Share(frame, MovesIn));
        float share = EyesRules.Share(frame, TurnsIn);
        _yaw = Mathf.Repeat(_yaw + Mathf.DeltaAngle(_yaw, yaw) * share, 360f);
        _down += (down - _down) * share;
    }

    /// <summary>Somebody else is watched next, or the same one after a while.</summary>
    public static void Forget() => _started = false;

    /// <summary>Draws one picture. Gives how long that took in milliseconds, or -1 when it can't be done.</summary>
    public static float Draw(GameObject body, bool light, float now)
    {
        if (!Prepare())
        {
            return -1f;
        }
        _camera.transform.SetPositionAndRotation(_place, Quaternion.Euler(_down, _yaw, 0f));
        _camera.fieldOfView = Fov;
        _camera.farClipPlane = Furthest;
        FindFace(body, now);
        try
        {
            HideFace(); // Or the picture would show the inside of a head.
            Drawn++;
            return OutsideCamera.Render(_camera, _lamp, light ? Lamp : 0f);
        }
        finally
        {
            ShowFace();
        }
    }

    /// <summary>The way from the friend's eyes to what is at this place of the last picture, from 0 at the lower left to 1.</summary>
    public static bool TryRay(Vector2 place, out Ray ray)
    {
        ray = _camera ? _camera.ViewportPointToRay(place) : default;
        return _camera;
    }

    public static void Remove()
    {
        if (_camera)
        {
            _camera.targetTexture = null;
            Object.Destroy(_camera.gameObject);
        }
        _camera = null;
        _lamp = null;
        if (_picture)
        {
            _picture.Release();
            Object.Destroy(_picture);
        }
        _picture = null;
        _body = null;
        Face.Clear();
        Signs.Clear();
        _started = false;
    }

    private static bool Prepare()
    {
        if (_camera && _lamp && _picture && _picture.width == Width && _picture.height == Height)
        {
            return true;
        }
        bool started = _started;
        Remove();
        _started = started;
        _camera = OutsideCamera.Make("HundoBuddy friend's eyes", Width, Height, out _lamp, out _picture);
        return _camera;
    }

    // What a friend wears can change, so it is looked up again now and then.
    private static void FindFace(GameObject body, float now)
    {
        if (ReferenceEquals(body, _body) && now < _nextLook)
        {
            return;
        }
        _body = body;
        _nextLook = now + LookAgain;
        Face.Clear();
        body.GetComponentsInChildren(false, Signs);
        body.GetComponentsInChildren(false, Found);
        foreach (Renderer one in Found)
        {
            if (IsFace(one.name))
            {
                Face.Add(one);
            }
        }
        Found.Clear();
    }

    /// <summary>By what the game calls the parts of its divers, such as diveSuit_head_geo.</summary>
    internal static bool IsFace(string part) =>
        Has(part, "head") || Has(part, "mask") || Has(part, "helmet") || Has(part, "neck") || Has(part, "rebreather");

    private static bool Has(string part, string word) => part.IndexOf(word, System.StringComparison.OrdinalIgnoreCase) >= 0;

    // Whatever somebody else has hidden since the last look isn't ours to show again.
    private static void HideFace()
    {
        Face.RemoveAll(IsHidden);
        Signs.RemoveAll(IsOff);
        foreach (Renderer one in Face)
        {
            one.forceRenderingOff = true;
        }
        foreach (Canvas sign in Signs)
        {
            sign.enabled = false;
        }
    }

    private static void ShowFace()
    {
        foreach (Renderer one in Face)
        {
            one.forceRenderingOff = false;
        }
        foreach (Canvas sign in Signs)
        {
            sign.enabled = true;
        }
    }

    // Kept, so that no picture makes new ones.
    private static readonly System.Predicate<Renderer> IsHidden = one => !one || one.forceRenderingOff;
    private static readonly System.Predicate<Canvas> IsOff = sign => !sign || !sign.enabled;
}
