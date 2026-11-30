using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using QuizMvp.Services;

// Isolated experiment: production scoring remains pure and unchanged.
try
{
    switch (args[0])
    {
        case "receive":
            using (var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {
                listener.Bind(new IPEndPoint(IPAddress.Loopback, int.Parse(args[1])));
                listener.Listen(1);
                Console.WriteLine($"READY pid={Environment.ProcessId}");
                using var peer = await listener.AcceptAsync();
                using var stream = new NetworkStream(peer, ownsSocket: false);
                stream.ReadTimeout = 5000;
                var count = 0;
                while (Frame.Read(stream) is { } body)
                {
                    using var json = JsonDocument.Parse(body);
                    count++;
                    Console.WriteLine($"FRAME {count}: {json.RootElement}");
                }
                Console.WriteLine($"EOF frames={count}");
            }
            break;
        case "send":
            using (var peer = new TcpClient())
            {
                peer.Connect(IPAddress.Loopback, int.Parse(args[1]));
                using var stream = peer.GetStream();
                stream.WriteTimeout = 5000;
                Console.WriteLine($"CONNECTED pid={Environment.ProcessId}");
                Thread.Sleep(int.Parse(args[3]));
                for (var i = 0; i < int.Parse(args[4]); i++)
                {
                    var result = ScoreFile.Read(args[2]);
                    var body = JsonSerializer.SerializeToUtf8Bytes(result);
                    Frame.Write(stream, body, args.Contains("--split"));
                    Console.WriteLine($"SENT {i + 1}");
                    Thread.Sleep(20);
                }
            }
            break;
        case "verify-files":
            Directory.CreateDirectory(args[1]);
            var good = Path.Combine(args[1], "good.json");
            var bad = Path.Combine(args[1], "bad.json");
            File.WriteAllText(good, "{\"Correct\":[11,12],\"Selected\":[12,11],\"Points\":15}");
            File.WriteAllText(bad, "{broken");
            foreach (var item in new[] { ("success", good, false), ("missing", good + ".absent", false), ("invalid-json", bad, false), ("early-exit", good, true) })
            {
                string outcome;
                try { var r = ScoreFile.Read(item.Item2, item.Item3); outcome = r == new AnswerScoreResult(true, 15) ? "success" : "WRONG"; }
                catch (Exception e) { outcome = e.GetType().Name; }
                var expected = item.Item1 switch { "success" => "success", "missing" => "FileNotFoundException", "invalid-json" => "JsonException", _ => "OperationCanceledException" };
                if (outcome != expected) throw new Exception($"Unexpected {item.Item1}: {outcome}");
                if (File.Exists(item.Item2))
                {
                    using var exclusive = new FileStream(item.Item2, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                }
                Console.WriteLine($"PASS {item.Item1}: expected={expected}; actual={outcome}; exclusive-reopen=OK; no-output-file");
            }
            break;
        case "file":
            var score = ScoreFile.Read(args[1], args.Contains("--early"));
            Console.WriteLine(JsonSerializer.Serialize(score));
            break;
        default: throw new ArgumentException("Expected receive, send or file");
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"ERROR {error.GetType().Name}: {error.Message}");
    return 1;
}

static class ScoreFile
{
    public static AnswerScoreResult Read(string path, bool early = false)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        // Explicit early return exercises disposal independently of parsing.
        if (early) throw new OperationCanceledException("Scoring cancelled before reading");
        if (stream.Length > 65536) throw new InvalidDataException("Input exceeds 64 KiB");
        var input = JsonSerializer.Deserialize<ScoreInput>(stream)
            ?? throw new InvalidDataException("Missing score input");
        return AnswerScoringService.Score(input.Correct, input.Selected, input.Points);
    }
}

static class Frame
{
    const int Limit = 65536;
    public static byte[]? Read(Stream stream)
    {
        var header = new byte[4];
        if (stream.Read(header, 0, 1) == 0) return null;
        stream.ReadExactly(header.AsSpan(1));
        var size = BinaryPrimitives.ReadInt32BigEndian(header);
        if (size <= 0 || size > Limit) throw new InvalidDataException("Frame length outside 1..65536");
        var body = new byte[size];
        stream.ReadExactly(body);
        return body;
    }
    public static void Write(Stream stream, byte[] body, bool split)
    {
        if (body.Length == 0 || body.Length > Limit) throw new InvalidDataException("Invalid outgoing frame");
        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, body.Length);
        stream.Write(header);
        if (split)
            foreach (var b in body) { stream.WriteByte(b); Thread.Sleep(2); }
        else stream.Write(body);
    }
}

sealed record ScoreInput(int[] Correct, int[]? Selected, int Points);

