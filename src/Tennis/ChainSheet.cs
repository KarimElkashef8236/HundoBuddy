using System;
using System.Globalization;
using System.Text;

namespace HundoBuddy.Tennis;

/// <summary>
/// The whole match as text, for a friend who missed something, and for the file. Only one PC at a time can add messages, so
/// after any cut one match is always a beginning of the other. The longer one counts, and nothing is lost.
///
/// "count|checksum|referee|rest". The rest is what the referee doesn't know: the last ball struck and the open asks.
/// </summary>
internal sealed partial class TennisChain
{
    private const double LongestAnswer = 3.0;
    private const int RestFields = 15, AskFields = 9;

    private bool _owesSheet;            // The friend has less than I do.
    private double _owesSince = double.NaN; // Not looked at yet.
    private int _behindCount = -1;      // The friend's beats have been behind this many messages of mine ...
    private double _behindSince;        // ... since then.

    /// <summary>
    /// True as long as the sheet has to be sent, about once a second: a gap that is older than a second, two different
    /// matches, or a friend who has less than I do and can't get it any other way. To be asked in every frame.
    /// </summary>
    public bool IsStuck(double now)
    {
        bool isGap = _ahead > Count && now - _aheadSince > LongestGap;
        if (isGap)
        {
            // The sheets decide now. What came too early may be from a match that is gone, say from before the friend started
            // the game again, and must not mix with what he says after that.
            Array.Clear(_heldCount, 0, MostHeld);
        }
        if (_owesSheet)
        {
            _owesSince = double.IsNaN(_owesSince) ? now : _owesSince;
            _owesSheet = now - _owesSince < LongestAnswer; // If it doesn't get there, his next one asks again.
        }
        return _isTroubled || _owesSheet || isGap;
    }

    /// <summary>
    /// With every beat of the friend: does he have the same match? It also finds a last message that got lost. Nothing would
    /// ever come after that one, because it is the turn of whoever didn't get it.
    /// </summary>
    public Arrival TakeBeat(byte n, uint checksum, double now)
    {
        int away = n == 0 ? -Count : AwayFrom(n);
        if (away > 0)
        {
            SeenUpTo(Count + away, now);
            return Arrival.Early;
        }
        if (away == 0)
        {
            bool isSame = checksum == ChecksumNow();
            _isTroubled &= !isSame;
            _owesSheet = false;
            _behindCount = -1;
            return isSame ? Arrival.Known : Trouble($"The matches differ after message {Count}.");
        }
        if (_behindCount != Count)
        {
            _behindCount = Count;
            _behindSince = now;
        }
        else if (now - _behindSince > LongestGap)
        {
            Owe();
        }
        return Arrival.Known;
    }

    private void Owe()
    {
        _owesSince = _owesSheet ? _owesSince : double.NaN;
        _owesSheet = true;
    }

    public string ToSheet()
    {
        var text = new StringBuilder(400);
        text.Append(Number(Count)).Append('|').Append(Number(ChecksumNow())).Append('|').Append(Truth.ToSheet()).Append('|');
        Seven hit = Codec.Pack(_lastHit, 0);
        Add(text, _hitAt);
        Add(text, _newsAt);
        Add(text, (int)_lastHit.Launch.By);
        Add(text, _lastHit.N);
        Add(text, (uint)hit.A);
        Add(text, (uint)hit.B);
        Add(text, (uint)hit.C);
        Add(text, (uint)hit.D);
        Add(text, (uint)hit.E);
        Add(text, (uint)hit.F);
        Add(text, (uint)hit.G);
        Add(text, _numbersA.Newest);
        Add(text, _numbersA.DoneBits);
        Add(text, _numbersB.Newest);
        text.Append(Number(_numbersB.DoneBits));
        for (int i = 0; i < _askCount; i++)
        {
            ref OpenAsk open = ref _asks[i];
            text.Append(';');
            Add(text, (int)open.By);
            Add(text, open.Ask.Number);
            Add(text, (int)open.Ask.What);
            Add(text, open.Ask.Why);
            Add(text, (int)open.Ask.Fix);
            Add(text, open.Ask.About);
            Add(text, open.Seen);
            Add(text, open.IsAgreed ? 1 : 0);
            text.Append(Number(open.AgreeNumber));
        }
        return text.ToString();
    }

    private static string Number(long number) => number.ToString(CultureInfo.InvariantCulture);

    private static void Add(StringBuilder text, long number) => text.Append(Number(number)).Append(',');

    /// <summary>
    /// The friend's match, or the one from the file. A longer one is ours from now on. Whatever isn't a sheet changes nothing.
    /// After true, whatever was worked out from the last hit is old.
    /// </summary>
    /// <param name="friendWinsTies">Only for two matches of the same length that differ, which should never happen. One PC has to
    /// say true and the other false.</param>
    /// <returns>True when it was longer and is ours now.</returns>
    public bool TakeSheet(string sheet, bool friendWinsTies)
    {
        if (!TryRead(sheet, out Read read))
        {
            Report("A sheet that can't be read.");
            return false;
        }
        bool isSame = read.Count == Count && read.Checksum == ChecksumNow();
        bool isLonger = read.Count > Count || (read.Count == Count && !isSame && friendWinsTies);
        if (isLonger)
        {
            Truth.CopyFrom(_try);
            Count = read.Count;
            _lastHit = read.LastHit;
            _lastBy = Side.None;
            _mineCount = 0;
            LastFlight = null;
            _hitAt = read.HitAt;
            _newsAt = read.NewsAt;
            _behindCount = -1;
            _owesSheet = false;
        }
        else if (!isSame)
        {
            Owe(); // Mine counts, and he needs it.
        }
        // If there really is more than that, his next message or beat tells.
        Array.Clear(_heldCount, 0, MostHeld);
        _ahead = Count;
        _isTroubled = false;
        LearnAsks(read);
        return isLonger;
    }

    /// <summary>
    /// What is done with on one PC is done with on both, and what only he knows is new here. A sheet can be older than the last
    /// asks, so one that isn't in there says nothing.
    /// </summary>
    private void LearnAsks(in Read read)
    {
        _numbersA.Learn(read.NewestA, read.DoneA);
        _numbersB.Learn(read.NewestB, read.DoneB);
        for (int i = _askCount - 1; i >= 0; i--)
        {
            if (Numbers(_asks[i].By).IsDone(_asks[i].Ask.Number))
            {
                Close(i);
            }
        }
        foreach (OpenAsk open in read.Asks)
        {
            int known = Find(open.By, open.Ask.Number);
            if (known >= 0)
            {
                _asks[known].IsAgreed |= open.IsAgreed;
            }
            else if (IsEnded(open.By, open.Ask))
            {
                Numbers(open.By).SetDone(open.Ask.Number);
            }
            else if (!Numbers(open.By).IsDone(open.Ask.Number))
            {
                Remember(open.By, open.Ask, open.Seen); // One of mine that I don't know is from before I started the game again.
            }
        }
        DropOld();
    }

    // ---------- Reading ----------

    private struct Read
    {
        public int Count, HitAt, NewsAt;
        public uint Checksum, DoneA, DoneB;
        public byte NewestA, NewestB;
        public HitMessage LastHit;
        public OpenAsk[] Asks;
    }

    /// <summary>The referee of it is in _try after that.</summary>
    private bool TryRead(string sheet, out Read read)
    {
        read = default;
        string[] parts = (sheet ?? "").Split('|');
        if (parts.Length != 4 || !TryNumbers(parts[0], 1, int.MaxValue, out long[] count) || !TryNumbers(parts[1], 1, Codec.ChecksumMask, out long[] checksum))
        {
            return false;
        }
        string[] rest = parts[3].Split(';');
        if (!TryNumbers(rest[0], RestFields, uint.MaxValue, out long[] n) || rest.Length - 1 > MostAsks || !TryReadHit(n, out read.LastHit)
            || n[0] > count[0] || n[1] > count[0] || n[11] > 255 || n[13] > 255)
        {
            return false;
        }
        read.Count = (int)count[0];
        read.Checksum = (uint)checksum[0];
        read.HitAt = (int)n[0];
        read.NewsAt = (int)n[1];
        read.NewestA = (byte)n[11];
        read.DoneA = (uint)n[12];
        read.NewestB = (byte)n[13];
        read.DoneB = (uint)n[14];
        read.Asks = new OpenAsk[rest.Length - 1];
        for (int i = 0; i < read.Asks.Length; i++)
        {
            if (!TryReadAsk(rest[i + 1], out read.Asks[i]))
            {
                return false;
            }
        }
        return _try.TryReadSheet(parts[2]) && (_try.Checksum() & Codec.ChecksumMask) == read.Checksum
            && (read.LastHit.Launch.By != Side.None || !ChainRules.IsRally(_try.Phase));
    }

    private static bool TryReadHit(long[] n, out HitMessage hit)
    {
        hit = default;
        if (n[2] == 0)
        {
            return true; // Nobody has struck a ball yet.
        }
        var packed = new Seven { A = n[4], B = n[5], C = n[6], D = n[7], E = n[8], F = n[9], G = n[10] };
        return n[2] <= (long)Side.B && n[3] <= 255 && Codec.TryRead((byte)n[3], packed, 0, (Side)n[2], out hit);
    }

    private static bool TryReadAsk(string text, out OpenAsk open)
    {
        open = default;
        if (!TryNumbers(text, AskFields, int.MaxValue, out long[] n) || n[0] is < 1 or > (long)Side.B || n[1] is < 1 or > 255
            || n[2] is < (long)AskKind.Pause or > (long)AskKind.TakeBall || n[3] > 63 || n[4] > (long)FixTo.OneMoreBack || n[5] > 255 || n[8] > 255)
        {
            return false;
        }
        open.By = (Side)n[0];
        open.Ask = new AskMessage { Number = (byte)n[1], What = (AskKind)n[2], Why = (byte)n[3], Fix = (FixTo)n[4], About = (byte)n[5] };
        open.Seen = (int)n[6];
        open.IsAgreed = n[7] == 1;
        open.AgreeNumber = (byte)n[8];
        return true;
    }

    private static bool TryNumbers(string text, int count, long most, out long[] numbers)
    {
        string[] parts = text.Split(',');
        numbers = new long[count];
        for (int i = 0; i < count; i++)
        {
            if (parts.Length != count || !long.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]) || numbers[i] > most)
            {
                return false;
            }
        }
        return true;
    }
}
