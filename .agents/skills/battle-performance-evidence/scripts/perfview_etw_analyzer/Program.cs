using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.Diagnostics.Symbols;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;

static void PrintUsage()
{
    Console.WriteLine(
        """
        Usage:
          dotnet run --project .agents/skills/battle-performance-evidence/scripts/perfview_etw_analyzer/perfview_etw_analyzer.csproj -c Release -- <trace.etl.zip|trace.etl|trace.etlx> [options]

        Options:
          --process <substring>    Target process name filter (default: godot)
          --pid <int>              Target specific process ID
          --symbol-dir <path>      Extra PDB search directory (may be specified multiple times)
          --sym-cache <path>       Microsoft symbol cache dir (default: %LOCALAPPDATA%\Temp\SymCache or C:\SymCache)
          --no-ms-symbols          Skip https://msdl.microsoft.com/download/symbols
          --unpack-dir <path>      Directory to unpack .etl.zip into (default: sibling 'unpacked' directory)
          --top <int>              Number of rows per table (default: 20)
          --verbose-convert        Emit TraceLog ETL->ETLX conversion warnings
        """
    );
}

if (args.Length == 0 || args.Contains("--help") || args.Contains("-h"))
{
    PrintUsage();
    return 0;
}

string inputPath = args[0];
string processFilter = "godot";
int? explicitPid = null;
var extraSymDirs = new List<string>();
string symCache = Directory.Exists(@"C:\SymCache")
    ? @"C:\SymCache"
    : Path.Combine(Path.GetTempPath(), "SymCache");
bool useMsSymbols = true;
string? unpackDir = null;
int topN = 20;
bool verboseConvert = false;

for (int i = 1; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--process" when i + 1 < args.Length:
            processFilter = args[++i];
            break;
        case "--pid" when i + 1 < args.Length && int.TryParse(args[i + 1], out int parsedPid):
            explicitPid = parsedPid;
            i++;
            break;
        case "--symbol-dir" when i + 1 < args.Length:
            extraSymDirs.Add(args[++i]);
            break;
        case "--sym-cache" when i + 1 < args.Length:
            symCache = args[++i];
            break;
        case "--no-ms-symbols":
            useMsSymbols = false;
            break;
        case "--unpack-dir" when i + 1 < args.Length:
            unpackDir = args[++i];
            break;
        case "--top" when i + 1 < args.Length && int.TryParse(args[i + 1], out int parsedTop) && parsedTop > 0:
            topN = parsedTop;
            i++;
            break;
        case "--verbose-convert":
            verboseConvert = true;
            break;
        default:
            Console.Error.WriteLine($"Unknown or incomplete option: {args[i]}");
            PrintUsage();
            return 2;
    }
}

if (!File.Exists(inputPath))
{
    Console.Error.WriteLine($"Trace file not found: {inputPath}");
    return 1;
}

inputPath = Path.GetFullPath(inputPath);
string etlxPath;
string searchExtraDir;

if (inputPath.EndsWith(".etlx", StringComparison.OrdinalIgnoreCase))
{
    etlxPath = inputPath;
    searchExtraDir = Path.GetDirectoryName(inputPath) ?? ".";
}
else
{
    string etlPath;
    if (inputPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
    {
        string targetUnpack = unpackDir ?? Path.Combine(
            Path.GetDirectoryName(inputPath) ?? Path.GetTempPath(),
            Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(inputPath)) + "_unpacked"
        );
        Directory.CreateDirectory(targetUnpack);
        etlPath = Directory.GetFiles(targetUnpack, "*.etl", SearchOption.AllDirectories).FirstOrDefault() ?? "";
        if (string.IsNullOrEmpty(etlPath))
        {
            Console.WriteLine($"[Unpack] {inputPath} -> {targetUnpack}");
            ZipFile.ExtractToDirectory(inputPath, targetUnpack, overwriteFiles: true);
            etlPath = Directory.GetFiles(targetUnpack, "*.etl", SearchOption.AllDirectories).FirstOrDefault()
                ?? throw new FileNotFoundException($"No .etl found inside {inputPath}");
        }
        searchExtraDir = targetUnpack;
    }
    else
    {
        etlPath = inputPath;
        searchExtraDir = Path.GetDirectoryName(inputPath) ?? ".";
    }

    etlxPath = Path.ChangeExtension(etlPath, ".etlx");
    if (!File.Exists(etlxPath))
    {
        Console.WriteLine($"[Convert] {etlPath} -> {etlxPath}");
        using var nullLog = new StringWriter();
        var convertOptions = new TraceLogOptions
        {
            ConversionLog = verboseConvert ? Console.Out : nullLog,
            KeepAllEvents = true,
        };
        TraceLog.CreateFromEventTraceLogFile(etlPath, etlxPath, convertOptions);
    }
}

Directory.CreateDirectory(symCache);
var symParts = new List<string>();
if (useMsSymbols)
    symParts.Add($"SRV*{symCache}*https://msdl.microsoft.com/download/symbols");
symParts.AddRange(extraSymDirs.Where(Directory.Exists));
if (Directory.Exists(searchExtraDir))
    symParts.Add(searchExtraDir);
string symPath = string.Join(';', symParts);

using var symLog = new StringWriter();
using var symReader = new SymbolReader(symLog, symPath);
symReader.SecurityCheck = _ => true;

using var traceLog = TraceLog.OpenOrConvert(etlxPath);
Console.WriteLine($"=== Session Overview ===");
Console.WriteLine($"Input     : {inputPath}");
Console.WriteLine($"ETLX      : {etlxPath}");
Console.WriteLine($"Window    : {traceLog.SessionStartTime:O} -> {traceLog.SessionEndTime:O} ({traceLog.SessionDuration.TotalSeconds:F3}s)");
Console.WriteLine($"SymPath   : {symPath}");

var matchingProcs = traceLog.Processes
    .Where(p => explicitPid.HasValue
        ? p.ProcessID == explicitPid.Value
        : p.Name.Contains(processFilter, StringComparison.OrdinalIgnoreCase))
    .OrderByDescending(p => p.CPUMSec)
    .ToList();

if (matchingProcs.Count == 0)
{
    Console.Error.WriteLine($"No matching process found (filter='{processFilter}', pid={explicitPid}).");
    return 1;
}

Console.WriteLine("\n=== Matching Processes ===");
foreach (var p in matchingProcs)
    Console.WriteLine($"  PID={p.ProcessID,-6} Name={p.Name,-18} CPU={p.CPUMSec,9:F1}ms  Cmd={p.CommandLine}");

var proc = matchingProcs[0];
Console.WriteLine($"\n=== Target Module & Symbol Provenance (PID={proc.ProcessID}, {proc.Name}) ===");
string[] wantSymMods =
{
    "coreclr", "clrjit", "ntdll", "kernelbase", "kernel32",
    "ucrtbase", "msvcp", "godot", "magic", "GodotSharp",
    "System.Private.CoreLib", "System.Collections"
};

bool sawDebugGodotSharp = false;
bool sawNativeGodotSymbols = false;
foreach (var mod in proc.LoadedModules.OrderBy(m => m.Name))
{
    if (!wantSymMods.Any(w => mod.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
        continue;
    try
    {
        traceLog.CodeAddresses.LookupSymbolsForModule(symReader, mod.ModuleFile);
        var mf = mod.ModuleFile;
        bool hasSig = mf.PdbSignature != Guid.Empty;
        if (mod.Name.Equals("godotsharp", StringComparison.OrdinalIgnoreCase)
            && mod.FilePath.Contains(@"\api\debug\", StringComparison.OrdinalIgnoreCase))
        {
            sawDebugGodotSharp = true;
        }
        if (mod.Name.StartsWith("godot", StringComparison.OrdinalIgnoreCase)
            && mod.FilePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && hasSig)
        {
            sawNativeGodotSymbols = true;
        }
        Console.WriteLine($"  {mod.Name,-34} Pdb={(string.IsNullOrEmpty(mf.PdbName) ? "<none>" : mf.PdbName),-36} Sig={(hasSig ? mf.PdbSignature.ToString() : "none")}  Path={mod.FilePath}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  {mod.Name,-34} LookupError={ex.Message}");
    }
}

Console.WriteLine("\n=== Environment Flags ===");
Console.WriteLine($"  GodotSharp Api\\Debug Loaded : {sawDebugGodotSharp} {(sawDebugGodotSharp ? "(WARNING: unoptimized GodotSharp disables ValueType/StringName/Vector2I inlining!)" : "(Release or non-Api\\Debug)")}");
Console.WriteLine($"  Godot Engine Native PDB     : {sawNativeGodotSymbols} {(sawNativeGodotSymbols ? "(Native C++ symbols present)" : "(Official stripped engine; C++ frames appear as godot!0x...)")}");

static string FormatAddr(TraceCodeAddress addr)
{
    string mod = string.IsNullOrEmpty(addr.ModuleName) ? "?" : addr.ModuleName;
    string fn = string.IsNullOrEmpty(addr.FullMethodName) ? $"0x{addr.Address:X}" : addr.FullMethodName;
    return $"{mod}!{fn}";
}

static string ClassifyModule(string mod)
{
    if (string.IsNullOrEmpty(mod) || mod == "?") return "Unknown";
    if (mod.Equals("magic", StringComparison.OrdinalIgnoreCase)) return "Managed:magic";
    if (mod.Equals("GodotSharp", StringComparison.OrdinalIgnoreCase)) return "Managed:GodotSharp";
    if (mod.StartsWith("System", StringComparison.OrdinalIgnoreCase) || mod.Equals("netstandard", StringComparison.OrdinalIgnoreCase))
        return "Managed:BCL";
    if (mod.Contains("godot", StringComparison.OrdinalIgnoreCase)) return "Native:godot.exe";
    if (mod.Equals("coreclr", StringComparison.OrdinalIgnoreCase) || mod.Equals("clrjit", StringComparison.OrdinalIgnoreCase))
        return "Native:coreclr/jit";
    if (mod.Equals("ntdll", StringComparison.OrdinalIgnoreCase) ||
        mod.Equals("kernelbase", StringComparison.OrdinalIgnoreCase) ||
        mod.Equals("kernel32", StringComparison.OrdinalIgnoreCase) ||
        mod.Equals("ntoskrnl", StringComparison.OrdinalIgnoreCase) ||
        mod.Equals("win32u", StringComparison.OrdinalIgnoreCase))
        return "Native:OS/Kernel";
    return $"Other:{mod}";
}

var samplesByTid = new Dictionary<int, List<(double TimeMs, TraceCallStack? Stack)>>();
var gcStarts = new Dictionary<int, (double TimeMs, int Depth, string Reason)>();
var gcEvents = new List<(int Depth, double StartMs, double EndMs, string Reason)>();
double? suspendStart = null;
string suspendReason = "";
var suspendIntervals = new List<(double StartMs, double EndMs, string Reason)>();

var allocByType = new Dictionary<string, (long Bytes, int Ticks)>();
var allocByMagic = new Dictionary<string, (long Bytes, int Ticks)>();
var snAllocByMagic = new Dictionary<string, (long Bytes, int Ticks)>();
var cellEntriesCallers = new Dictionary<string, (long Bytes, int Ticks)>();
var losAllocTypes = new Dictionary<string, (long Bytes, int Ticks)>();
long totalAllocBytes = 0;
int totalAllocTicks = 0;

double firstSampleMs = double.MaxValue, lastSampleMs = double.MinValue;
int totalCpuSamples = 0;

foreach (var ev in proc.EventsInProcess)
{
    if (ev.EventName == "PerfInfo/Sample")
    {
        if (!samplesByTid.TryGetValue(ev.ThreadID, out var list))
        {
            list = new List<(double, TraceCallStack?)>();
            samplesByTid[ev.ThreadID] = list;
        }
        list.Add((ev.TimeStampRelativeMSec, ev.CallStack()));
        totalCpuSamples++;
        if (ev.TimeStampRelativeMSec < firstSampleMs) firstSampleMs = ev.TimeStampRelativeMSec;
        if (ev.TimeStampRelativeMSec > lastSampleMs) lastSampleMs = ev.TimeStampRelativeMSec;
    }
    else if (ev is GCStartTraceData gcs)
    {
        gcStarts[gcs.Count] = (gcs.TimeStampRelativeMSec, gcs.Depth, gcs.Reason.ToString());
    }
    else if (ev is GCEndTraceData gce)
    {
        if (gcStarts.TryGetValue(gce.Count, out var st))
        {
            gcEvents.Add((st.Depth, st.TimeMs, gce.TimeStampRelativeMSec, st.Reason));
            gcStarts.Remove(gce.Count);
        }
    }
    else if (ev is GCSuspendEETraceData sus)
    {
        if (suspendStart == null)
        {
            suspendStart = sus.TimeStampRelativeMSec;
            suspendReason = sus.Reason.ToString();
        }
    }
    else if (ev is GCNoUserDataTraceData && ev.EventName == "GC/RestartEEStop")
    {
        if (suspendStart != null)
        {
            suspendIntervals.Add((suspendStart.Value, ev.TimeStampRelativeMSec, suspendReason));
            suspendStart = null;
        }
    }
    else if (ev is GCAllocationTickTraceData at)
    {
        long bytes = at.AllocationAmount64;
        totalAllocBytes += bytes;
        totalAllocTicks++;
        string tn = at.TypeName ?? "?";
        allocByType[tn] = allocByType.TryGetValue(tn, out var curT) ? (curT.Bytes + bytes, curT.Ticks + 1) : (bytes, 1);

        var cs = ev.CallStack();
        string? nearestMagic = null;
        bool inLos = false;
        bool seenCellEntries = false;
        string? cellEntriesCaller = null;
        for (var cur = cs; cur != null; cur = cur.Caller)
        {
            var a = cur.CodeAddress;
            if (a.ModuleName.Equals("magic", StringComparison.OrdinalIgnoreCase))
            {
                string fm = a.FullMethodName ?? "";
                if (nearestMagic == null) nearestMagic = fm;
                if (fm.Contains("HasClearTargetLine(")) inLos = true;
                if (seenCellEntries && cellEntriesCaller == null) cellEntriesCaller = fm;
                if (fm.Contains("BattleState.CellEntries(")) seenCellEntries = true;
            }
        }
        string mk = nearestMagic ?? "(non-magic)";
        allocByMagic[mk] = allocByMagic.TryGetValue(mk, out var curM) ? (curM.Bytes + bytes, curM.Ticks + 1) : (bytes, 1);
        if (tn == "Godot.StringName")
            snAllocByMagic[mk] = snAllocByMagic.TryGetValue(mk, out var curS) ? (curS.Bytes + bytes, curS.Ticks + 1) : (bytes, 1);
        if (inLos)
            losAllocTypes[tn] = losAllocTypes.TryGetValue(tn, out var curL) ? (curL.Bytes + bytes, curL.Ticks + 1) : (bytes, 1);
        if (seenCellEntries)
        {
            string ck = cellEntriesCaller ?? "(none)";
            cellEntriesCallers[ck] = cellEntriesCallers.TryGetValue(ck, out var curC) ? (curC.Bytes + bytes, curC.Ticks + 1) : (bytes, 1);
        }
    }
}

double windowMs = (lastSampleMs > firstSampleMs) ? (lastSampleMs - firstSampleMs) : traceLog.SessionDuration.TotalMilliseconds;
if (windowMs <= 0) windowMs = 1.0;

Console.WriteLine($"\n=== Hardware CPU Samples by Thread (Total={totalCpuSamples}, Span={firstSampleMs:F1}..{lastSampleMs:F1} ms = {windowMs:F1} ms) ===");
var sortedThreads = samplesByTid.OrderByDescending(kv => kv.Value.Count).ToList();
foreach (var (tid, list) in sortedThreads.Take(8))
{
    var th = proc.Threads.FirstOrDefault(t => t.ThreadID == tid);
    Console.WriteLine($"  TID={tid,-6} Samples={list.Count,-7} ({list.Count * 100.0 / Math.Max(1, totalCpuSamples),5:F2}%) Name={th?.ThreadInfo ?? ""}");
}

Console.WriteLine($"\n=== GC & STW Summary (Window={windowMs:F1} ms) ===");
foreach (var g in gcEvents.GroupBy(x => x.Depth).OrderBy(x => x.Key))
    Console.WriteLine($"  Gen{g.Key}: count={g.Count(),4}, totalGC={g.Sum(x => x.EndMs - x.StartMs),7:F1} ms");
double totalGcMs = gcEvents.Sum(x => x.EndMs - x.StartMs);
Console.WriteLine($"  All GC Events: count={gcEvents.Count}, GCStart..Stop={totalGcMs:F1} ms ({totalGcMs * 100.0 / windowMs:F2}% of window)");
foreach (var grp in suspendIntervals.GroupBy(s => s.Reason).OrderByDescending(g => g.Sum(x => x.EndMs - x.StartMs)))
{
    double tot = grp.Sum(x => x.EndMs - x.StartMs);
    Console.WriteLine($"  SuspendEE ({grp.Key}): count={grp.Count()}, total={tot:F1} ms ({tot * 100.0 / windowMs:F2}% of window), avg={tot / grp.Count():F2} ms, max={grp.Max(x => x.EndMs - x.StartMs):F2} ms");
}

if (sortedThreads.Count == 0)
{
    Console.WriteLine("No PerfInfo/Sample hardware CPU samples found in target process.");
    return 0;
}

int mainTid = sortedThreads[0].Key;
var mainSamples = sortedThreads[0].Value;
int mainTotal = mainSamples.Count;
Console.WriteLine($"\n=== Main Battle Thread TID={mainTid} (Hardware CPU Samples={mainTotal}) ===");

var leafBucket = new Dictionary<string, int>();
var exclFrames = new Dictionary<string, int>();
var inclMagic = new Dictionary<string, int>();
var godotByInterop = new Dictionary<string, int>();
var godotByMagic = new Dictionary<string, int>();
var coreclrExcl = new Dictionary<string, int>();
var utf32Callers = new Dictionary<string, int>();

string[] trackedSubtrees =
{
    "ChooseCommand", "IssueCommand", "Other",
    "RefreshObservations", "EstimateTerrainRayDisadvantageDelta", "PreviewSkillCommand"
};
var bucketUnderSubtree = trackedSubtrees.ToDictionary(k => k, _ => new Dictionary<string, int>());

foreach (var (_, cs) in mainSamples)
{
    if (cs == null)
    {
        leafBucket["NoStack"] = leafBucket.GetValueOrDefault("NoStack") + 1;
        continue;
    }

    var leafAddr = cs.CodeAddress;
    string bucket = ClassifyModule(leafAddr.ModuleName);
    leafBucket[bucket] = leafBucket.GetValueOrDefault(bucket) + 1;

    string leafName = FormatAddr(leafAddr);
    exclFrames[leafName] = exclFrames.GetValueOrDefault(leafName) + 1;
    if (bucket == "Native:coreclr/jit")
        coreclrExcl[leafName] = coreclrExcl.GetValueOrDefault(leafName) + 1;

    var seenMagic = new HashSet<string>();
    string? nearestInterop = null;
    string? nearestMagic = null;
    bool inCC = false, inIC = false, inRO = false, inETRDD = false, inPreview = false;

    for (var cur = cs; cur != null; cur = cur.Caller)
    {
        var a = cur.CodeAddress;
        string fm = a.FullMethodName ?? "";
        if (a.ModuleName.Equals("magic", StringComparison.OrdinalIgnoreCase))
        {
            string full = FormatAddr(a);
            if (seenMagic.Add(full))
                inclMagic[full] = inclMagic.GetValueOrDefault(full) + 1;
            if (nearestMagic == null) nearestMagic = fm;
            if (fm.Contains("BattleAiService.ChooseCommand(") || fm.Contains("BattleAiDecisionEngine.ChooseCommand")) inCC = true;
            if (fm.Contains("BattleRuntimeModule.IssueCommand(") || fm.Contains("BattleRuntimeModule.IssueCommandCore(")) inIC = true;
            if (fm.Contains("BattleConcealmentService.RefreshObservations(")) inRO = true;
            if (fm.Contains("EstimateTerrainRayDisadvantageDelta(")) inETRDD = true;
            if (fm.Contains("PreviewSkillCommand(")) inPreview = true;
        }
        else if (nearestInterop == null && a.ModuleName.Equals("GodotSharp", StringComparison.OrdinalIgnoreCase) && fm.Contains("godotsharp_"))
        {
            nearestInterop = fm;
        }
    }

    string topTree = inCC ? "ChooseCommand" : (inIC ? "IssueCommand" : "Other");
    bucketUnderSubtree[topTree][bucket] = bucketUnderSubtree[topTree].GetValueOrDefault(bucket) + 1;
    if (inRO) bucketUnderSubtree["RefreshObservations"][bucket] = bucketUnderSubtree["RefreshObservations"].GetValueOrDefault(bucket) + 1;
    if (inETRDD) bucketUnderSubtree["EstimateTerrainRayDisadvantageDelta"][bucket] = bucketUnderSubtree["EstimateTerrainRayDisadvantageDelta"].GetValueOrDefault(bucket) + 1;
    if (inPreview) bucketUnderSubtree["PreviewSkillCommand"][bucket] = bucketUnderSubtree["PreviewSkillCommand"].GetValueOrDefault(bucket) + 1;

    if (bucket == "Native:godot.exe")
    {
        string ik = nearestInterop ?? "(no-godotsharp-frame-in-stack)";
        godotByInterop[ik] = godotByInterop.GetValueOrDefault(ik) + 1;
        string mk = nearestMagic ?? "(no-magic-frame)";
        godotByMagic[mk] = godotByMagic.GetValueOrDefault(mk) + 1;
    }

    if ((leafAddr.FullMethodName ?? "").Contains("UTF32Encoding", StringComparison.Ordinal))
    {
        string mk = nearestMagic ?? "(no-magic-frame)";
        utf32Callers[mk] = utf32Callers.GetValueOrDefault(mk) + 1;
    }
}

Console.WriteLine("\n--- Main Thread Leaf Module Breakdown (Hardware CPU %) ---");
foreach (var (k, v) in leafBucket.OrderByDescending(kv => kv.Value))
    Console.WriteLine($"  {v * 100.0 / mainTotal,6:F2}%  ({v,6})  {k}");

Console.WriteLine("\n--- Subtree Breakdown (Managed vs Native:godot.exe vs coreclr vs OS) ---");
foreach (var key in trackedSubtrees)
{
    var d = bucketUnderSubtree[key];
    int tot = d.Values.Sum();
    if (tot == 0) continue;
    int mMagic = d.GetValueOrDefault("Managed:magic");
    int mBcl = d.GetValueOrDefault("Managed:BCL");
    int mGs = d.GetValueOrDefault("Managed:GodotSharp");
    int nGodot = d.GetValueOrDefault("Native:godot.exe");
    int nClr = d.GetValueOrDefault("Native:coreclr/jit");
    int nOs = d.GetValueOrDefault("Native:OS/Kernel");
    Console.WriteLine($"  {key,-36} {tot * 100.0 / mainTotal,5:F2}%W | Managed={(mMagic + mBcl + mGs) * 100.0 / tot,5:F1}% (magic {mMagic * 100.0 / tot,4:F1}%, BCL {mBcl * 100.0 / tot,4:F1}%, GS {mGs * 100.0 / tot,4:F1}%) | godot.exe={nGodot * 100.0 / tot,4:F1}% ({nGodot * 100.0 / mainTotal,5:F2}%W) | coreclr={nClr * 100.0 / tot,5:F1}% ({nClr * 100.0 / mainTotal,5:F2}%W) | OS={nOs * 100.0 / tot,4:F1}%");
}

Console.WriteLine($"\n--- Top {topN} Inclusive magic!* Methods (Main Thread Hardware CPU) ---");
foreach (var (k, v) in inclMagic.OrderByDescending(kv => kv.Value).Take(topN))
    Console.WriteLine($"  {v * 100.0 / mainTotal,6:F2}%  ({v,6})  {k}");

Console.WriteLine($"\n--- Top {topN} Exclusive Frames (Main Thread Hardware CPU) ---");
foreach (var (k, v) in exclFrames.OrderByDescending(kv => kv.Value).Take(topN))
    Console.WriteLine($"  {v * 100.0 / mainTotal,6:F2}%  ({v,6})  {k}");

int godotTotal = leafBucket.GetValueOrDefault("Native:godot.exe");
Console.WriteLine($"\n--- Native:godot.exe ({godotTotal} samples = {godotTotal * 100.0 / mainTotal:F2}% of Main Thread CPU) ---");
Console.WriteLine($"  Decision Hint: {(godotTotal * 100.0 / mainTotal < 15.0 ? "Native:godot.exe is low (<15%); building a custom symbol-bearing Godot C++ engine is NOT needed." : "Native:godot.exe >= 15%; consider compiling a symbol-bearing Godot 4.6.2 engine if internal C++ breakdown is needed.")}");
foreach (var (k, v) in godotByMagic.OrderByDescending(kv => kv.Value).Take(Math.Min(15, topN)))
    Console.WriteLine($"  {v * 100.0 / Math.Max(1, godotTotal),6:F2}% of godot  ({v * 100.0 / mainTotal,5:F2}%W, {v,5})  {k}");

Console.WriteLine($"\n--- Top {Math.Min(15, topN)} Exclusive Native:coreclr/jit Frames ---");
foreach (var (k, v) in coreclrExcl.OrderByDescending(kv => kv.Value).Take(Math.Min(15, topN)))
    Console.WriteLine($"  {v * 100.0 / mainTotal,6:F2}%  ({v,5})  {k}");

Console.WriteLine($"\n--- Top {Math.Min(15, topN)} magic!* Callers of UTF32Encoding (StringName.ToString / ConvertStringToManaged) ---");
foreach (var (k, v) in utf32Callers.OrderByDescending(kv => kv.Value).Take(Math.Min(15, topN)))
    Console.WriteLine($"  {v * 100.0 / mainTotal,6:F2}%W ({v,5})  {k}");

Console.WriteLine("\n--- Secondary Threads Check (Finalizer / BGC / TieredJIT) ---");
foreach (var (tid, list) in sortedThreads.Skip(1).Take(3))
{
    var dIncl = new Dictionary<string, int>();
    foreach (var (_, cs) in list)
    {
        if (cs == null) continue;
        var seen = new HashSet<string>();
        for (var cur = cs; cur != null; cur = cur.Caller)
        {
            string nm = FormatAddr(cur.CodeAddress);
            if (seen.Add(nm)) dIncl[nm] = dIncl.GetValueOrDefault(nm) + 1;
        }
    }
    int finalizeEtw = dIncl.Where(kv => kv.Key.Contains("SendFinalizeObjectEvent", StringComparison.Ordinal)).Sum(kv => kv.Value);
    Console.WriteLine($"  TID={tid} (Samples={list.Count}){(finalizeEtw > list.Count / 2 ? $" [NOTE: {finalizeEtw * 100.0 / list.Count:F1}% in ETW SendFinalizeObjectEvent overhead]" : "")}:");
    foreach (var (k, v) in dIncl.OrderByDescending(kv => kv.Value).Take(6))
        Console.WriteLine($"    incl {v * 100.0 / list.Count,5:F1}% ({v,5}) {k}");
}

Console.WriteLine($"\n=== GCAllocationTick Summary (Ticks={totalAllocTicks}, Total={totalAllocBytes / (1024.0 * 1024.0):F1} MiB in window) ===");
if (totalAllocTicks > 0)
{
    Console.WriteLine($"--- Top {topN} Allocated Types ---");
    foreach (var (k, v) in allocByType.OrderByDescending(kv => kv.Value.Bytes).Take(topN))
        Console.WriteLine($"  {v.Bytes * 100.0 / totalAllocBytes,6:F2}%  ({v.Bytes / (1024.0 * 1024.0),7:F1} MiB, {v.Ticks,5} ticks)  {k}");

    Console.WriteLine($"\n--- Top {topN} Nearest magic!* Allocators ---");
    foreach (var (k, v) in allocByMagic.OrderByDescending(kv => kv.Value.Bytes).Take(topN))
        Console.WriteLine($"  {v.Bytes * 100.0 / totalAllocBytes,6:F2}%  ({v.Bytes / (1024.0 * 1024.0),7:F1} MiB, {v.Ticks,5} ticks)  {k}");

    Console.WriteLine($"\n--- Top {Math.Min(15, topN)} magic!* Allocators of Godot.StringName ---");
    foreach (var (k, v) in snAllocByMagic.OrderByDescending(kv => kv.Value.Bytes).Take(Math.Min(15, topN)))
        Console.WriteLine($"  {v.Bytes / (1024.0 * 1024.0),6:F1} MiB ({v.Ticks,5} ticks)  {k}");

    if (losAllocTypes.Count > 0)
    {
        Console.WriteLine("\n--- Top 10 Types Allocated Inside HasClearTargetLine ---");
        foreach (var (k, v) in losAllocTypes.OrderByDescending(kv => kv.Value.Bytes).Take(10))
            Console.WriteLine($"  {v.Bytes / (1024.0 * 1024.0),6:F1} MiB ({v.Ticks,5} ticks)  {k}");
    }

    if (cellEntriesCallers.Count > 0)
    {
        Console.WriteLine("\n--- Top 10 Callers of BattleState.CellEntries(bool) ---");
        foreach (var (k, v) in cellEntriesCallers.OrderByDescending(kv => kv.Value.Bytes).Take(10))
            Console.WriteLine($"  {v.Bytes / (1024.0 * 1024.0),6:F1} MiB ({v.Ticks,5} ticks)  {k}");
    }
}

return 0;
