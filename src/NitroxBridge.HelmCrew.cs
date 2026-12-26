using System.Reflection;

namespace HundoBuddy;

// Who is allowed to move the ship, for handing over the wheel.
internal static partial class NitroxBridge
{
    private static bool _firmResolved;
    private static MethodInfo _hasFirmLock;

    internal static bool ResolveFirmLock()
    {
        if (!_firmResolved && ResolveCreatures())
        {
            _firmResolved = true;
            _hasFirmLock = _ownershipType.GetMethod("HasExclusiveLock", new[] { _entityId.FieldType })
                           ?? throw Missing("SimulationOwnership.HasExclusiveLock");
        }
        return _hasFirmLock != null;
    }

    /// <summary>Whether this game has the ship the way a pilot has it, so that nobody else can sit down at the helm.</summary>
    public static bool HoldsFirmly(object id) => id != null && ResolveFirmLock() && (bool)_hasFirmLock.Invoke(Ownership(), new[] { id });

    /// <summary>Goes on moving the ship, but anybody may sit down at the helm. Nitrox does this when a pilot gets up.</summary>
    public static void HoldLoosely(object id) => _requestLock.Invoke(Ownership(), new[] { id, _politeLock });
}
