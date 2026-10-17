<#
.SYNOPSIS
Daily snapshot of the media that exists only on disk (Git holds text only; see AGENTS.md).

.DESCRIPTION
Each run writes a complete snapshot to <Destination>\<yyyy-MM-dd>\: all of assets\, plus
media files under docs\ (except disposable review captures) and in the project root.
Files unchanged since the newest earlier snapshot (same size and last-write time) become
NTFS hard links to it, so a snapshot only costs disk space for files that changed.
Never edit files inside a snapshot: hard-linked copies share content with other snapshots.
Re-running on the same day rebuilds that day's snapshot. Runs are logged to backup.log.
#>
param(
    [string]$Source = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)),
    [string]$Destination = 'D:\magic'
)

$ErrorActionPreference = 'Stop'
$mediaPattern = '\.(png|jpe?g|gif|webp|bmp|tga|tiff?|svg|psd|kra|wav|mp3|ogg|flac|mp4|webm|mov|fbx|glb|gltf|obj|mtl|blend|ttf|otf|woff2?|zip)$'

Add-Type -Namespace MagicBackup -Name NativeMethods -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, System.IntPtr lpSecurityAttributes);
'@

function Get-SnapshotFiles([string]$root) {
    Get-ChildItem -LiteralPath (Join-Path $root 'assets') -Recurse -File -Force
    $evidence = (Join-Path $root 'docs\reviews\evidence') + '\'
    Get-ChildItem -LiteralPath (Join-Path $root 'docs') -Recurse -File -Force |
        Where-Object { $_.Name -match $mediaPattern -and -not $_.FullName.StartsWith($evidence, [StringComparison]::OrdinalIgnoreCase) }
    Get-ChildItem -LiteralPath $root -File -Force | Where-Object { $_.Name -match $mediaPattern }
}

$today = Get-Date -Format 'yyyy-MM-dd'
$target = Join-Path $Destination $today
$staging = Join-Path $Destination ".staging-$today"
$log = Join-Path $Destination 'backup.log'
[System.IO.Directory]::CreateDirectory($Destination) | Out-Null

try {
    $Source = (Resolve-Path -LiteralPath $Source).ProviderPath.TrimEnd('\')
    $files = @(Get-SnapshotFiles $Source)
    if ($files.Count -eq 0) { throw "no files found under $Source\assets" }

    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }

    # Newest complete snapshot (possibly today's, when re-running) to hard-link against.
    $reference = Get-ChildItem -LiteralPath $Destination -Directory |
        Where-Object { $_.Name -match '^\d{4}-\d{2}-\d{2}$' } |
        Sort-Object Name -Descending | Select-Object -First 1

    $linked = 0; $copied = 0; $newBytes = 0
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($Source.Length + 1)
        $dest = Join-Path $staging $relative
        [System.IO.Directory]::CreateDirectory((Split-Path -Parent $dest)) | Out-Null

        if ($reference) {
            $ref = New-Object System.IO.FileInfo (Join-Path $reference.FullName $relative)
            # A failed link (e.g. the NTFS 1023-link limit) falls back to a fresh copy.
            if ($ref.Exists -and $ref.Length -eq $file.Length -and $ref.LastWriteTimeUtc -eq $file.LastWriteTimeUtc -and
                [MagicBackup.NativeMethods]::CreateHardLink($dest, $ref.FullName, [IntPtr]::Zero)) {
                $linked++
                continue
            }
        }
        [System.IO.File]::Copy($file.FullName, $dest, $true)
        $copied++
        $newBytes += $file.Length
    }

    if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
    Rename-Item -LiteralPath $staging -NewName $today

    $summary = '{0:s} OK {1}: {2} files ({3} linked, {4} copied, {5:N1} MB new)' -f (Get-Date), $today, $files.Count, $linked, $copied, ($newBytes / 1MB)
    Add-Content -LiteralPath $log -Value $summary -Encoding UTF8
    Write-Output $summary
}
catch {
    Add-Content -LiteralPath $log -Value ('{0:s} FAILED {1}: {2}' -f (Get-Date), $today, $_) -Encoding UTF8
    throw
}
