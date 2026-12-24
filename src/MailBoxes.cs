using System.Collections.Generic;

namespace HundoBuddy;

/// <summary>
/// The mails that wait to be sent, cut into pieces.
///
/// Everything Nitrox sends reliably shares one line, and each thing waits for the one before. If pictures were pushed
/// into it as fast as possible, a door that a friend opens would show seconds later. So there are never more than a few
/// pieces on their way: the readers say how far they have read, and until then the next piece waits. On a slow or busy
/// connection that note comes later, and so the mail slows down by itself.
///
/// Short mails go before long ones, also in the middle of one.
/// </summary>
internal sealed class MailOutbox
{
    /// <summary>The most pieces that are on their way at once.</summary>
    internal const int Window = 8;

    /// <summary>After so many seconds without a word from a reader, the next few pieces go out all the same.</summary>
    internal const float Patience = 10f;

    internal const int MostWaiting = 30;
    private const int ShortPieces = 40;

    private sealed class Letter
    {
        public byte Kind;
        public string Text;
        public int Number, Next, Pieces;
    }

    private sealed class Reader
    {
        public ushort Read;
        public float Since; // The last sign of life while something is on its way to them.
    }

    private readonly LinkedList<Letter> _short = new(), _long = new();
    private readonly Dictionary<ushort, Reader> _readers = new();
    private readonly List<ushort> _gone = new();
    private ushort _turn;
    private int _number;

    /// <param name="number">Where to start counting. Two games that start at the same number would do no harm.</param>
    public MailOutbox(int number) => _number = MailCodec.NextMail(number);

    public bool IsEmpty => _short.Count == 0 && _long.Count == 0;

    /// <summary>Whether a long mail is still being sent. A picture is one at any size, or nobody could tell when it is done.</summary>
    public bool HasLong => _long.Count > 0;

    /// <summary>Puts a mail in line. False when it is too long, has letters that aren't plain, or too many are waiting.</summary>
    public bool Post(byte kind, string text)
    {
        int pieces = MailCodec.PiecesOf(text);
        if (pieces > MailCodec.MostPieces || _short.Count + _long.Count >= MostWaiting || !MailCodec.IsPlain(text))
        {
            return false;
        }
        _number = MailCodec.NextMail(_number);
        LinkedList<Letter> line = pieces <= ShortPieces && kind != PeerMail.Picture ? _short : _long;
        line.AddLast(new Letter { Kind = kind, Text = text, Number = _number, Pieces = pieces });
        return true;
    }

    /// <summary>Forgets the mails of this kind, also one that is half sent. The readers throw away the half they have.</summary>
    public void Drop(byte kind)
    {
        foreach (LinkedList<Letter> line in new[] { _short, _long })
        {
            for (LinkedListNode<Letter> node = line.First; node != null;)
            {
                LinkedListNode<Letter> next = node.Next;
                if (node.Value.Kind == kind)
                {
                    line.Remove(node);
                }
                node = next;
            }
        }
    }

    /// <summary>Who can read mail right now. Someone new starts with an empty desk.</summary>
    public void SetReaders(List<ushort> ids, float now)
    {
        _gone.Clear();
        foreach (ushort id in _readers.Keys)
        {
            if (!ids.Contains(id))
            {
                _gone.Add(id);
            }
        }
        foreach (ushort id in _gone)
        {
            _readers.Remove(id);
        }
        foreach (ushort id in ids)
        {
            if (!_readers.ContainsKey(id))
            {
                _readers[id] = new Reader { Read = _turn, Since = now };
            }
        }
    }

    /// <summary>A reader says how far they have read.</summary>
    public void Heard(ushort id, ushort turn, float now)
    {
        // Counted from what they had read before, so a number from long ago, or one never sent, changes nothing.
        if (_readers.TryGetValue(id, out Reader reader) && (ushort)(turn - reader.Read) <= (ushort)(_turn - reader.Read))
        {
            reader.Read = turn;
            reader.Since = now;
        }
    }

    /// <summary>The piece that may go out now. False when there is none, or when the readers have to catch up first.</summary>
    public bool Next(ushort me, float now, out MailTag tag, out string piece)
    {
        tag = default;
        piece = null;
        if (IsEmpty)
        {
            return false;
        }
        foreach (Reader reader in _readers.Values)
        {
            if ((ushort)(_turn - reader.Read) < Window)
            {
                continue;
            }
            if (now - reader.Since < Patience)
            {
                return false;
            }
            reader.Read = _turn; // Perhaps a lost note, or a game that can't answer. Go on, but slowly.
        }
        Letter letter = Line.First.Value;
        tag = new MailTag
        {
            Sender = me, Kind = letter.Kind, Turn = (ushort)(_turn + 1),
            Mail = letter.Number, Piece = letter.Next, Pieces = letter.Pieces,
        };
        piece = MailCodec.Piece(letter.Text, letter.Next);
        return true;
    }

    /// <summary>What Next gave is on its way.</summary>
    public void Sent(float now)
    {
        foreach (Reader reader in _readers.Values)
        {
            if (reader.Read == _turn)
            {
                reader.Since = now; // They had read everything, so they start to owe an answer only now.
            }
        }
        _turn++;
        LinkedList<Letter> line = Line;
        if (++line.First.Value.Next >= line.First.Value.Pieces)
        {
            line.RemoveFirst();
        }
    }

    public void Clear()
    {
        _short.Clear();
        _long.Clear();
        _readers.Clear();
    }

    private LinkedList<Letter> Line => _short.Count > 0 ? _short : _long;
}

/// <summary>
/// The mails that are arriving. Puts the pieces together again, in whatever order they come.
///
/// What a mail may take up is limited, because it comes from outside: each player can have three open at a time, all
/// of them together twelve, and one that never gets finished is thrown away. The second limit is there because a piece
/// only claims who sent it.
/// </summary>
internal sealed class MailInbox
{
    internal const float KeepFor = 120f;
    internal const int MostOpen = 3, MostInAll = 12;

    private sealed class Letter
    {
        public ushort Sender;
        public byte Kind;
        public int Number, Missing;
        public string[] Pieces;
        public float Touched;
    }

    private readonly List<Letter> _open = new();

    public int Open => _open.Count;

    /// <summary>Takes one piece. Returns the whole text when it was the last one missing, otherwise null.</summary>
    public string Take(MailTag tag, string piece, float now)
    {
        _open.RemoveAll(open => now - open.Touched > KeepFor);
        Letter letter = _open.Find(open => open.Sender == tag.Sender && open.Number == tag.Mail);
        if (letter != null && (letter.Kind != tag.Kind || letter.Pieces.Length != tag.Pieces))
        {
            _open.Remove(letter); // Another mail that happens to have the same number.
            letter = null;
        }
        if (letter == null)
        {
            List<Letter> theirs = _open.FindAll(open => open.Sender == tag.Sender);
            if (theirs.Count >= MostOpen)
            {
                _open.Remove(theirs[0]); // The oldest.
            }
            else if (_open.Count >= MostInAll)
            {
                _open.RemoveAt(0);
            }
            letter = new Letter
            {
                Sender = tag.Sender, Kind = tag.Kind, Number = tag.Mail, Missing = tag.Pieces, Pieces = new string[tag.Pieces],
            };
            _open.Add(letter);
        }
        letter.Touched = now;
        if (letter.Pieces[tag.Piece] == null)
        {
            letter.Pieces[tag.Piece] = piece;
            letter.Missing--;
        }
        if (letter.Missing > 0)
        {
            return null;
        }
        _open.Remove(letter);
        return string.Concat(letter.Pieces);
    }

    public void Clear() => _open.Clear();
}
