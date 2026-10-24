using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Kernel;
using Microsoft.Diagnostics.Symbols;
using System.Text.Json;

if (args.Length >= 3 && args[0] == "--symbols") { SymbolQuery.Run(args[1], args[2]); return; }
if (args.Length < 2) throw new ArgumentException("Usage: TraceHotspots trace.etl report.json [process-name [start-ms end-ms]]");
if (args.Length == 4 || args.Length > 5) throw new ArgumentException("Supply both start-ms and end-ms.");
double startMs = args.Length == 5 ? double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 0;
double endMs = args.Length == 5 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 8000;
if (!double.IsFinite(startMs) || !double.IsFinite(endMs) || startMs < 0 || endMs <= startMs)
    throw new ArgumentException("Invalid sampling window.");
string etlx = Path.ChangeExtension(args[0], ".etlx");
if (!File.Exists(etlx) || File.GetLastWriteTimeUtc(etlx) < File.GetLastWriteTimeUtc(args[0]))
    etlx = TraceLog.CreateFromEventTraceLogFile(args[0]);
using var log = new TraceLog(etlx);
string processName = args.Length > 2 ? args[2] : "Human";
var selected = log.Processes.Where(p => p.Name.Equals(processName, StringComparison.OrdinalIgnoreCase)).ToArray();
if (selected.Length == 0) throw new InvalidOperationException("The requested process was not present in the trace.");
using var symbols = new SymbolReader(TextWriter.Null,
    @"srv*E:\DevDependencies\YxModDll\symbols*https://msdl.microsoft.com/download/symbols;srv*E:\DevDependencies\YxModDll\symbols*https://symbolserver.unity3d.com");
foreach (var process in selected)
    foreach (var module in process.LoadedModules)
        if (Path.GetFileName(module.ModuleFile.FilePath).Equals("UnityPlayer.dll", StringComparison.OrdinalIgnoreCase))
            log.CodeAddresses.LookupSymbolsForModule(symbols, module.ModuleFile);
var samples = new List<object>();
foreach (var process in selected)
{
    var cpu = process.EventsInProcess.ByEventType<SampledProfileTraceData>()
        .Where(e => e.TimeStampRelativeMSec >= startMs && e.TimeStampRelativeMSec < endMs)
        .Select(e => (SampledProfileTraceData)e.Clone()).ToArray();
    foreach (var thread in cpu.GroupBy(e => e.ThreadID).OrderByDescending(g => g.Count()))
    {
        var leaves = new Dictionary<string, int>();
        var inclusive = new Dictionary<string, int>();
        var modules = new Dictionary<string, int>();
        var kernelOwners = new Dictionary<string, int>();
        int stacked = 0, physicsStackSamples = 0;
        foreach (var e in thread)
        {
            var ip = e.IntructionPointerCodeAddress();
            string module = Path.GetFileName(ip.ModuleFile?.FilePath ?? "JIT");
            string ipName = module + "!" + (string.IsNullOrEmpty(ip.FullMethodName) ? "0x" + ip.Address.ToString("x") : ip.FullMethodName);
            leaves[ipName] = leaves.GetValueOrDefault(ipName) + 1;
            modules[module] = modules.GetValueOrDefault(module) + 1;
            var stack = e.CallStack();
            if (stack == null) continue;
            stacked++;
            var seen = new HashSet<string>();
            bool kernelOwnerFound = false, physicsStack = false;
            for (var frame = stack; frame != null; frame = frame.Caller)
            {
                var address = frame.CodeAddress;
                string name = address.FullMethodName;
                if (string.IsNullOrEmpty(name)) name = Path.GetFileName(address.ModuleFile?.FilePath ?? "JIT") + "+0x" + address.Address.ToString("x");
                if (name.Contains("physx::", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("PhysicsManager::", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("PhysicsScene::", StringComparison.OrdinalIgnoreCase)) physicsStack = true;
                if (module.Equals("ntoskrnl.exe", StringComparison.OrdinalIgnoreCase) && !kernelOwnerFound &&
                    Path.GetFileName(address.ModuleFile?.FilePath ?? "").Equals("UnityPlayer.dll", StringComparison.OrdinalIgnoreCase))
                { kernelOwners[name] = kernelOwners.GetValueOrDefault(name) + 1; kernelOwnerFound = true; }
                if (seen.Add(name)) inclusive[name] = inclusive.GetValueOrDefault(name) + 1;
            }
            if (physicsStack) physicsStackSamples++;
        }
        samples.Add(new { processId = process.ProcessID, threadId = thread.Key, samples = thread.Count(), stacked,
            requestedStartMs = startMs, requestedEndMs = endMs, physicsStackSamples,
            physicsAttribution = "Inclusive CPU stack samples matching physx::, PhysicsManager:: or PhysicsScene::; not elapsed physics time; unresolved symbols may undercount",
            startMs = thread.Min(e => e.TimeStampRelativeMSec), endMs = thread.Max(e => e.TimeStampRelativeMSec),
            modules = modules.OrderByDescending(x => x.Value).ToArray(),
            kernelOwners = kernelOwners.OrderByDescending(x => x.Value).Take(40).ToArray(),
            leaves = leaves.OrderByDescending(x => x.Value).Take(80).ToArray(),
            inclusive = inclusive.OrderByDescending(x => x.Value).Take(120).ToArray() });
    }
}
if (samples.Count == 0) throw new InvalidOperationException("No CPU samples in the requested process/time window.");
File.WriteAllText(args[1], JsonSerializer.Serialize(samples, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Processes={selected.Length}; threads={samples.Count}; report={args[1]}");
