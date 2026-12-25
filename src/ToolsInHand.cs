using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>Hand tools in VR: they work where your hand points. On a monitor nothing changes.</summary>
internal static class ToolsInHand
{
    public static void Bind(ConfigFile config)
    {
        ToolWheel.Bind(config);
        ToolThrow.Bind(config);
        ToolAim.Bind(config);
    }

    public static void Register()
    {
        if (!Hooks.SubmersedVr)
        {
            return;
        }
        ToolWheel.Register();
        ToolThrow.Register();
        ToolAim.Register();
        PdaHand.Register();
        CannonPress.Register();
    }

    public static void Tick()
    {
    }

    public static void Reset()
    {
        ToolWheel.Reset();
        ToolThrow.Reset();
    }
}
