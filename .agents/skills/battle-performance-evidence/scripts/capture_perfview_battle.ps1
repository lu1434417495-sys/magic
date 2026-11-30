<#
.SYNOPSIS
    Capture a PerfView ETW mixed-stack trace (hardware CPU + CLR GC/JIT/AllocationTick)
    for a Godot 4.6.2 .NET battle benchmark or an already-running Godot process.

.DESCRIPTION
    Must be run from an Administrator PowerShell (ETW kernel Profile sampling requires elevation).
    In benchmark mode (default), backs up .godot/mono/temp/bin/Debug/magic.{dll,pdb,runtimeconfig.json},
    copies the matching Release artifacts into bin/Debug (headless Godot loads bin/Debug/magic.dll),
    waits for -TriggerPattern in benchmark stdout before starting PerfView collection, and always
    restores the original Debug artifacts in a finally block with SHA-256 verification.
    All trace and log outputs go to an external -OutDir (never inside the repository).
#>
param(
    [string]$RepoRoot = "",
    [string]$ScriptPath = "tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs",
    [string]$TriggerPattern = "decisions=32\b",
    [int]$CollectSeconds = 45,
    [int]$WarmupAiTurns = 0,
    [int]$MaxAiTurns = 256,
    [int]$MaxIterations = 3000,
    [int]$ProgressEvery = 32,
    [int]$CircularMB = 1024,
    [string]$OutDir = "",
    [string]$TraceName = "battle-perfview.etl",
    [string]$PerfViewPath = "",
    [string]$GodotPath = "",
    [switch]$BuildRelease,
    [switch]$AttachOnly,
    [switch]$LowOverheadClrEvents
)

$ErrorActionPreference = "Stop"

$principal = New-Object Security.Principal.WindowsPrincipal(
    [Security.Principal.WindowsIdentity]::GetCurrent()
)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Error "PerfView ETW kernel CPU sampling requires Administrator privileges. Re-run from an elevated PowerShell."
    exit 1
}

function Resolve-PerfView([string]$ExplicitPath) {
    if ($ExplicitPath -and (Test-Path $ExplicitPath)) { return (Resolve-Path $ExplicitPath).Path }
    $cmd = Get-Command perfview, perfview.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd) { return $cmd.Source }
    $wingetPkg = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\Microsoft.PerfView*" -Recurse -Filter "perfview.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($wingetPkg) { return $wingetPkg.FullName }
    throw "PerfView.exe not found. Install via: winget install --id Microsoft.PerfView --exact --source winget"
}

function Resolve-GodotConsole([string]$ExplicitPath) {
    if ($ExplicitPath -and (Test-Path $ExplicitPath)) { return (Resolve-Path $ExplicitPath).Path }
    $cmd = Get-Command godot_console, godot_console.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd) { return $cmd.Source }
    $godotCmd = Get-Command godot, godot.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($godotCmd) {
        $sibling = Join-Path (Split-Path $godotCmd.Source -Parent) "godot_console.exe"
        if (Test-Path $sibling) { return $sibling }
        return $godotCmd.Source
    }
    throw "godot_console.exe not found on PATH. Pass -GodotPath explicitly."
}

$perfview = Resolve-PerfView $PerfViewPath

if (-not $RepoRoot) {
    $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..\..")).Path
} else {
    $RepoRoot = (Resolve-Path $RepoRoot).Path
}

if (-not $OutDir) {
    $stamp = Get-Date -Format "yyyyMMdd-HHmmss"
    $OutDir = Join-Path $env:TEMP "magic-perfview\$stamp"
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$etlPath = Join-Path $OutDir $TraceName
$pvLog   = Join-Path $OutDir "perfview.log"
$clrEvents = if ($LowOverheadClrEvents) {
    "GC+JITSymbols+Exception+Loader+Stack"
} else {
    "Default"
}

foreach ($old in @($etlPath, "$etlPath.zip", $pvLog)) {
    if (Test-Path $old) { Remove-Item $old -Force }
}

if ($AttachOnly) {
    Write-Host "[PerfView] AttachOnly mode: collecting ${CollectSeconds}s (ClrEvents=$clrEvents) -> $etlPath.zip"
    & $perfview collect $etlPath `
        /AcceptEULA /NoGui /Merge:true /Zip:true `
        "/CircularMB:$CircularMB" "/MaxCollectSec:$CollectSeconds" `
        /KernelEvents=Default+Profile `
        "/ClrEvents:$clrEvents" `
        "/LogFile:$pvLog"
    $pvExit = $LASTEXITCODE
    Write-Host "[PerfView] ExitCode=$pvExit Output=$etlPath.zip Log=$pvLog"
    exit $pvExit
}

$godot    = Resolve-GodotConsole $GodotPath
$debugDir = Join-Path $RepoRoot ".godot\mono\temp\bin\Debug"
$relDir   = Join-Path $RepoRoot ".godot\mono\temp\bin\Release"
$bakDir   = Join-Path $OutDir "debug-bak"
New-Item -ItemType Directory -Force -Path $bakDir | Out-Null

if ($BuildRelease) {
    Write-Host "[Build] dotnet build magic.csproj -c Release -v minimal"
    Push-Location $RepoRoot
    try {
        dotnet build magic.csproj -c Release -v minimal
        if ($LASTEXITCODE -ne 0) { throw "Release build failed with exit code $LASTEXITCODE" }
    } finally {
        Pop-Location
    }
}

$files = @("magic.dll", "magic.pdb", "magic.runtimeconfig.json")
foreach ($f in $files) {
    if (-not (Test-Path (Join-Path $relDir $f))) { throw "Missing Release artifact: $(Join-Path $relDir $f). Run with -BuildRelease or build Release first." }
    if (-not (Test-Path (Join-Path $debugDir $f))) { throw "Missing Debug artifact: $(Join-Path $debugDir $f). Build Debug first so backup/restore is valid." }
}

foreach ($f in $files) { Copy-Item (Join-Path $debugDir $f) (Join-Path $bakDir $f) -Force }
$bakHash = (Get-FileHash (Join-Path $bakDir "magic.dll")).Hash
$relHash = (Get-FileHash (Join-Path $relDir "magic.dll")).Hash
Write-Host "[Setup] RepoRoot           : $RepoRoot"
Write-Host "[Setup] PerfView           : $perfview"
Write-Host "[Setup] Godot              : $godot"
Write-Host "[Setup] Backup Debug SHA   : $bakHash"
Write-Host "[Setup] Target Release SHA : $relHash"

$benchOut = Join-Path $OutDir "benchmark.json"
$benchLog = Join-Path $OutDir "bench-stdout.log"
$benchErr = Join-Path $OutDir "bench-stderr.log"
foreach ($old in @($benchOut, $benchLog, $benchErr)) {
    if (Test-Path $old) { Remove-Item $old -Force }
}

$benchExit = 1
$pvExit = 1
$godotProc = $null
try {
    foreach ($f in $files) { Copy-Item (Join-Path $relDir $f) (Join-Path $debugDir $f) -Force }

    $env:AI_LARGE_BENCH_WARMUP_AI_TURNS = "$WarmupAiTurns"
    $env:AI_LARGE_BENCH_MAX_AI_TURNS    = "$MaxAiTurns"
    $env:AI_LARGE_BENCH_MEASURED_RUNS   = "1"
    $env:AI_LARGE_BENCH_MAX_ITERATIONS  = "$MaxIterations"
    $env:AI_LARGE_BENCH_PROGRESS_EVERY  = "$ProgressEvery"
    $env:AI_LARGE_BENCH_OUTPUT_FILE     = $benchOut

    Write-Host "[Bench] Launching $ScriptPath (max_ai_turns=$MaxAiTurns)..."
    $godotProc = Start-Process -FilePath $godot `
        -ArgumentList @("--headless", "--path", $RepoRoot, "--script", $ScriptPath) `
        -RedirectStandardOutput $benchLog `
        -RedirectStandardError $benchErr `
        -PassThru -NoNewWindow
    Write-Host "[Bench] Godot PID=$($godotProc.Id); waiting for /$TriggerPattern/ in $benchLog..."

    $triggered = [string]::IsNullOrEmpty($TriggerPattern)
    while (-not $triggered -and -not $godotProc.HasExited) {
        if (Test-Path $benchLog) {
            $txt = Get-Content $benchLog -Raw -ErrorAction SilentlyContinue
            if ($txt -and $txt -match $TriggerPattern) {
                $triggered = $true
                break
            }
        }
        Start-Sleep -Milliseconds 250
    }

    if (-not $triggered) {
        throw "Benchmark exited before matching /$TriggerPattern/ (ExitCode=$($godotProc.ExitCode)). Inspect $benchLog and $benchErr."
    }

    Write-Host "[PerfView] Trigger matched; collecting ${CollectSeconds}s (ClrEvents=$clrEvents) -> $etlPath.zip"
    & $perfview collect $etlPath `
        /AcceptEULA /NoGui /Merge:true /Zip:true `
        "/CircularMB:$CircularMB" "/MaxCollectSec:$CollectSeconds" `
        /KernelEvents=Default+Profile `
        "/ClrEvents:$clrEvents" `
        "/LogFile:$pvLog"
    $pvExit = $LASTEXITCODE
    Write-Host "[PerfView] ExitCode=$pvExit"

    if (-not $godotProc.HasExited) {
        Write-Host "[Bench] Waiting for benchmark process to complete..."
        $godotProc.WaitForExit()
    }
    $benchExit = $godotProc.ExitCode
    Write-Host "[Bench] ExitCode=$benchExit"
    Write-Host "[Artifacts]"
    Write-Host "  Trace       : $etlPath.zip"
    Write-Host "  Benchmark   : $benchOut"
    Write-Host "  BenchStdout : $benchLog"
    Write-Host "  BenchStderr : $benchErr"
    Write-Host "  PerfViewLog : $pvLog"
}
finally {
    foreach ($f in $files) {
        $bakFile = Join-Path $bakDir $f
        if (Test-Path $bakFile) { Copy-Item $bakFile (Join-Path $debugDir $f) -Force }
    }
    $restoredHash = (Get-FileHash (Join-Path $debugDir "magic.dll")).Hash
    Write-Host "[Cleanup] Restored Debug SHA: $restoredHash (MATCH=$($restoredHash -eq $bakHash))"
}

if ($pvExit -ne 0) { exit $pvExit }
exit $benchExit
