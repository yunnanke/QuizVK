using System.Diagnostics;
using System.Text.Json;
using QuizMvp.Services;

var logical = Environment.ProcessorCount;
var sizes = new[] { 1, 2, logical, 4 }.Distinct().Order().ToArray();
var random = new Random(42);
var correct = Enumerable.Range(0, 1024).ToArray();
var inputs = Enumerable.Range(0, 4000).Select(_ => correct.OrderBy(_ => random.Next()).ToArray()).ToArray();
const long expected = 4000 * 15;
long Cpu(bool alternative, int p)
{
    long One(int i)
    {
        var a = inputs[i];
        if (!alternative) return AnswerScoringService.Score(correct, a, 15).PointsEarned;
        var c = new HashSet<int>(correct);
        var s = new HashSet<int>(a);
        return c.Count > 0 && c.Count == correct.Length && s.Count == a.Length && c.SetEquals(s) ? 15 : 0;
    }
    if (p == 0) { long sum = 0; for (var i=0;i<inputs.Length;i++) sum+=One(i); return sum; }
    var partial = new long[p];
    var tasks = Enumerable.Range(0,p).Select(worker=>Task.Run(()=>{
        long sum=0;
        for(var i=worker*inputs.Length/p;i<(worker+1)*inputs.Length/p;i++) sum+=One(i);
        partial[worker]=sum;
    })).ToArray();
    Task.WaitAll(tasks);
    return partial.Sum();
}
var temp=Path.Combine(Path.GetTempPath(),"quizvk-pz04-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
var files=Enumerable.Range(0,32).Select(i=>Path.Combine(temp,i+".json")).ToArray();
foreach(var f in files) File.WriteAllText(f,"{\"points\":15}");
long ReadScore(string json) { using var d=JsonDocument.Parse(json); return d.RootElement.GetProperty("points").GetInt32(); }
long IoSync() { long sum=0; foreach(var f in files){Thread.Sleep(10);sum+=ReadScore(File.ReadAllText(f));} return sum; }
async Task<long> IoAsync(int k)
{
    using var gate=new SemaphoreSlim(k);
    var tasks=files.Select(async f=>{await gate.WaitAsync();try{await Task.Delay(10);return ReadScore(await File.ReadAllTextAsync(f));}finally{gate.Release();}});
    return (await Task.WhenAll(tasks)).Sum();
}
// Participant points, not an unrelated lecture counter.
long Totals(bool shared, bool forceRace=false, int iterations=2000)
{
    var points=new long[2]; var local=new long[2,2];
    using var barrier=new Barrier(2);
    var tasks=Enumerable.Range(0,2).Select(worker=>Task.Factory.StartNew(()=>{
        for(var i=0;i<iterations;i++)
        {
            var participant=i%2;
            if(forceRace){var before=points[participant];barrier.SignalAndWait();points[participant]=before+15;barrier.SignalAndWait();}
            else if(shared){lock(points){points[participant]+=15;}}
            else local[worker,participant]+=15;
        }
    },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default)).ToArray();
    Task.WaitAll(tasks);
    return shared||forceRace ? points.Sum() : local.Cast<long>().Sum();
}
var race = new List<long>(); var fixedRuns=new List<long>();
for(var i=0;i<20;i++){race.Add(Totals(false,true));fixedRuns.Add(Totals(true));}
if(race.All(x=>x==60000)||fixedRuns.Any(x=>x!=60000))throw new Exception("Race reproduction or fix failed");
var variants=new List<(string Name,Func<long> Run,long Expected)>{("cpu-sequential",()=>Cpu(false,0),expected)};
foreach(var p in sizes) {var degree=p;variants.Add(($"cpu-p{p}",()=>Cpu(false,degree),expected));}
variants.Add(("candidate-hashset",()=>Cpu(true,0),expected));
variants.Add(("io-sync",IoSync,480));
foreach(var k in new[]{2,4,8}){var concurrency=k;variants.Add(($"io-k{k}",()=>IoAsync(concurrency).GetAwaiter().GetResult(),480));}
variants.Add(("totals-local",()=>Totals(false,false,200000),6000000));variants.Add(("totals-lock",()=>Totals(true,false,200000),6000000));
var warm=variants.ToDictionary(v=>v.Name,_=>new List<double>());
var series=variants.ToDictionary(v=>v.Name,_=>new List<double>());
for(var run=-3;run<7;run++)
{
    var order=run%2==0?variants.AsEnumerable():variants.AsEnumerable().Reverse();
    foreach(var v in order){var sw=Stopwatch.StartNew();var result=v.Run();sw.Stop();if(result!=v.Expected)throw new Exception("Wrong "+v.Name);(run<0?warm:series)[v.Name].Add(sw.Elapsed.TotalMilliseconds);}
}
var resultFile=args.Length>0?args[0]:"results.json";
File.WriteAllText(resultFile,JsonSerializer.Serialize(new{Date=DateTimeOffset.Now,OS=Environment.OSVersion.ToString(),Runtime=Environment.Version.ToString(),Logical=logical,Inputs=4000,Options=1024,Seed=42,StopwatchFrequency=Stopwatch.Frequency,Warmup=warm,Series=series,Race=race,Fixed=fixedRuns,TemporaryData=temp},new JsonSerializerOptions{WriteIndented=true}));
foreach(var pair in series){var a=pair.Value.Order().ToArray();Console.WriteLine($"{pair.Key,-22} min={a[0]:F3} median={a[3]:F3} max={a[^1]:F3} ms range={(a[^1]-a[0])/a[3]:P1}");}
Console.WriteLine($"Race violations: {race.Count(x=>x!=60000)}/20; fixed violations: {fixedRuns.Count(x=>x!=60000)}/20; expected=60000; race first={race[0]}");
