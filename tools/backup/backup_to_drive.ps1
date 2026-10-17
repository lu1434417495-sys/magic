<#
.SYNOPSIS
Create a dated ZIP of the entire project and upload it to the configured Google Drive.
.DESCRIPTION
Includes hidden files, .git, ignored media, caches and empty directories. Does not
use git archive or .gitignore. Saves ZIPs and logs outside the source tree. Existing
backups are never pruned. Save your work and pause builds/edits during compression;
detected source changes abort the backup. This is not a filesystem snapshot.
.EXAMPLE
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\backup_to_drive.ps1
.EXAMPLE
.\backup_to_drive.ps1 -SkipUpload -Destination D:\magic-cloud-backups
#>
[CmdletBinding()]
param(
    [string]$SourcePath = '',
    [string]$Destination = 'D:\magic-cloud-backups',
    [string]$RemoteFolder = 'magic-backups',
    [switch]$SkipUpload
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$logPath = $null
$partialPath = $null
$ownsPartial = $false
$runLock = $null

function Write-BackupLog([string]$Message) {
    $line = '[{0}] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
    Write-Host $line
    if ($logPath) { Add-Content -LiteralPath $logPath -Value $line -Encoding UTF8 }
}

function Assert-NoReparseAncestor([string]$Path) {
    $current = [System.IO.DirectoryInfo]::new($Path)
    while ($null -ne $current) {
        if ($current.Exists -and ($current.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "A junction/symlink is not supported in this path: $($current.FullName)"
        }
        $current = $current.Parent
    }
}

function Get-BackupInventory([string]$Root) {
    $files = [Collections.Generic.List[object]]::new()
    $directories = [Collections.Generic.List[string]]::new()
    $pending = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $pending.Push([IO.DirectoryInfo]::new($Root))
    [long]$totalBytes = 0
    while ($pending.Count -gt 0) {
        foreach ($item in $pending.Pop().GetFileSystemInfos()) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Cannot archive a junction/symlink safely: $($item.FullName)"
            }
            $relative = $item.FullName.Substring($Root.Length + 1).Replace('\', '/')
            if ($item -is [IO.DirectoryInfo]) {
                $directories.Add($relative)
                $pending.Push($item)
            } else {
                $files.Add([pscustomobject]@{
                    FullName = $item.FullName
                    Relative = $relative
                    Length = $item.Length
                    WriteTicks = $item.LastWriteTimeUtc.Ticks
                })
                $totalBytes += $item.Length
            }
        }
    }
    return [pscustomobject]@{ Files = $files; Directories = $directories; Bytes = $totalBytes }
}

function Assert-SourceUnchanged($Before, $After) {
    if ($Before.Files.Count -ne $After.Files.Count -or
        $Before.Directories.Count -ne $After.Directories.Count) {
        throw 'Source files/directories changed during compression. Pause edits/builds and run again.'
    }
    $remaining = @{}
    foreach ($file in $Before.Files) { $remaining[$file.Relative] = $file }
    foreach ($file in $After.Files) {
        $original = $remaining[$file.Relative]
        if ($null -eq $original -or $original.Length -ne $file.Length -or
            $original.WriteTicks -ne $file.WriteTicks) {
            throw "Source changed during compression: $($file.Relative). Run again after saving your work."
        }
    }
    $directoryNames = @{}
    foreach ($directory in $Before.Directories) { $directoryNames[$directory] = $true }
    foreach ($directory in $After.Directories) {
        if (-not $directoryNames.ContainsKey($directory)) {
            throw "Source directory changed during compression: $directory"
        }
    }
}

function Write-ProjectZip($Inventory, [string]$Path, [string]$RootName) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    $script:ownsPartial = $true
    $zip = $null
    try {
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $false)
        [void]$zip.CreateEntry("$RootName/")
        foreach ($directory in $Inventory.Directories) { [void]$zip.CreateEntry("$RootName/$directory/") }
        $timer = [Diagnostics.Stopwatch]::StartNew()
        [long]$completedBytes = 0
        $completedFiles = 0
        foreach ($file in $Inventory.Files) {
            $inputStream = [IO.File]::Open($file.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            $entryStream = $null
            try {
                $current = [IO.FileInfo]::new($file.FullName)
                if ($current.Length -ne $file.Length -or $current.LastWriteTimeUtc.Ticks -ne $file.WriteTicks) {
                    throw "Source changed before it could be archived: $($file.Relative)"
                }
                $entry = $zip.CreateEntry("$RootName/$($file.Relative)", [IO.Compression.CompressionLevel]::Optimal)
                if ($current.LastWriteTime.Year -ge 1980 -and $current.LastWriteTime.Year -le 2107) {
                    $entry.LastWriteTime = [DateTimeOffset]$current.LastWriteTime
                }
                $entryStream = $entry.Open()
                $inputStream.CopyTo($entryStream)
            } finally {
                if ($null -ne $entryStream) { $entryStream.Dispose() }
                $inputStream.Dispose()
            }
            $completedFiles++
            $completedBytes += $file.Length
            if ($timer.Elapsed.TotalSeconds -ge 20) {
                Write-BackupLog ('Compressing: {0}/{1} files, {2:N1}/{3:N1} MiB' -f
                    $completedFiles, $Inventory.Files.Count, ($completedBytes / 1MB), ($Inventory.Bytes / 1MB))
                $timer.Restart()
            }
        }
    } finally {
        if ($null -ne $zip) { $zip.Dispose() }
        $stream.Dispose()
    }
}

function Invoke-RcloneJson([string[]]$CommandArguments) {
    $result = @(& $rcloneExe @rcloneCommon @CommandArguments)
    if ($LASTEXITCODE -ne 0) { throw "rclone $($CommandArguments[0]) failed (exit $LASTEXITCODE). See $logPath" }
    return (ConvertFrom-Json -InputObject ($result -join "`n"))
}

try {
    if ([string]::IsNullOrWhiteSpace($SourcePath)) {
        $SourcePath = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
    }
    $source = (Resolve-Path -LiteralPath $SourcePath).ProviderPath
    if ($source -eq [IO.Path]::GetPathRoot($source)) { throw 'Source must be a project directory, not a drive root.' }
    $source = $source.TrimEnd('\')
    if (-not [IO.Directory]::Exists($source)) { throw "Source directory not found: $source" }
    $rootName = [IO.Path]::GetFileName($source)
    if ([string]::IsNullOrWhiteSpace($rootName)) { throw 'Source must be a project directory, not a drive root.' }
    $output = [IO.Path]::GetFullPath($Destination)
    if ($output -ne [IO.Path]::GetPathRoot($output)) { $output = $output.TrimEnd('\') }
    if ($output.Equals($source, [StringComparison]::OrdinalIgnoreCase) -or
        $output.StartsWith($source + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Destination must be outside SourcePath, to prevent including backups in themselves.'
    }
    Assert-NoReparseAncestor $source
    Assert-NoReparseAncestor $output
    $RemoteFolder = $RemoteFolder.Replace('\', '/').Trim('/')
    if ([string]::IsNullOrWhiteSpace($RemoteFolder) -or $RemoteFolder.Contains(':') -or
        ($RemoteFolder.Split('/') | Where-Object { $_ -eq '.' -or $_ -eq '..' -or $_ -eq '' })) {
        throw 'RemoteFolder must be a non-empty relative folder in magicdrive.'
    }

    $setupRoot = Join-Path $env:LOCALAPPDATA 'magic-drive-backup'
    $rcloneExe = Join-Path $setupRoot 'rclone-v1.75.2-windows-amd64\rclone.exe'
    $configPath = Join-Path $setupRoot 'rclone.conf'
    if (-not $SkipUpload) {
        foreach ($requiredPath in @($rcloneExe, $configPath)) {
            if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) { throw "Missing upload setup: $requiredPath" }
        }
    }

    [void][IO.Directory]::CreateDirectory($output)
    $lockPath = Join-Path $output '.backup.lock'
    $runLock = [IO.File]::Open($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    # Use the user's China time zone even when a scheduler has a different system time zone.
    $backupTime = [TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTime]::UtcNow, 'China Standard Time')
    $baseName = 'magic-' + $backupTime.ToString('yyyyMMdd-HHmmss')
    $archivePath = Join-Path $output ($baseName + '.zip')
    $candidateLog = Join-Path $output ($baseName + '.log')
    $partialPath = $archivePath + '.partial'
    foreach ($candidate in @($archivePath, $candidateLog, $partialPath)) {
        if (Test-Path -LiteralPath $candidate) { throw "Backup name already exists; wait a second and retry: $candidate" }
    }
    $logPath = $candidateLog
    $rcloneCommon = @('--config', $configPath, '--log-file', $logPath, '--log-level', 'INFO')
    Write-BackupLog "Source: $source"
    Write-BackupLog "Archive: $archivePath"
    Write-BackupLog 'Scope: ALL files, including hidden files, Git history, ignored media and caches.'
    $inventory = Get-BackupInventory $source
    if ($inventory.Files.Count -eq 0) { throw 'Source directory contains no files.' }
    Write-BackupLog ('Inventory: {0} files, {1} directories, {2:N1} MiB' -f
        $inventory.Files.Count, $inventory.Directories.Count, ($inventory.Bytes / 1MB))
    $outputDrive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($output))
    if ($outputDrive.AvailableFreeSpace -lt ($inventory.Bytes + 256MB)) {
        throw 'Insufficient local free space for a full archive and working margin.'
    }
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    Write-ProjectZip $inventory $partialPath $rootName
    Write-BackupLog 'Checking source inventory for changes during compression...'
    Assert-SourceUnchanged $inventory (Get-BackupInventory $source)
    [IO.File]::Move($partialPath, $archivePath)
    $ownsPartial = $false
    $archiveSize = ([IO.FileInfo]::new($archivePath)).Length
    $localHash = (Get-FileHash -LiteralPath $archivePath -Algorithm MD5).Hash.ToLowerInvariant()
    Write-BackupLog "ZIP complete: $archiveSize bytes; MD5=$localHash"
    if ($SkipUpload) {
        Write-BackupLog 'SUCCESS (local only; upload was skipped).'
    } else {
        $quota = Invoke-RcloneJson @('about', 'magicdrive:', '--json')
        if ($null -eq $quota.free -or [long]$quota.free -lt $archiveSize) {
            throw 'Insufficient Google Drive free space. Local ZIP retained; no old backups were deleted.'
        }
        $remotePath = 'magicdrive:' + $RemoteFolder + '/' + [IO.Path]::GetFileName($archivePath)
        Write-BackupLog "Uploading to $remotePath (transfer progress is written to this log)..."
        & $rcloneExe @rcloneCommon copyto $archivePath $remotePath --immutable --retries 3 --stats 30s --stats-one-line
        if ($LASTEXITCODE -ne 0) { throw "Upload failed (exit $LASTEXITCODE). Local ZIP retained: $archivePath" }
        $remote = Invoke-RcloneJson @('lsjson', $remotePath, '--stat', '--hash-type', 'MD5')
        if ([long]$remote.Size -ne $archiveSize -or [string]$remote.Hashes.MD5 -ne $localHash) {
            throw 'Remote size/MD5 verification failed. Local ZIP retained; check the log before using the remote file.'
        }
        Write-BackupLog "SUCCESS: Google Drive size and MD5 match. Local ZIP retained: $archivePath"
        Write-BackupLog "Open: https://drive.google.com/file/d/$($remote.ID)/view"
    }
} catch {
    $failure = $_.Exception.Message
    if ($ownsPartial -and $partialPath -and (Test-Path -LiteralPath $partialPath)) {
        Remove-Item -LiteralPath $partialPath -Force -ErrorAction SilentlyContinue
    }
    try { Write-BackupLog "FAILED: $failure" } catch { [Console]::Error.WriteLine($failure) }
    exit 1
} finally {
    if ($null -ne $runLock) { $runLock.Dispose() }
}
