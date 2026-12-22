using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

internal static class NoticeTests
{
    public static void Run()
    {
        ModVersion v013 = new(0, 1, 3), v020 = new(0, 2, 0), v021 = new(0, 2, 1), v100 = new(1, 0, 0);
        Check("notice: nothing to say when versions match", PeerNotices.VersionMismatch("Sam", v020, v020, true, true) == null);
        Show("an older friend, hands but no fingers", PeerNotices.VersionMismatch("Sam", v020, v013, true, false), "older", "0.1.3", "not fingers", "They need to update");
        Show("a slightly older friend", PeerNotices.VersionMismatch("Sam", v021, v020, true, true), "older", "They need to update");
        Show("a newer friend", PeerNotices.VersionMismatch("Sam", v020, v021, true, true), "newer", "desktop shortcut");
        Show("a friend whose hands can't be shown", PeerNotices.VersionMismatch("Sam", v020, v100, false, true), "newer", "won't see each other's hands");
        Show("no answer", PeerNotices.NoAnswer("Sam"), "doesn't answer");
        Check("version: compares by number, not text", new ModVersion(0, 10, 0).CompareTo(new ModVersion(0, 9, 9)) > 0 && v100.CompareTo(v021) > 0);
    }

    private static void Show(string name, string text, params string[] parts)
    {
        bool ok = text != null && text.StartsWith("Sam") && text.Length <= 170;
        foreach (string part in parts) ok &= text != null && text.Contains(part);
        Check($"notice: {name}", ok, text);
    }
}
