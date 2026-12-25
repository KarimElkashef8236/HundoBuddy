using System;
using System.Reflection;

namespace HundoBuddy;

internal static partial class NitroxBridge
{
    /// <summary>What the Seamoth and the Prawn Suit with two players need from Nitrox.</summary>
    internal static class Vehicles
    {
        /// <summary>The Seamoth or Prawn Suit this friend sits in, or null.</summary>
        public static Vehicle Of(object remote) => ResolveRemote() && remote != null ? _rpVehicle.GetValue(remote) as Vehicle : null;

        // ---------- Rocks ----------

        private static PropertyInfo _pieces;

        internal static bool ResolveRocks()
        {
            _pieces ??= Prop(Need(ModelSn, "Nitrox.Model.Subnautica.DataStructures.GameLogic.Entities.Metadata.DrillableMetadata"), "ChunkHealth");
            return true;
        }

        /// <summary>What is left of each piece of a big rock, out of a message about it. The message's own list, not a copy.</summary>
        public static float[] PiecesOf(object metadata) => ResolveRocks() ? _pieces.GetValue(metadata) as float[] : null;

        // ---------- Sounds ----------

        private static Type _soundListType;
        private static MethodInfo _isShared;

        internal static bool ResolveSounds()
        {
            _soundListType ??= Need(Model, "Nitrox.Model.GameLogic.FMOD.FMODWhitelist");
            _isShared ??= _soundListType.GetMethod("IsWhitelisted", new[] { typeof(string) }) ?? throw Missing("FMODWhitelist.IsWhitelisted");
            return true;
        }

        /// <summary>
        /// Whether Nitrox passes this sound on by itself. Then your friend's game has already sent it, and playing it here
        /// would send it round once more. Also true when there is no telling.
        /// </summary>
        public static bool SharesSound(string path)
        {
            object list = null;
            return !Resolve() || !ResolveSounds() || Locate(_soundListType, ref list) == null
                   || (bool)_isShared.Invoke(list, new object[] { path });
        }

        // ---------- Launching ----------

        private static PropertyInfo _launcher;

        internal static bool ResolveLaunch()
        {
            _launcher ??= Prop(Need(ModelSn, "Nitrox.Model.Subnautica.Packets.VehicleUndocking"), "PlayerId");
            return true;
        }

        /// <summary>Who launches, out of the message about it.</summary>
        public static ushort LauncherOf(object packet) => ResolveLaunch() ? (ushort)_launcher.GetValue(packet) : (ushort)0;
    }
}
