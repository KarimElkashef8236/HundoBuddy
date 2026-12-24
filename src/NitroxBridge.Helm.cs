using System;

namespace HundoBuddy;

// Where another player sits. Used by RemoteVrHands, for the pilot's hands.
internal static partial class NitroxBridge
{
    /// <summary>
    /// Asks which Cyclops helm this player sits at. Made once per avatar, because it is asked every frame. Null when
    /// this Nitrox can't say.
    /// </summary>
    public static Func<PilotingChair> HelmWatcher(object remote) =>
        ResolveRemote() && remote != null && _rpChair.PropertyType == typeof(PilotingChair)
            ? (Func<PilotingChair>)Delegate.CreateDelegate(typeof(Func<PilotingChair>), remote, _rpChair.GetGetMethod())
            : null;
}
