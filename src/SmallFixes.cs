using HarmonyLib;

namespace HundoBuddy;

/// <summary>
/// The hooks of the smaller fixes. Each has its own file, which says what goes wrong and why the fix works.
/// </summary>
internal static class SmallFixes
{
    private const string RemotePlayer = "NitroxClient.GameLogic.RemotePlayer";

    /// <summary>Called once, while Hooks.Initialize runs.</summary>
    public static void Register()
    {
        // Friends walking inside a Cyclops. See RemoteMotion and CyclopsWalk.
        Hooks.Add(Hooks.Client, RemotePlayer, "UpdatePositionInCyclops", typeof(RemoteMotion),
            prefix: nameof(RemoteMotion.InCyclops_Prefix), postfix: nameof(RemoteMotion.InCyclops_Postfix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.CyclopsPawn", "MaintainPosition", typeof(RemoteMotion),
            postfix: nameof(RemoteMotion.MaintainPosition_Postfix));

        // Riding along is as smooth as driving, and so is walking aboard. See SmoothRide and SmoothStride.
        SmoothRide.Register();
        SmoothStride.Register();

        // Everything about the Cyclops itself. See ShipFeatures.
        ShipFeatures.Register();
        // The Seaglide, tools, vehicles and the world around the ship. See DiveFeatures.
        DiveFeatures.Register();
        CrewFeatures.Register();

        // Keep friends in the vehicle they just got into. RemoteMotion's prefixes ask it. See VehicleSeats.
        Hooks.Add(Hooks.Client, RemotePlayer, "SetVehicle", typeof(VehicleSeats), postfix: nameof(VehicleSeats.SetVehicle_Postfix));
        NitroxBridge.SessionEnded += VehicleSeats.Clear;

        // Fish don't eat a friend who was knocked out. See FriendBody.
        FriendBody.Register();

        // Walk over small steps again. See StepHeightFix.
        Hooks.Add(Hooks.Client, "NitroxClient.MonoBehaviours.Cyclops.CyclopsMotor", "Initialize", typeof(StepHeightFix),
            postfix: nameof(StepHeightFix.Initialize_Postfix));

        // Hear and see a friend's crafting. See CrafterFix.
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Spawning.Metadata.Processor.CrafterMetadataProcessor", "ProcessMetadata", typeof(CrafterFix),
            postfix: nameof(CrafterFix.ProcessMetadata_Postfix));

        // Start the laser cutter's glow on the door. See CutterGlowFix.
        Hooks.Add(Hooks.Game, "LaserCutObject", "OnEnable", typeof(CutterGlowFix), postfix: nameof(CutterGlowFix.OnEnable_Postfix));

        // Put a friend's hands on the controls while your PDA is open. See RemoteGripFix.
        Hooks.Add(Hooks.Game, "ArmsController", "Reconfigure", typeof(RemoteGripFix), postfix: nameof(RemoteGripFix.Reconfigure_Postfix));

        if (Hooks.SubmersedVr)
        {
            // Let a friend's stasis shot fly where they aimed. See RemoteShotFix.
            Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.BulletManager", "ShootStasisSphere", typeof(RemoteShotFix),
                prefix: nameof(RemoteShotFix.RemoteShot_Prefix), finalizer: nameof(RemoteShotFix.RemoteShot_Finalizer));
            Hooks.Add(Hooks.Game, "StasisSphere", "Shoot", typeof(RemoteShotFix),
                prefix: nameof(RemoteShotFix.Shoot_Prefix), priority: Priority.Last);
        }
    }
}
