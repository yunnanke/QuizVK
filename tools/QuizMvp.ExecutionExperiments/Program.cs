using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

const int warmups = 2;
const int repeats = 5;
var logical = Environment.ProcessorCount;
var degrees = new[] { 1, Math.Max(2, logical / 2), logical }.Distinct().Order().ToArray();
const int items = 2048;
const int rounds = 256;
var inputs = Enumerable.Range(0, items).Select(i => Encoding.UTF8.GetBytes($"user-{i:D6}@quizzy.local:Password{i:D6}!")).ToArray();
Console.WriteLine($"ENV os={Environment.OSVersion}; cpu_logical={logical}; framework={Environment.Version}; build=Release; warmups={warmups}; repeats={repeats}");
Console.WriteLine("CPU: SHA256 workload representative of AuthenticationModule.HashPassword batch, synthetic inputs.");
string? expected = null;
foreach (var p in degrees)
{
    var times = new double[repeats];
    string? checksum = null;
    for (var i = 0; i < warmups + repeats; i++)
    {
        var sw = Stopwatch.StartNew();
        var result = p == 1 ? CpuSequential(inputs, rounds) : CpuParallel(inputs, rounds, p);
        sw.Stop();
        checksum = result;
        if (i >= warmups) times[i - warmups] = sw.Elapsed.TotalMilliseconds;
    }
    expected ??= checksum;
    if (checksum != expected) throw new Exception("CPU variants returned different result");
    Print("CPU", $"p={p}", times, items * rounds);
}

var tmp = Path.Combine(Path.GetTempPath(), "quizzy-pz04-io");
Directory.CreateDirectory(tmp);
const int fileCount = 256;
const int fileBytes = 131072;
var payload = new byte[fileBytes];
new Random(42).NextBytes(payload);
for (var i = 0; i < fileCount; i++) await File.WriteAllBytesAsync(Path.Combine(tmp, $"resource-{i:D3}.bin"), payload);
Console.WriteLine($"IO: local cached files count={fileCount}; bytes_each={fileBytes}; total_bytes={fileCount * fileBytes}; cache=warm OS cache after warmups.");
foreach (var c in new[] { 1, 4, 8 })
{
    var times = new double[repeats];
    long checksum = 0;
    for (var i = 0; i < warmups + repeats; i++)
    {
        var sw = Stopwatch.StartNew();
        checksum = c == 1 ? ReadSync(tmp, fileCount) : await ReadAsync(tmp, fileCount, c);
        sw.Stop();
        if (i >= warmups) times[i - warmups] = sw.Elapsed.TotalMilliseconds;
    }
    if (checksum != (long)fileCount * fileBytes) throw new Exception("IO variants returned different byte count");
    Print("IO", $"concurrency={c}", times, fileCount * fileBytes);
}

Console.WriteLine("RACE: registration telemetry counter; invariant=successful registrations == attempts.");
var raceBad = 0;
var raceTimes = new double[25];
var safeTimes = new double[25];
for (var r = 0; r < raceTimes.Length; r++)
{
    var sw = Stopwatch.StartNew();
    var got = await RunCounter(false);
    sw.Stop(); raceTimes[r] = sw.Elapsed.TotalMilliseconds;
    if (got != 800000) raceBad++;
    sw.Restart();
    got = await RunCounter(true);
    sw.Stop(); safeTimes[r] = sw.Elapsed.TotalMilliseconds;
    if (got != 800000) throw new Exception("Interlocked violated counter invariant");
}
Console.WriteLine($"RACE unsynchronized_failed={raceBad}/25; expected=800000; synchronized=Interlocked; repeats=25");
Print("RACE_UNSAFE", "8 workers x 100000 increments", raceTimes, 800000);
Print("RACE_SAFE", "8 workers x 100000 increments", safeTimes, 800000);

Console.WriteLine("AUTH BASELINE/ALTERNATIVE: one synthetic password hash per operation; baseline=SHA256.HashData; alternative=PBKDF2-SHA256, 100000 iterations, 16-byte salt, 32-byte output.");
var password = Encoding.UTF8.GetBytes("SyntheticPassword-042!");
var salt = new byte[16]; RandomNumberGenerator.Fill(salt);
var baseTimes = Measure(() => { for (var i = 0; i < 100000; i++) SHA256.HashData(password); }, 2, 7).Select(x => x / 100000).ToArray();
var altTimes = Measure(() => { for (var i = 0; i < 50; i++) Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32); }, 2, 7).Select(x => x / 50).ToArray();
Console.WriteLine($"AUTH_SHA256 median_us_per_op={Median(baseTimes) * 1000:F4}; relative_range={(baseTimes.Max() - baseTimes.Min()) / Median(baseTimes):P1}");
Console.WriteLine($"AUTH_PBKDF2 median_ms_per_op={Median(altTimes):F3}; relative_range={(altTimes.Max() - altTimes.Min()) / Median(altTimes):P1}");
Console.WriteLine($"AUTH median_ratio={Median(altTimes) / Median(baseTimes):F2}x; outputs_differ={Convert.ToHexString(SHA256.HashData(password)) != Convert.ToHexString(Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32))}");

static string CpuSequential(byte[][] input, int rounds) { using var acc = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); foreach (var b in input) { var h = b; for (var i = 0; i < rounds; i++) h = SHA256.HashData(h); acc.AppendData(h); } return Convert.ToHexString(acc.GetHashAndReset()); }
static string CpuParallel(byte[][] input, int rounds, int p) { var output = new byte[input.Length][]; Parallel.For(0, input.Length, new ParallelOptions { MaxDegreeOfParallelism = p }, i => { var h = input[i]; for (var n = 0; n < rounds; n++) h = SHA256.HashData(h); output[i] = h; }); using var acc = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); foreach (var h in output) acc.AppendData(h); return Convert.ToHexString(acc.GetHashAndReset()); }
static long ReadSync(string dir, int n) { long total = 0; for (var i = 0; i < n; i++) total += File.ReadAllBytes(Path.Combine(dir, $"resource-{i:D3}.bin")).Length; return total; }
static async Task<long> ReadAsync(string dir, int n, int c) { long total = 0; await Parallel.ForEachAsync(Enumerable.Range(0, n), new ParallelOptions { MaxDegreeOfParallelism = c }, async (i, ct) => Interlocked.Add(ref total, (await File.ReadAllBytesAsync(Path.Combine(dir, $"resource-{i:D3}.bin"), ct)).Length)); return total; }
static async Task<int> RunCounter(bool safe) { var count = 0; using var gate = new ManualResetEventSlim(false); var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() => { gate.Wait(); for (var i = 0; i < 100000; i++) { if (safe) Interlocked.Increment(ref count); else count++; } })).ToArray(); gate.Set(); await Task.WhenAll(tasks); return count; }
static double[] Measure(Action a, int warm, int reps) { for (var i = 0; i < warm; i++) a(); var values = new double[reps]; for (var i = 0; i < reps; i++) { var sw = Stopwatch.StartNew(); a(); sw.Stop(); values[i] = sw.Elapsed.TotalMilliseconds; } return values; }
static double Median(double[] a) { var s = a.Order().ToArray(); return s[s.Length / 2]; }
static void Print(string name, string variant, double[] ms, long units) { var med = Median(ms); var range = (ms.Max() - ms.Min()) / med; Console.WriteLine($"RESULT,{name},{variant},min_ms={ms.Min():F3},median_ms={med:F3},max_ms={ms.Max():F3},relative_range={range:P1},throughput_per_s={units / (med / 1000):F0}"); }



