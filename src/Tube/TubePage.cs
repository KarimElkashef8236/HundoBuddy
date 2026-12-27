using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace HundoBuddy.Tube;

/// <summary>The line to the page with YouTube's player. An interface, so that the tests can be the page.</summary>
internal interface ITubeLine : IDisposable
{
    /// <summary>What to open in the browser.</summary>
    string Address { get; }

    /// <summary>The page is open and talks to us.</summary>
    bool IsConnected { get; }

    /// <summary>Says something to the page. Never waits. False when nobody listens.</summary>
    bool Say(string words);

    /// <summary>Something the page said, and when it arrived (TubeClock). False when there is nothing new.</summary>
    bool Hear(out string words, out double at);
}

/// <summary>Seconds that only run forward, the same on every thread.</summary>
internal static class TubeClock
{
    public static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
}

/// <summary>
/// One page of ours for a browser on this PC, and a line to talk to it (a WebSocket). The page has to come from a
/// "http://localhost" address: YouTube's player refuses to play in one without an address. Mono's own web server knows no
/// WebSockets, so this does the little that is needed itself.
///
/// It only listens inside this PC, so the firewall doesn't ask, and no other PC can reach it. But every web page that is
/// open in any browser on this PC can try. So the address has a secret of 128 bits in it that is new each time; the name
/// of the server that a browser asks for has to be ours, or another name could be pointed at this address; and the line
/// is only given to a page that came from here. Nothing else gets an answer that says more than "no".
/// </summary>
internal sealed class TubePage : ITubeLine
{
    private const int LongestMessage = 1 << 16, LongestHead = 16384, MostHeard = 256, MostToSay = 256, MostGuests = 16, MostPorts = 20;

    /// <summary>Seconds in which somebody at the door has to have said what they want.</summary>
    internal static double HeadIn = 5;

    private readonly TcpListener _listener, _listener6;
    private readonly byte[] _page;
    private readonly string _secret, _host, _nonce;
    private readonly object _gate = new();
    private readonly Queue<KeyValuePair<double, string>> _heard = new();
    private Line _line;
    private volatile bool _over;
    private int _guests;

    /// <summary>One browser page that is connected, and what it is to be told. A thread of its own says it.</summary>
    private sealed class Line
    {
        public TcpClient Client;
        public readonly Queue<byte[]> Out = new();
        public readonly AutoResetEvent Wake = new(false);
        public bool IsOver;
    }

    public string Address { get; }

    public bool IsConnected
    {
        get
        {
            lock (_gate)
            {
                return _line != null;
            }
        }
    }

    /// <param name="triesPort">For tests: told each port before it is taken at ::1 too.</param>
    public TubePage(string page, Action<int> triesPort = null)
    {
        _secret = Secret();
        _nonce = Secret();
        _page = Encoding.UTF8.GetBytes(page.Replace("NONCE", _nonce));
        int port;
        for (int tries = 1; ; tries++)
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start(8);
            port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            triesPort?.Invoke(port);
            try
            {
                // Browsers try "localhost" with the newer kind of address first.
                _listener6 = new TcpListener(IPAddress.IPv6Loopback, port);
                _listener6.Start(8);
                break;
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
            {
                // Another program is there, and the browser would tell it the secret. So another port.
                _listener.Stop();
                if (tries == MostPorts)
                {
                    throw;
                }
            }
            catch (Exception)
            {
                _listener6 = null; // Switched off on this PC. The other one is enough.
                break;
            }
        }
        _host = "localhost:" + port;
        Address = $"http://{_host}/{_secret}/";
        Begin(() => Accept(_listener));
        if (_listener6 != null)
        {
            Begin(() => Accept(_listener6));
        }
    }

    /// <summary>The page that comes with the plugin.</summary>
    internal static string Own()
    {
        using Stream stream = typeof(TubePage).Assembly.GetManifestResourceStream("HundoBuddy.tube.html");
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public bool Hear(out string words, out double at)
    {
        lock (_gate)
        {
            bool isNew = _heard.Count > 0;
            KeyValuePair<double, string> next = isNew ? _heard.Dequeue() : default;
            words = next.Value;
            at = next.Key;
            return isNew;
        }
    }

    public bool Say(string words)
    {
        byte[] body = Encoding.UTF8.GetBytes(words);
        return body.Length < LongestMessage && Send(Frame(1, body));
    }

    public void Dispose()
    {
        _over = true;
        _listener.Stop();
        _listener6?.Stop();
        lock (_gate)
        {
            Hang();
        }
    }

    // ---------- Everything from here on is on threads of its own ----------

    private static Thread Begin(ThreadStart what)
    {
        var thread = new Thread(what) { IsBackground = true, Name = "HundoBuddy page" };
        thread.Start();
        return thread;
    }

    private static string Secret()
    {
        var random = new byte[16];
        using RandomNumberGenerator make = RandomNumberGenerator.Create();
        make.GetBytes(random);
        return BitConverter.ToString(random).Replace("-", "").ToLowerInvariant();
    }

    private bool Send(byte[] frame)
    {
        lock (_gate)
        {
            if (_line == null)
            {
                return false;
            }
            if (_line.Out.Count >= MostToSay)
            {
                Hang(); // It hasn't read anything for long. A page that still lives calls again.
                return false;
            }
            _line.Out.Enqueue(frame);
            _line.Wake.Set();
            return true;
        }
    }

    /// <summary>Ends the line there is. Only while holding the gate.</summary>
    private void Hang()
    {
        if (_line != null)
        {
            _line.IsOver = true;
            _line.Wake.Set(); // Its thread says what is still waiting, and then closes it.
            _line = null;
        }
    }

    private void Accept(TcpListener listener)
    {
        while (!_over)
        {
            try
            {
                TcpClient client = listener.AcceptTcpClient();
                if (Interlocked.Increment(ref _guests) > MostGuests)
                {
                    client.Close();
                    Interlocked.Decrement(ref _guests);
                    continue;
                }
                Begin(() => Serve(client));
            }
            catch (Exception)
            {
                if (!_over)
                {
                    Thread.Sleep(200);
                }
            }
        }
    }

    private void Serve(TcpClient client)
    {
        try
        {
            using (client)
            {
                client.NoDelay = true;
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 2000;
                NetworkStream stream = client.GetStream();
                TubeRequest asks = TubeRequest.Read(ReadHead(stream), _host, _secret);
                if (asks.Wants == TubeRequest.Want.Page)
                {
                    Answer(stream, "200 OK", _page);
                }
                else if (asks.Wants == TubeRequest.Want.Line)
                {
                    Talk(stream, client, asks.Key);
                }
                else if (asks.Wants == TubeRequest.Want.Other)
                {
                    Answer(stream, "404 Not Found", Array.Empty<byte>());
                }
            }
        }
        catch (Exception)
        {
            // The browser went away.
        }
        finally
        {
            Interlocked.Decrement(ref _guests);
        }
    }

    private static string ReadHead(Stream stream)
    {
        var text = new StringBuilder();
        double until = TubeClock.Now + HeadIn;
        while (text.Length < LongestHead && TubeClock.Now < until)
        {
            int one = stream.ReadByte();
            if (one < 0)
            {
                return null;
            }
            text.Append((char)one);
            if (one == '\n' && text.Length >= 4 && text[text.Length - 3] == '\n' && text[text.Length - 2] == '\r')
            {
                return text.ToString();
            }
        }
        return null;
    }

    private void Answer(Stream stream, string how, byte[] body)
    {
        // YouTube's player wants to know which site it is in, but nobody is told the secret: only the first part of the
        // address goes along. Its script would tell it by itself, see tube.html. The page may load YouTube's player and
        // nothing else, and can't be put into another page.
        string head = $"HTTP/1.1 {how}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\n"
            + "Referrer-Policy: strict-origin-when-cross-origin\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\n"
            + "Cross-Origin-Resource-Policy: same-origin\r\n"
            + $"Content-Security-Policy: default-src 'none'; script-src 'nonce-{_nonce}' https://www.youtube.com; style-src 'nonce-{_nonce}'; "
            + $"frame-src https://www.youtube.com; connect-src ws://{_host}; base-uri 'none'; form-action 'none'; frame-ancestors 'none'\r\n"
            + "Connection: close\r\n\r\n";
        byte[] bytes = Encoding.ASCII.GetBytes(head);
        stream.Write(bytes, 0, bytes.Length);
        stream.Write(body, 0, body.Length);
        stream.Flush();
    }

    private void Talk(NetworkStream stream, TcpClient client, string key)
    {
        byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
            + $"Sec-WebSocket-Accept: {AcceptFor(key)}\r\n\r\n");
        stream.Write(head, 0, head.Length);
        client.ReceiveTimeout = 15000; // The page says something at least every second.
        var line = new Line { Client = client };
        lock (_gate)
        {
            Hang(); // The page was opened a second time. The newest one counts.
            if (_over)
            {
                return;
            }
            _line = line;
            _heard.Clear();
        }
        Thread writer = Begin(() => Write(line, stream));
        try
        {
            var small = new byte[4];
            while (!_over)
            {
                if (!ReadFrame(stream, small, out int kind, out byte[] body) || kind == 8)
                {
                    return;
                }
                if (kind == 9 && body.Length < 126)
                {
                    Send(Frame(10, body));
                }
                if (kind == 1)
                {
                    double now = TubeClock.Now;
                    lock (_gate)
                    {
                        if (_line == line && _heard.Count < MostHeard)
                        {
                            _heard.Enqueue(new KeyValuePair<double, string>(now, Encoding.UTF8.GetString(body)));
                        }
                    }
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                line.IsOver = true;
                line.Wake.Set();
                _line = _line == line ? null : _line;
            }
            writer.Join(); // Whoever returns from here closes the line, and the last words may still be on their way.
        }
    }

    private void Write(Line line, NetworkStream stream)
    {
        try
        {
            while (true)
            {
                byte[] next;
                bool isOver;
                lock (_gate)
                {
                    next = line.Out.Count > 0 ? line.Out.Dequeue() : null;
                    isOver = line.IsOver;
                }
                if (next != null)
                {
                    stream.Write(next, 0, next.Length);
                }
                else if (isOver)
                {
                    break;
                }
                else
                {
                    line.Wake.WaitOne();
                }
            }
        }
        catch (Exception)
        {
            // The browser went away.
        }
        line.Client.Close(); // Also ends the reading.
    }

    // ---------- What goes over the line ----------

    internal static string AcceptFor(string key)
    {
        using var sha = SHA1.Create();
        return Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
    }

    internal static byte[] Frame(byte kind, byte[] body)
    {
        var frame = new byte[body.Length + (body.Length < 126 ? 2 : 4)];
        frame[0] = (byte)(0x80 | kind);
        frame[1] = body.Length < 126 ? (byte)body.Length : (byte)126;
        if (body.Length >= 126)
        {
            frame[2] = (byte)(body.Length >> 8);
            frame[3] = (byte)body.Length;
        }
        Buffer.BlockCopy(body, 0, frame, frame.Length - body.Length, body.Length);
        return frame;
    }

    /// <summary>False for one that is in parts, unmasked or huge: that isn't our page.</summary>
    internal static bool ReadFrame(Stream stream, byte[] small, out int kind, out byte[] body)
    {
        Fill(stream, small, 2);
        kind = small[0] & 15;
        body = null;
        int length = small[1] & 127;
        if ((small[0] & 0xF0) != 0x80 || (small[1] & 0x80) == 0 || length == 127)
        {
            return false;
        }
        if (length == 126)
        {
            Fill(stream, small, 2);
            length = small[0] << 8 | small[1];
        }
        Fill(stream, small, 4);
        body = new byte[length];
        Fill(stream, body, length);
        for (int i = 0; i < length; i++)
        {
            body[i] ^= small[i & 3];
        }
        return true;
    }

    private static void Fill(Stream stream, byte[] into, int count)
    {
        for (int got = 0, more; got < count; got += more)
        {
            more = stream.Read(into, got, count - got);
            if (more <= 0)
            {
                throw new EndOfStreamException();
            }
        }
    }
}

/// <summary>What a browser asks of the page's server. Pure code, for testing.</summary>
internal struct TubeRequest
{
    internal enum Want
    {
        /// <summary>Not meant for us at all: no answer.</summary>
        Nothing,
        Other,
        Page,
        Line,
    }

    public Want Wants;
    public string Key;

    /// <param name="head">All lines before the empty one.</param>
    /// <param name="host">"localhost:" and the port.</param>
    public static TubeRequest Read(string head, string host, string secret)
    {
        string[] lines = head?.Split(new[] { "\r\n" }, StringSplitOptions.None);
        if (lines == null || Header(lines, "Host") != host) // Another name for this address: a trick to get in from outside.
        {
            return default;
        }
        string[] asks = lines[0].Split(' ');
        if (asks.Length != 3 || asks[0] != "GET" || asks[2] != "HTTP/1.1")
        {
            return new TubeRequest { Wants = Want.Other };
        }
        string key = Header(lines, "Sec-WebSocket-Key");
        if (IsSame(asks[1], "/" + secret + "/line"))
        {
            // A browser always says which page a line is from, and no page can make it say something else.
            bool isOurs = key != null && Header(lines, "Origin") == "http://" + host
                && string.Equals(Header(lines, "Upgrade"), "websocket", StringComparison.OrdinalIgnoreCase);
            return new TubeRequest { Wants = isOurs ? Want.Line : Want.Other, Key = key };
        }
        return new TubeRequest { Wants = IsSame(asks[1], "/" + secret + "/") ? Want.Page : Want.Other };
    }

    /// <summary>Null when it isn't there, or there twice.</summary>
    private static string Header(string[] lines, string name)
    {
        string found = null;
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
            {
                if (found != null)
                {
                    return null;
                }
                found = lines[i].Substring(name.Length + 1).Trim();
            }
        }
        return found;
    }

    /// <summary>Takes as long for a wrong one as for the right one, so that the time says nothing about the secret.</summary>
    private static bool IsSame(string a, string b)
    {
        int differs = a.Length ^ b.Length;
        for (int i = 0; i < b.Length; i++)
        {
            differs |= b[i] ^ (i < a.Length ? a[i] : 0);
        }
        return differs == 0;
    }
}
