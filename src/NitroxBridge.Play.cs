using System;
using System.Reflection;

namespace HundoBuddy;

// What Playtime needs from Nitrox: what a friend has just scanned.
internal static partial class NitroxBridge
{
    private static bool _scansResolved;
    private static PropertyInfo _scanType, _scanTypeName, _scanUnlocked, _scanFull, _scanAgain;

    /// <summary>Resolves everything here once, or throws with what is missing.</summary>
    internal static bool ResolveScans()
    {
        if (!_scansResolved)
        {
            Type scan = Need(ModelSn, "Nitrox.Model.Subnautica.Packets.PDAScanFinished");
            _scanType = Prop(scan, "TechType");
            _scanTypeName = Prop(_scanType.PropertyType, "Name");
            _scanUnlocked = Prop(scan, "UnlockedAmount");
            _scanFull = Prop(scan, "FullyResearched");
            _scanAgain = Prop(scan, "WasAlreadyResearched");
            _scansResolved = true;
        }
        return true;
    }

    /// <summary>Reads Nitrox's news that a friend has scanned something. False when it was nothing new.</summary>
    /// <param name="found">How many pieces of it are scanned now. Means nothing when it is complete.</param>
    public static bool ReadScan(object packet, out TechType type, out int found, out bool complete)
    {
        type = TechType.None;
        found = 0;
        complete = false;
        if (!ResolveScans() || (bool)_scanAgain.GetValue(packet)
            || !Enum.TryParse((string)_scanTypeName.GetValue(_scanType.GetValue(packet)), out type))
        {
            return false;
        }
        found = (int)_scanUnlocked.GetValue(packet);
        complete = (bool)_scanFull.GetValue(packet);
        return true;
    }
}
