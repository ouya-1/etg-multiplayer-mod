param(
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$Out = ''
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$workspace = (Resolve-Path -LiteralPath (Split-Path -Parent $PSScriptRoot)).Path
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$build = Join-Path $workspace 'build'
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $build ('ping-hud-' + [guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($run) -ine $build -or [IO.Path]::GetFileName($run) -notlike 'ping-hud-*') {
    throw 'Output must be an exclusive build/ping-hud-* directory beside this fixture.'
}
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$owner = $null
function Assert-OutputPath {
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($run)) -ine $build) { throw 'Output escaped workspace build.' }
    for ($ancestor = $run; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if (Test-Path -LiteralPath $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Reparse point in output ancestry: $ancestor"
            }
        }
    }
    if ($owner -and (Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'Output owner changed.' }
}
Assert-OutputPath
$null = New-Item -ItemType Directory -Path $build -Force
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$generated = [Collections.Generic.List[string]]::new()
$runs = [Collections.Generic.List[object]]::new()
$summary = [ordered]@{ status = 'blocked'; sourceDirectory = $source; runs = $runs; error = $null; nativeRendering = 'unverified'; screenshots = 'unverified'; cleanup = 'pending'; cleanupError = $null }
Write-Host "PING-HUD-OUTPUT $run"

function Get-Block([string]$Text, [string]$Header) {
    $start = $Text.IndexOf($Header, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing product method: $Header" }
    $open = $Text.IndexOf('{', $start)
    $depth = 0
    for ($index = $open; $index -lt $Text.Length; $index++) {
        if ($Text[$index] -eq '{') { $depth++ }
        elseif ($Text[$index] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($start, $index - $start + 1) }
        }
    }
    throw "Unbalanced product method: $Header"
}

try {
    $hud = [IO.File]::ReadAllText((Join-Path $source 'src/EtgMultiplayerHud.cs'))
    $mod = [IO.File]::ReadAllText((Join-Path $source 'src/EtgMultiplayerMod.cs'))
    $session = [IO.File]::ReadAllText((Join-Path $source 'src/EtgMultiplayerSession.cs'))
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $fitHeader = if ($hud.Contains('internal static string FitHudLabel(string name, int maxChars)')) { 'internal static string FitHudLabel(string name, int maxChars)' } else { 'private static string FitHudLabel(string name, int maxChars)' }
    foreach ($header in @('private void DrawTeamVitals()', 'private void LogPingRows()', 'private static string PingText(float value)',
        'private float HudScale()', 'private static string FitHudLabel(string name)', $fitHeader, 'internal static Color SlotColor(int slot)')) {
        $pieces.Add((Get-Block $hud $header))
    }
    foreach ($header in @('internal float DisplayedPingMs(int slot)', 'private void ClearPingSnapshot()',
        'private void PublishPingSnapshot(ushort[] table, float now)', 'private void StorePingSnapshotSlot(int index, ushort value, float now)',
        'private static string PingTableText(ushort[] table)', 'internal float LocalPingMs(int slot)', 'internal string PingChainProbe()')) {
        $pieces.Add((Get-Block $mod $header))
    }
    $drop = Get-Block $session 'private void DropConnection(PeerHandle handle, Peer old, string reason)'
    $pieces.Add($drop)
    foreach ($name in @('teamNameStyle', 'teamValueStyle', 'teamLatencyStyle', 'hudScale', 'teamVitalsBottom',
        'pingRowProbe', 'pingRowText', 'pingVisibleMask', 'nextPingProbeAt', 'MaxPeers', 'PingUnknown',
        'PingReportStaleSeconds', 'reportedPingMs', 'reportedPingAt', 'nextPingReportAt')) {
        $declaration = [regex]::Match(($hud + "`n" + $mod), '(?m)^\s*private (?:const |readonly )?[\w\[\]]+ ' + $name + '\b[^;]*;')
        if (-not $declaration.Success) { throw "Missing product declaration: $name" }
        $pieces.Add($declaration.Value)
    }
    $rowPath = Join-Path $source 'src/EtgMultiplayerTeamHudRowText.cs'
    if (Test-Path -LiteralPath $rowPath) {
        $names = [IO.File]::ReadAllText((Join-Path $source 'src/EtgMultiplayerNames.cs'))
        $pieces.Add(([regex]::Match($names, '(?m)^        private static readonly string\[\] slotLabels = [^;]+;')).Value)
        $pieces.Add(([regex]::Match($hud, '(?m)^        private readonly TeamHudRowText\[\] teamRowText = [^;]+;')).Value)
    }
    $pieces.Add('} }')
    if (Test-Path -LiteralPath $rowPath) { $pieces.Add([IO.File]::ReadAllText($rowPath)) }
    $candidate = $pieces -join "`n"
    $labelArgument = 'pingRowText[slot], teamLatencyStyle);'
    $quietGuard = 'if (!verboseLogs || Time.unscaledTime < nextPingProbeAt) return;'
    if ([regex]::Matches($candidate, [regex]::Escape($labelArgument)).Count -ne 1) { throw 'Expected one latency GUI.Label mutation site.' }
    if ([regex]::Matches($drop, [regex]::Escape('ClearPingSnapshot();')).Count -ne 1) { throw 'Expected one disconnect snapshot-clear mutation site.' }
    if ([regex]::Matches($candidate, [regex]::Escape($quietGuard)).Count -ne 1) { throw 'Expected one quiet HUD log mutation site.' }
    $variants = @(
        [pscustomobject]@{ name = 'candidate'; text = $candidate; target = '' },
        [pscustomobject]@{ name = 'fixed-300ms-label'; text = $candidate.Replace($labelArgument, '"300ms", teamLatencyStyle);'); target = 'FAIL gui/host-peer-60ms-actual-label' },
        [pscustomobject]@{ name = 'drop-retains-table'; text = $candidate.Replace($drop, $drop.Replace('ClearPingSnapshot();', '')); target = 'FAIL drop/real-drop-connection-clears-ping-table-and-age' },
        [pscustomobject]@{ name = 'hud-logs-in-quiet-mode'; text = $candidate.Replace($quietGuard, 'if (Time.unscaledTime < nextPingProbeAt) return;'); target = 'FAIL log/quiet-hud-renders-the-table-without-detail' }
    )
    foreach ($variant in $variants) {
        $product = Join-Path $run ($variant.name + '.cs')
        $executable = Join-Path $run ($variant.name + '.exe')
        $generated.Add($product)
        $generated.Add($executable)
        [IO.File]::WriteAllText($product, $variant.text)
        $record = [ordered]@{ name = $variant.name; compileExitCode = $null; testExitCode = $null; summary = @(); failures = @(); target = $variant.target; accepted = $false }
        $runs.Add($record)
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        & $compiler -nologo -codepage:65001 -utf8output -langversion:5 "-out:$executable" $product (Join-Path $PSScriptRoot 'PingHudTests.cs') 2>&1 |
            Tee-Object -FilePath (Join-Path $run ($variant.name + '-compile.log'))
        $record.compileExitCode = $LASTEXITCODE
        if ($LASTEXITCODE -ne 0) { throw ($variant.name + ' failed compilation; not a valid dynamic result.') }
        $output = @(& $executable 2>&1)
        $record.testExitCode = $LASTEXITCODE
        $output | Set-Content -LiteralPath (Join-Path $run ($variant.name + '-test.log')) -Encoding utf8
        $record.summary = @($output | Where-Object { $_ -like 'PING-HUD *' })
        $record.failures = @($output | Where-Object { $_ -like 'FAIL *' })
        $record.accepted = if ($variant.target) { $record.testExitCode -eq 1 -and $record.summary.Count -eq 1 -and $record.failures -contains $variant.target }
            else { $record.testExitCode -eq 0 -and $record.summary.Count -eq 1 -and $record.failures.Count -eq 0 }
        Write-Host ($variant.name + ': ' + ($record.summary -join '; ') + ' accepted=' + $record.accepted)
        $record.failures | ForEach-Object { Write-Host $_ }
    }
    $summary.status = if (@($runs | Where-Object { -not $_.accepted }).Count -eq 0) { 'passed' } else { 'failed' }
} catch {
    $summary.error = $_.Exception.Message
    Write-Host ('PING-HUD-ERROR ' + $summary.error)
} finally {
    $outputOwned = $false
    try {
        Assert-OutputPath
        $outputOwned = $true
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Generated output still has active consumers.' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $run) { throw "Generated file outside owned output: $path" }
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if (($item.Attributes -band ([IO.FileAttributes]::ReparsePoint -bor [IO.FileAttributes]::Directory)) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file ownership/path mismatch: $path" }
            }
        }
        foreach ($path in $generated) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force } }
        $summary.cleanup = 'completed; generated method slices and executables removed; logs retained'
    } catch {
        $summary.cleanup = 'blocked'
        $summary.cleanupError = $_.Exception.Message
        $summary.status = 'blocked'
    }
    if ($outputOwned) { [IO.File]::WriteAllText((Join-Path $run 'summary.json'), ($summary | ConvertTo-Json -Depth 6)) }
    else { Write-Output ($summary | ConvertTo-Json -Depth 6) }
}
Write-Host ('PING-HUD-RUN ' + $summary.status + ' ' + $run)
if ($summary.status -ne 'passed') { exit 1 }
exit 0
