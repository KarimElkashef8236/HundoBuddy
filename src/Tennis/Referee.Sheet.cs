using System.Globalization;
using System.Text;

namespace HundoBuddy.Tennis;

/// <summary>
/// The whole match as numbers: for a friend who missed something, for the file, and for the checksum. All three go over the
/// same list, so there is nothing that one of them could forget.
/// </summary>
internal sealed partial class Referee
{
    private const string Version = "r1"; // Changes with the list below. Then an old sheet isn't read any more.
    private const int Many = 1 << 24;

    // The highest number at each place, in the order of Fill. A sheet with a higher one isn't ours.
    private static readonly int[] Highest =
    {
        (int)PlayMode.Machine, (int)ServeRules.Strict, 7, 1, (int)Side.B,
        (int)Phase.Over, (int)Phase.Over, (int)Side.B, (int)Side.B, (int)Side.B, (int)Side.B,
        (1 << 10) - 1, 255, Many, Many, Many, Many, (1 << 18) - 1, Many, Many, Many, Many,
        (int)Verdict.Stopped, (int)Side.B, 255,
    };

    private readonly int[] _fields = new int[Highest.Length];

    private void Fill()
    {
        int i = 0;
        _fields[i++] = (int)Rules.Mode;
        _fields[i++] = (int)Rules.Serve;
        _fields[i++] = Rules.BestOf;
        _fields[i++] = Rules.ChangeEnds ? 1 : 0;
        _fields[i++] = (int)Rules.First;
        _fields[i++] = (int)_now.Phase;
        _fields[i++] = (int)_now.Back;
        _fields[i++] = (int)_now.Striker;
        _fields[i++] = (int)_now.Result;
        _fields[i++] = (int)_now.Holder;
        _fields[i++] = (int)_now.FastestBy;
        _fields[i++] = (_now.IsNet ? 1 : 0) | (_now.GoesOver ? 2 : 0) | (_now.IsUnready ? 4 : 0) | (_now.IsSecond ? 8 : 0)
            | (_now.IsReadyA ? 16 : 0) | (_now.IsReadyB ? 32 : 0) | (_now.IsWarnedA ? 64 : 0) | (_now.IsWarnedB ? 128 : 0)
            | (_now.AreEndsChanged ? 256 : 0) | (_now.WasStopped ? 512 : 0);
        _fields[i++] = _now.Excuse;
        _fields[i++] = _now.Rallies;
        _fields[i++] = _now.Strokes;
        _fields[i++] = _now.Landed;
        _fields[i++] = _now.Kmh;
        _fields[i++] = _now.Pauses;
        _fields[i++] = _now.Longest;
        _fields[i++] = _now.FastestKmh;
        _fields[i++] = _now.AcesA;
        _fields[i++] = _now.AcesB;
        _fields[i++] = (int)_now.LastCall.Verdict;
        _fields[i++] = (int)_now.LastCall.For;
        _fields[i] = _now.LastCall.Why;
    }

    private void Take(int[] fields)
    {
        int i = 0;
        Rules = new MatchRules
        {
            Mode = (PlayMode)fields[i++], Serve = (ServeRules)fields[i++], BestOf = (byte)fields[i++], ChangeEnds = fields[i++] == 1,
            First = (Side)fields[i++],
        };
        _now = new State
        {
            Phase = (Phase)fields[i++], Back = (Phase)fields[i++], Striker = (Side)fields[i++], Result = (Side)fields[i++],
            Holder = (Side)fields[i++], FastestBy = (Side)fields[i++],
        };
        int flags = fields[i++];
        _now.IsNet = (flags & 1) != 0;
        _now.GoesOver = (flags & 2) != 0;
        _now.IsUnready = (flags & 4) != 0;
        _now.IsSecond = (flags & 8) != 0;
        _now.IsReadyA = (flags & 16) != 0;
        _now.IsReadyB = (flags & 32) != 0;
        _now.IsWarnedA = (flags & 64) != 0;
        _now.IsWarnedB = (flags & 128) != 0;
        _now.AreEndsChanged = (flags & 256) != 0;
        _now.WasStopped = (flags & 512) != 0;
        _now.Excuse = (byte)fields[i++];
        _now.Rallies = fields[i++];
        _now.Strokes = fields[i++];
        _now.Landed = fields[i++];
        _now.Kmh = fields[i++];
        _now.Pauses = fields[i++];
        _now.Longest = fields[i++];
        _now.FastestKmh = fields[i++];
        _now.AcesA = fields[i++];
        _now.AcesB = fields[i++];
        _now.LastCall = new Call { Verdict = (Verdict)fields[i++], For = (Side)fields[i++], Why = (byte)fields[i] };
    }

    /// <summary>A match with no way on would lock both players into it, so a sheet that says so isn't believed.</summary>
    private bool IsPlayable => Rules.BestOf % 2 == 1 && Rules.First != Side.None && _now.Holder != Side.None
        && Rules.Mode != PlayMode.Unused && (!IsRally || _now.Striker != Side.None)
        && (_now.Phase == Phase.Paused || _now.Pauses == 0) && _now.Back is not (Phase.Toss or Phase.Called or Phase.Paused);

    public uint Checksum()
    {
        Fill();
        uint hash = 2166136261;
        foreach (int field in _fields)
        {
            for (int shift = 0; shift < 32; shift += 8)
            {
                hash = (hash ^ ((uint)field >> shift & 0xFF)) * 16777619;
            }
        }
        for (int i = 0; i < _points.Count; i++)
        {
            hash = (hash ^ (uint)_points[i]) * 16777619;
        }
        return hash >> 24 ^ hash & 0xFFFFFF;
    }

    /// <summary>"r1,0,1,3,...,21.f3a601,9f03bc": letters, digits, commas and one dot, so it fits into any other text.</summary>
    public string ToSheet()
    {
        uint checksum = Checksum(); // Fills the list, too.
        var text = new StringBuilder(Version, 128);
        foreach (int field in _fields)
        {
            text.Append(',').Append(field.ToString(CultureInfo.InvariantCulture));
        }
        _points.Write(text.Append(','));
        return text.Append(',').Append(checksum.ToString("x6", CultureInfo.InvariantCulture)).ToString();
    }

    public bool TryReadSheet(string sheet)
    {
        string[] parts = (sheet ?? "").Split(',');
        int count = Highest.Length;
        if (parts.Length != count + 3 || parts[0] != Version)
        {
            return false;
        }
        var fields = new int[count];
        for (int i = 0; i < count; i++)
        {
            if (!int.TryParse(parts[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out fields[i]) || fields[i] > Highest[i])
            {
                return false;
            }
        }
        var read = new Referee(default);
        read.Take(fields);
        if (!read.IsPlayable || !read._points.TryRead(parts[count + 1], read.Rules)
            || read.Checksum().ToString("x6", CultureInfo.InvariantCulture) != parts[count + 2])
        {
            return false;
        }
        CopyFrom(read);
        return true;
    }
}
