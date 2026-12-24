using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// What a passenger does at the outside cameras and at the bow. Each part has its own file and turns itself off on its
/// own if it fails: standing still at a camera, the heading on its screen, the lookout lamp, the copilot's buttons.
/// </summary>
internal static class Lookout
{
    private static readonly Feature[] Parts =
    {
        new("CameraStand", CameraStand.Tick, CameraStand.Reset), // First. The others ask it for the camera.
        new("CameraReadout", CameraReadout.Tick, CameraReadout.Reset),
        new("CameraLamp", CameraLamp.Tick, CameraLamp.Reset),
        new("CopilotPad", CopilotPad.Tick, CopilotPad.Reset),
    };

    public static void Bind(ConfigFile config)
    {
        CameraReadout.Bind(config);
        CameraLamp.Bind(config);
        CopilotPad.Bind(config);
    }

    public static void Register() => CameraLamp.Register();

    public static void Tick()
    {
        foreach (Feature part in Parts)
        {
            part.Tick();
        }
    }

    public static void Reset()
    {
        foreach (Feature part in Parts)
        {
            part.Reset();
        }
    }
}
