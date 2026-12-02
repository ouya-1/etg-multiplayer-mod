param(
    [ValidateSet('All', 'Availability', 'Receive')][string]$Suite = 'All',
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = '',
    [switch]$NegativeControl,
    [string]$Baseline = 'dea93db3'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Use PowerShell 7 with -NoProfile.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $tempRoot ('etgm-steam-receive-entry-check-' + [guid]::NewGuid().ToString('N')) }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    [IO.Path]::GetFileName($output) -notlike 'etgm-steam-receive-entry-check-*' -or
    (Test-Path -LiteralPath $output)) { throw 'A new TEMP/etgm-steam-receive-entry-check-* directory is required.' }
for ($ancestor = $tempRoot; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$created = (Get-Item -LiteralPath $output).CreationTimeUtc
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    issue = 1279; source = $source; baseline = $Baseline; status = 'running'; cleanup = 'pending'
    runs = [Collections.Generic.List[object]]::new()
    boundary = 'Product method/class slices and real lobby state machine; fake SDK/Unity. No native Steam, game, timing claim or WINDOW.'
}
$failure = $null
Write-Output "STEAM_RECEIVE_ENTRY_OUTPUT $output"

function Invoke-CheckProcess([string]$File, [string[]]$Arguments, [string]$Name) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $File
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = $project
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        $null = $process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(60000)) {
            $process.Kill()
            $process.WaitForExit()
            throw "$Name timed out."
        }
        $text = $stdout.Result + $stderr.Result
        [IO.File]::WriteAllText((Join-Path $output ($Name + '.log')), $text)
        $record = [PSCustomObject]@{ name = $Name; exitCode = $process.ExitCode; text = $text }
        $result.runs.Add([ordered]@{ name = $Name; exitCode = $process.ExitCode })
        Write-Host $text
        return $record
    } finally { $process.Dispose() }
}

try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $labels = if ($NegativeControl) { @('candidate', 'baseline') } else { @('candidate') }
    foreach ($label in $labels) {
        $texts = @{}
        foreach ($name in @('SteamBridge', 'SteamTransport', 'SteamDirectory', 'Menu')) {
            $relative = 'src/EtgMultiplayer' + $name + '.cs'
            if ($label -eq 'baseline' -and $name -in 'SteamBridge', 'SteamTransport') {
                $lines = @(& git -C $project show ($Baseline + ':' + $relative))
                if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $relative" }
                $texts[$name] = $lines -join "`n"
            } else { $texts[$name] = [IO.File]::ReadAllText((Join-Path $source ('EtgMultiplayer' + $name + '.cs'))) }
        }
        $suites = if ($Suite -eq 'All') { @('Availability', 'Receive') } else { @($Suite) }
        foreach ($currentSuite in $suites) {
            $prefix = $label + '-' + $currentSuite.ToLowerInvariant()
            $slice = Join-Path $output ($prefix + '.cs')
            $generated.Add($slice)
            $pieces = [Collections.Generic.List[string]]::new()
            $pieces.Add('using System; using System.Reflection; using System.Collections.Generic; using System.Globalization; using Steamworks; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
            $sources = @('EtgMultiplayerTransport.cs', 'EtgMultiplayerSteamLobby.cs',
                'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs') | ForEach-Object { Join-Path $source $_ }
            if ($currentSuite -eq 'Availability') {
                $pool = [regex]::Match($texts.SteamBridge, '(?ms)^        private sealed class SteamLobbyCalls<T>\s*\{.*?^        \}')
                if ($pool.Success) {
                    $pieces.Add($pool.Value)
                    $fields = [regex]::Matches($texts.SteamBridge, '(?m)^        private readonly SteamLobbyCalls<.*?steamPending(?:Creates|Joins).*?;')
                    if ($fields.Count -ne 2) { throw 'Steam lobby call pool fields missing.' }
                    foreach ($field in $fields) { $pieces.Add($field.Value) }
                    $sources += '-define:STEAM_LOBBY_CALL_POOL'
                }
                foreach ($name in @('SteamRuntimeReady', 'InstallSteamBridge', 'UninstallSteamBridge',
                    'RetrySteamAvailability', 'RefreshSteamEntryButton', 'RefreshSteamMenuStatus',
                    'SteamAvailabilityDetail', 'SteamStatusText', 'BeginSteamJoinLobby',
                    'HandleSteamLobbyEnter', 'ConsumePendingSteamInvite', 'OpenNativeNetworkMenu')) {
                    $body = if ($name -eq 'OpenNativeNetworkMenu') { $texts.Menu } else { $texts.SteamBridge }
                    $matches = [regex]::Matches($body, '(?ms)^        (?:private|public) [^\r\n]*\b' + [regex]::Escape($name) + '\([^\r\n]*\).*?^        \}')
                    $expected = if ($name -eq 'SteamRuntimeReady') { 2 } else { 1 }
                    if ($matches.Count -ne $expected) { throw "Product method extraction failed: $name" }
                    foreach ($match in $matches) { $pieces.Add($match.Value) }
                }
                foreach ($signature in @('private bool ValidateSteamRoomAuthority', 'private static bool IsActualSteamMember')) {
                    $matches = [regex]::Matches($texts.SteamDirectory, '(?ms)^        ' + [regex]::Escape($signature) + '\([^\r\n]*\).*?^        \}')
                    if ($matches.Count -ne 1) { throw "Product authority extraction failed: $signature" }
                    $pieces.Add($matches[0].Value)
                }
                $setView = [regex]::Match($texts.Menu, '(?ms)^        private void SetNetworkMenuView\(.*?^        \}').Value
                $tick = [regex]::Match($texts.SteamBridge, '(?ms)^        private void TickSteamBridge\(.*?^        \}').Value
                if ($setView -notmatch 'RefreshSteamEntryButton\(\);' -or $tick -notmatch 'RetrySteamAvailability\(\)' -or
                    $tick -notmatch 'RefreshSteamMenuStatus\(\)' -or $tick -notmatch 'ConsumePendingSteamInvite\(\)') {
                    throw 'Product availability/invite tick wiring missing.'
                }
                $pieces.Add($tick)
                $presence = Join-Path $source 'SteamRoomPresence.cs'
                if ($label -eq 'candidate' -and (Test-Path -LiteralPath $presence)) {
                    $sources += @($presence, '-define:RICH_PRESENCE')
                }
                $gameBridge = Join-Path $source 'SteamGameBridge.cs'
                if (Test-Path -LiteralPath $gameBridge) {
                    $sources += @($gameBridge, '-define:GAME_BRIDGE_PIN')
                    if ($label -eq 'candidate') {
                        $pieces.Add([regex]::Match($texts.SteamBridge, '(?ms)^        private void ConsumeSteamMenuAction\(.*?^        \}').Value)
                    }
                }
                $warmup = Join-Path $source 'SteamRelayWarmup.cs'
                if (Test-Path -LiteralPath $warmup) { $sources += $warmup }
                else { $sources += '-define:PRE_RELAY_WARMUP' } # baseline source has no helper
                # Simulate the game's Awake returning. With an older source there is no subscription.
                $awake = [regex]::Match($texts.Menu, 'AccessTools\.Method\(typeof\(SteamManager\), "Awake"\),\s*postfix: new HarmonyMethod\(typeof\(EtgMultiplayerPlugin\), "(\w+)"\)')
                if ($label -eq 'candidate' -and $awake.Success) {
                    $handler = $awake.Groups[1].Value
                    $method = [regex]::Match($texts.SteamBridge, '(?ms)^        private static void ' + $handler + '\(.*?^        \}')
                    if (-not $method.Success) { throw "SteamManager.Awake postfix missing: $handler" }
                    $pieces.Add($method.Value)
                    $pieces.Add("private static void GameSteamAwake(bool initialized) { $handler(initialized); }")
                } else { $pieces.Add('private static void GameSteamAwake(bool initialized) { }') }
                $sources += @((Join-Path $source 'EtgMultiplayerSteamConnectFlow.cs'),
                    (Join-Path $source 'EtgMultiplayerSteamRejoinRules.cs'),
                    (Join-Path $PSScriptRoot 'SteamAvailabilityTests.cs'), (Join-Path $PSScriptRoot 'SteamEntryTests.cs'))
                $main = 'EtgMultiplayer.EtgMultiplayerPlugin'
                $marker = if ($label -eq 'candidate' -and (Test-Path -LiteralPath $gameBridge)) { 'STEAM_ENTRY_RESULT pass=20 fail=0' } else { 'STEAM_ENTRY_RESULT pass=17 fail=0' }
                $expectedFailures = @('entry-zero-content-defers-before-sdk-join', 'entry-refreshes-install-time-content',
                    'entry-current-content-survives-both-validations', 'invite-empty-queue-zero-runtime-probes',
                    'invite-consumed-queue-stops-runtime-probes')
            } else {
                $matches = [regex]::Matches($texts.SteamTransport, '(?ms)^        private sealed class SteamP2PTransport : ITransport\r?\n        \{.*?^        \}')
                if ($matches.Count -ne 1) { throw 'Product adapter extraction failed.' }
                $pieces.Add($matches[0].Value)
                $matches = [regex]::Matches($texts.SteamBridge, '(?ms)^        private static TransportSendPolicy ProbeSendPolicy\(ChannelId channel\)\r?\n        \{.*?^        \}')
                if ($matches.Count -ne 1) { throw 'Product probe policy extraction failed.' }
                $pieces.Add($matches[0].Value)
                $sources += @((Join-Path $source 'EtgMultiplayerTransportPolicy.cs'),
                    (Join-Path $source 'EtgMultiplayerAuthoredAudioDelivery.cs'),
                    (Join-Path $PSScriptRoot 'SteamLegacyDeliveryTests.cs'), (Join-Path $PSScriptRoot 'SteamLegacyReceiveTests.cs'))
                $main = 'EtgMultiplayer.SteamLegacyReceiveMain'
                $marker = 'STEAM_LEGACY_RECEIVE_RESULT pass=17 fail=0'
                $expectedFailures = @('receive-peer-text-reused', 'receive-no-per-packet-identity-text-allocation', 'receive-probe-shape-kept')
            }
            $pieces.Add('} }')
            [IO.File]::WriteAllText($slice, ($pieces -join "`n"))
            $executable = Join-Path $output ($prefix + '.exe')
            $generated.Add($executable)
            if ($label -eq 'baseline' -and $currentSuite -eq 'Availability') { $sources += '-define:HISTORICAL_ENTRY_CONTROL' }
            $compile = Invoke-CheckProcess $compiler (@('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
                '-target:exe', '-r:System.dll', '-r:System.Core.dll', "-main:$main", "-out:$executable", $slice) + $sources) ($prefix + '-compile')
            if ($compile.exitCode -ne 0) { throw "$prefix compilation failed." }
            $run = Invoke-CheckProcess $executable @() $prefix
            $actualFailures = @([regex]::Matches($run.text, '(?m)^FAIL ([^\r\n]+)') | ForEach-Object { $_.Groups[1].Value })
            if ($label -eq 'candidate') {
                if ($run.exitCode -ne 0 -or $actualFailures.Count -ne 0 -or -not $run.text.Contains($marker)) { throw "$prefix failed or incomplete." }
            } elseif ($run.exitCode -eq 0 -or @(Compare-Object $expectedFailures $actualFailures).Count -ne 0) {
                throw "$prefix did not fail only the expected regressions."
            }
        }
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.status = 'failed'
    $result.error = $_.Exception.Message
} finally {
    try {
        $directory = Get-Item -LiteralPath $output
        if ($directory.FullName -ine $output -or $directory.CreationTimeUtc -ne $created -or
            (Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output ownership changed.' }
        for ($ancestor = $directory; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor prevents cleanup.' }
        }
        $active = @(Get-CimInstance Win32_Process | Where-Object {
            if ($_.ProcessId -eq $PID) { return $false }
            if ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { return $true }
            foreach ($path in $generated) {
                if ($_.CommandLine -and $_.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return $true }
            }
            return $false
        })
        if ($active.Count) { throw 'Generated files still have active consumers.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $file = Get-Item -LiteralPath $path
            if ($file.DirectoryName -ine $output -or $file.PSIsContainer -or
                ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Generated file ownership changed.' }
        }
        foreach ($path in $generated) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Confirm:$false } }
        $result.cleanup = 'passed'
        $result.retained = 'Compile/run logs and result.json only; generated slices and executables removed.'
    } catch {
        $result.cleanup = 'blocked'
        $result.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { throw $failure }
Write-Output 'STEAM_RECEIVE_ENTRY_CHECK passed'
