using System.Reflection;

namespace HundoBuddy;

internal static partial class NitroxBridge
{
    /// <summary>What pulling a friend out needs from Nitrox.</summary>
    internal static class Rescues
    {
        private static PropertyInfo _pod;

        internal static bool ResolvePod()
        {
            if (_pod == null && Resolve())
            {
                _pod = Prop(_remotePlayerType, "EscapePod");
            }
            return _pod != null;
        }

        /// <summary>The lifepod this friend is in, or null.</summary>
        public static EscapePod PodOf(object remote) => remote != null && ResolvePod() ? _pod.GetValue(remote) as EscapePod : null;
    }
}
