using System.Diagnostics;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Takes the small pictures of the water behind, below and above the Cyclops.
///
/// It is a camera that never runs by itself: it draws one picture when it is told to. All it can leave out, it leaves
/// out, because in a headset the whole scene is already drawn twice. It looks away from the ship, so hardly any of the
/// ship has to be drawn, only at what is near, without shadows and with the simpler shapes meant for far away.
///
/// The game's own three outside cameras can't be used. All of them look towards the bow, and looking around turns them.
/// </summary>
internal static class OutsideCamera
{
    // Not constants, so that what a picture costs can be measured with other values while the game runs.
    internal static int Width = 320, Height = 180;
    internal static float Furthest = 100f, Shadows = 0f, Detail = 0.7f;
    /// <summary>At night 1.5 showed next to nothing, and 8 burnt out what is close.</summary>
    internal static float Lamp = 3.5f;

    /// <summary>How many were drawn, for tests in the game.</summary>
    internal static int Drawn;

    private const float LampReach = 40f, LampAngle = 85f;

    /// <summary>Where the camera hangs in the ship's axes, how far it looks down, and how much it sees from top to bottom.</summary>
    internal readonly struct Pose
    {
        public readonly Vector3 Place;
        public readonly float Down, Fov;
        /// <summary>Whether it looks towards the stern instead of the bow.</summary>
        public readonly bool Astern;

        public Pose(Vector3 place, float down, float fov, bool astern)
        {
            Place = place;
            Down = down;
            Fov = fov;
            Astern = astern;
        }
    }

    // Just under the tail; behind the keel, where the hull is higher, so it stays out of the ground when the keel touches
    // it; and in front of the masts on the tower.
    private static readonly Pose Stern = new(new Vector3(-0.07f, -1.95f, 27.1f), 12f, 55f, true);
    private static readonly Pose Bottom = new(new Vector3(-0.05f, -5.7f, 9f), 65f, 60f, false);
    private static readonly Pose Top = new(new Vector3(-0.05f, 7.6f, -5.4f), -65f, 60f, false);

    private static Camera _camera;
    private static Light _lamp;
    private static RenderTexture _picture;

    /// <summary>The last picture, or null when there is none, also when the graphics card has lost it.</summary>
    public static Texture Picture => _picture && _picture.IsCreated() ? _picture : null;

    internal static Pose PoseOf(OutsideWay way) => way switch
    {
        OutsideWay.Below => Bottom,
        OutsideWay.Above => Top,
        _ => Stern,
    };

    /// <summary>Draws one picture. Gives how long that took in milliseconds, or -1 when it can't be done.</summary>
    internal static float Draw(SubRoot ship, OutsideWay way)
    {
        if (!ship || !Prepare())
        {
            return -1f;
        }
        Pose pose = PoseOf(way);
        Transform hull = ship.transform;
        _camera.transform.SetPositionAndRotation(hull.TransformPoint(pose.Place),
            hull.rotation * Quaternion.Euler(pose.Down, pose.Astern ? 0f : 180f, 0f));
        _camera.fieldOfView = pose.Fov;
        _camera.farClipPlane = Furthest;

        Drawn++;
        return Render(_camera, _lamp, Lamp);
    }

    /// <summary>Draws one picture with as little work as possible. Gives how long that took in milliseconds.</summary>
    internal static float Render(Camera camera, Light light, float brightness)
    {
        var clock = Stopwatch.StartNew();
        float shadows = QualitySettings.shadowDistance, detail = QualitySettings.lodBias;
        try
        {
            QualitySettings.shadowDistance = Shadows;
            QualitySettings.lodBias = Detail;
            // Only while this picture is drawn, so neither you, your friend nor any creature ever sees this light.
            light.intensity = brightness;
            light.enabled = brightness > 0f;
            camera.Render();
        }
        finally
        {
            light.enabled = false;
            QualitySettings.shadowDistance = shadows;
            QualitySettings.lodBias = detail;
        }
        return (float)clock.Elapsed.TotalMilliseconds;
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
    }

    private static bool Prepare()
    {
        if (_camera && _lamp && _picture && _picture.width == Width && _picture.height == Height)
        {
            return true;
        }
        Remove();
        _camera = Make("HundoBuddy outside", Width, Height, out _lamp, out _picture);
        return _camera;
    }

    /// <summary>A camera that only draws when told to, under water like the game's own. Null when that can't be done.</summary>
    internal static Camera Make(string name, int width, int height, out Light light, out RenderTexture picture)
    {
        light = null;
        picture = null;
        Camera main = MainCamera.camera;
        WaterscapeVolumeOnCamera water = main ? main.GetComponent<WaterscapeVolumeOnCamera>() : null;
        if (!water || !water.settings)
        {
            Plugin.LogOnce("outside-camera", "Couldn't find how the game draws its water, so the small screens at the helm show no picture.");
            return null;
        }
        // Without a see-through part. What the game leaves in there would make the picture see-through on the screen.
        RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
            ? RenderTextureFormat.RGB111110Float
            : RenderTextureFormat.ARGBHalf;
        picture = new RenderTexture(width, height, 24, format) { name = name + " picture" };

        // On its own and not under the ship, where the game and others look for the ship's lights.
        var made = new GameObject(name + " camera");
        made.SetActive(false);
        Camera camera = made.AddComponent<Camera>();
        camera.enabled = false;
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.targetTexture = picture;
        camera.renderingPath = main.actualRenderingPath;
        camera.allowHDR = true;
        camera.allowMSAA = false;
        camera.useOcclusionCulling = false;
        camera.depthTextureMode = DepthTextureMode.Depth;
        camera.nearClipPlane = 0.3f;
        camera.clearFlags = main.clearFlags;
        camera.backgroundColor = main.backgroundColor;
        // What you see yourself, less what only belongs in rooms and menus.
        camera.cullingMask = main.cullingMask & ~LayerMask.GetMask("Viewmodel", "UI");
        if (XRSettings.enabled)
        {
            XRDevice.DisableAutoXRCameraTracking(camera, true);
        }
        made.AddComponent<OutsideWater>().Water = water.settings;

        var lamp = new GameObject("Lamp");
        lamp.transform.SetParent(made.transform, false);
        light = lamp.AddComponent<Light>();
        light.enabled = false;
        light.type = LightType.Spot;
        light.range = LampReach;
        light.spotAngle = LampAngle;
        light.shadows = LightShadows.None;
        made.SetActive(true);
        return camera;
    }
}

/// <summary>
/// Puts the game's water into the outside picture. The game's own component for this takes the camera to be in the same
/// dry room as you are.
///
/// What it sets for all cameras is set again by the main camera before that draws.
/// </summary>
internal sealed class OutsideWater : MonoBehaviour
{
    public WaterscapeVolume Water;

    private Camera _camera;

    private void Awake() => _camera = GetComponent<Camera>();

    private void OnPreCull()
    {
        Water.PreRender(_camera);
        Shader.SetGlobalMatrix(ShaderPropertyID._Camera2World, _camera.cameraToWorldMatrix);
    }

    private void OnPostRender() => Water.PostRender(_camera);

    [ImageEffectOpaque]
    private void OnRenderImage(RenderTexture source, RenderTexture destination) =>
        Water.RenderImage(_camera, false, source, destination);
}
