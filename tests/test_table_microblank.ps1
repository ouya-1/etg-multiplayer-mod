param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$BaselineRef = 'ae57c42d'
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh exclusive output required' }
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.Path]::GetFullPath($Path)
    while ($ancestor) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $ancestor"
        }
        $parent = [IO.Path]::GetDirectoryName($ancestor)
        if ($parent -eq $ancestor) { break }
        $ancestor = $parent
    }
}
Assert-PlainAncestors $output
$null = New-Item -ItemType Directory -Path $output
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$owner = (Get-Acl -LiteralPath $output).GetOwner([Security.Principal.SecurityIdentifier]).Value
$elevatedAdministrator = ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if ($owner -ne $identity.User.Value -and -not ($owner -eq 'S-1-5-32-544' -and $elevatedAdministrator)) { throw 'Output owner is outside the current security token' }
$generated = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$results = [Collections.Generic.List[object]]::new()
$cleanup = 'NOT_ATTEMPTED'
$failure = $null

function Extract-One([string]$Text, [string]$Pattern, [string]$Name) {
    $found = [regex]::Matches($Text, $Pattern)
    if ($found.Count -ne 1) { throw "Source extraction mismatch: $Name count=$($found.Count)" }
    $found[0].Value
}
function Extract-Method([string]$Text, [string]$Name) {
    Extract-One $Text ('(?ms)^        (?:private|public) [^\r\n]*\b' + [regex]::Escape($Name) + '\([^)]*\).*?^        \}') $Name
}
function Invoke-Child([string]$Executable, [string[]]$Arguments, [string]$LogName) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = $output
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $child = [Diagnostics.Process]::new()
    $child.StartInfo = $start
    $null = $child.Start()
    $children.Add($child)
    $stdoutTask = $child.StandardOutput.ReadToEndAsync()
    $stderrTask = $child.StandardError.ReadToEndAsync()
    if (-not $child.WaitForExit(30000)) { $child.Kill($true); $child.WaitForExit(); throw "Child timeout: $LogName" }
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    [IO.File]::WriteAllText((Join-Path $output ($LogName + '.log')), $stdout + $stderr)
    [pscustomobject]@{ exitCode = $child.ExitCode; stdout = $stdout; stderr = $stderr }
}

try {
    $source = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerEnvironment.cs'))
    $protocol = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerProtocol.cs'))
    $mod = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerMod.cs'))
    $baselineLines = & git -C $project show ($BaselineRef + ':src/EtgMultiplayerEnvironment.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline source' }
    $baseline = $baselineLines -join "`n"
    $parts = [Collections.Generic.List[string]]::new()
    $parts.Add('using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $methods = @('TablePlayerFlipPrefix', 'TablePlayerFlipFinalizer', 'TableFlipPrefix', 'TableId',
        'IsEnvironmentDirection', 'SendEnvironmentFlipRequest', 'BuildEnvironmentFlipRequestPacket',
        'DispatchEnvironmentRequest', 'IsTerminalEnvironmentRequest', 'RefillEnvironmentSendTokens',
        'RegisterEnvironmentRequest', 'TickEnvironmentSends', 'TickEnvironmentRequests', 'ClassifyEnvironmentRequest',
        'HandleEnvironmentRequest', 'HostEnvironmentQueueFor', 'EnvironmentRequestAnswersWithoutWork',
        'ApplyEnvironmentFlipRequest', 'SendEnvironmentAck', 'HandleEnvironmentAck')
    foreach ($name in $methods) { $parts.Add((Extract-Method $source $name)) }
    $rage = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerTableRage.cs'))
    $parts.Add((Extract-Method $rage 'CaptureTableFlipOrigin'))
    $parts.Add((Extract-One $rage '(?ms)^        public struct TableFlipOrigin\b.*?^        \}' 'TableFlipOrigin'))
    foreach ($name in @('tableFlipOrigins', 'TableNativeFlipper', 'tableChainOrigin')) {
        $parts.Add((Extract-One $rage ('(?m)^        private [^\r\n]*\b' + $name + '\b[^\r\n]*;') $name))
    }
    foreach ($name in @('EnvironmentState', 'ClientEnvironmentRequest', 'PendingEnvironmentRequest', 'HostEnvironmentQueue')) {
        $parts.Add((Extract-One $source ('(?ms)^        private sealed class ' + $name + '\b.*?^        \}') $name))
    }
    $fields = @('MsgEnvironmentState', 'MsgEnvironmentAck', 'EnvironmentPacketSize', 'EnvironmentFlipDirectionOffset',
        'EnvironmentMinor', 'EnvironmentMajor', 'EnvironmentObject', 'EnvironmentTableSpawn', 'EnvironmentChest', 'EnvironmentTrap',
        'EnvironmentDamaged', 'EnvironmentFlipRequest', 'EnvironmentTrapRequest', 'EnvironmentSourceHostRequest',
        'EnvironmentAckApplied', 'EnvironmentAckTerminal', 'EnvironmentAckUnknown', 'EnvironmentAckBusy',
        'PendingHostRequestCapacity', 'PendingHostRequestPerConnection', 'PendingEnvironmentSendsCapacity',
        'EnvironmentRequestRetryInterval', 'EnvironmentRequestTotalTimeout', 'EnvironmentSendRatePerSecond', 'EnvironmentSendBurst',
        'EnvironmentRequestWait', 'EnvironmentRequestResend', 'EnvironmentRequestExpire')
    foreach ($name in $fields) {
        $parts.Add((Extract-One $source ('(?m)^        private const \w+ ' + $name + ' = [^;\r\n]+;') $name))
    }
    $parts.Add((Extract-One $mod '(?m)^        private const \w+ Magic = [^;\r\n]+;' 'Magic'))
    $identitySource = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerIdentity.cs'))
    $parts.Add((Extract-One $identitySource '(?m)^        private const byte ProtocolRevision = [^;\r\n]+;' 'ProtocolRevision'))
    foreach ($binding in @(
        @('EtgMultiplayerCursePots.cs', 'EnvironmentCursePot'),
        @('EtgMultiplayerBigShotgun.cs', 'BigShotgunEnvironmentKind'),
        @('EtgMultiplayerHangingInteraction.cs', 'EnvironmentHangingRequest'),
        @('EtgMultiplayerTruthChest.cs', 'EnvironmentTruthChestUnsealed')
    )) {
        $bindingSource = [IO.File]::ReadAllText((Join-Path $sourceRoot $binding[0]))
        $parts.Add((Extract-One $bindingSource ('(?m)^        private const byte ' + $binding[1] + ' = [^;\r\n]+;') $binding[1]))
    }
    $parts.Add('} public static class WireProtocol {')
    foreach ($name in @('Magic', 'Revision')) {
        $parts.Add((Extract-One $protocol ('(?m)^        public const \w+ ' + $name + ' = [^;\r\n]+;') ('WireProtocol.' + $name)))
    }
    $parts.Add('} }')
    $product = $parts -join "`n"
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'TableMicroBlankTests.cs'))
    $peerLedger = Extract-One $mod '(?m)^            public readonly \w+ environmentLedger = new \w+\(\);' 'Peer ledger'
    $fixture = $fixture.Replace('PEER_LEDGER_DECLARATION', $peerLedger.Trim())
    $fixturePath = Join-Path $output 'TableMicroBlankTests.cs'
    [IO.File]::WriteAllText($fixturePath, $fixture)
    $generated.Add($fixturePath)
    $wireFiles = @('EtgMultiplayerTransactionLedger.cs', 'EtgMultiplayerFireplaceWire.cs', 'EtgMultiplayerKickableWire.cs',
        'EtgMultiplayerTorchWire.cs', 'EtgMultiplayerDemonFaceWaterWire.cs', 'EtgMultiplayerCrestWire.cs', 'EtgMultiplayerPacketSlice.cs')
    $compileInputs = [Collections.Generic.List[string]]::new()
    foreach ($filename in $wireFiles) {
        $path = Join-Path $output $filename
        Copy-Item -LiteralPath (Join-Path $sourceRoot $filename) -Destination $path
        $generated.Add($path)
        $compileInputs.Add($path)
    }
    $variants = [ordered]@{
        candidate = @{ source = $product; expected = '' }
        'candidate-capture-baseline-consumer-hybrid' = @{
            source = $product.Replace((Extract-Method $source 'ApplyEnvironmentFlipRequest'), (Extract-Method $baseline 'ApplyEnvironmentFlipRequest'))
            expected = 'ordinary-player-host-microblank-once-radius2-before-flip'
        }
        'sender-loses-origin' = @{ source = $product.Replace('packet[27] = playerMicroBlank ? (byte)1 : (byte)0;', 'packet[27] = 0;'); expected = 'ordinary-player-sender-origin-bit' }
        'parser-accepts-reserved-origin' = @{ source = $product.Replace(' || packet[27] > 1', ''); expected = 'parser-rejects-origin-2' }
        'consumer-unconditional-blank' = @{ source = $product.Replace('if (packet[27] != 0) table.ForceBlank(2f);', 'table.ForceBlank(2f);'); expected = 'direct-direction-no-microblank' }
        'finalizer-clears-outer-scope' = @{ source = $product.Replace('if (plugin != null) plugin.playerTableFlipSource = __state;', 'if (plugin != null) plugin.playerTableFlipSource = null;'); expected = 'nested-player-restores-outer-origin' }
        'capture-trusts-any-actor' = @{ source = $product.Replace('flipperRigidbody.gameActor is PlayerController ? __instance : null', '__instance'); expected = 'enemy-wrapper-no-microblank' }
    }
    foreach ($entry in $variants.GetEnumerator()) {
        if ($entry.Key -ne 'candidate' -and $entry.Value.source -eq $product) { throw "Mutation target absent: $($entry.Key)" }
        $path = Join-Path $output ($entry.Key + '.cs')
        $exe = Join-Path $output ($entry.Key + '.exe')
        [IO.File]::WriteAllText($path, $entry.Value.source)
        $generated.Add($path)
        $generated.Add($exe)
        $compile = Invoke-Child "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" (@('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', "-out:$exe", $path, $fixturePath) + $compileInputs.ToArray()) ($entry.Key + '-compile')
        if ($compile.exitCode -ne 0) { throw "Compilation failed: $($entry.Key); $($compile.stdout) $($compile.stderr)" }
        $run = Invoke-Child $exe @() ($entry.Key + '-result')
        $ok = if ($entry.Key -eq 'candidate') { $run.exitCode -eq 0 -and $run.stdout -match 'TABLE_MICROBLANK checks=\d+ failures=0' } else {
            $run.exitCode -eq 1 -and $run.stdout.Contains('FAIL ' + $entry.Value.expected)
        }
        $results.Add([ordered]@{ variant = $entry.Key; compiled = $true; exitCode = $run.exitCode; expectedFailure = $entry.Value.expected; accepted = $ok })
        Write-Output ("{0}: compiled, exit={1}, expected-behavior={2}" -f $entry.Key, $run.exitCode, $ok)
        if (-not $ok) { throw "Unexpected behavioral result: $($entry.Key)" }
    }
} catch {
    $failure = $_.Exception.Message
} finally {
    try {
        Assert-PlainAncestors $output
        if ((Get-Acl -LiteralPath $output).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $owner) { throw 'Cleanup owner mismatch' }
        foreach ($child in $children) { if (-not $child.HasExited) { throw "Active owned child: $($child.Id)" } }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.Contains($output)))
        })
        if ($consumers.Count) { throw 'Active output consumer; retain scratch' }
        foreach ($path in $generated) {
            $full = [IO.Path]::GetFullPath($path)
            if (-not $full.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup target outside owned output' }
            Assert-PlainAncestors $full
            if (Test-Path -LiteralPath $full) {
                if ((Get-Acl -LiteralPath $full).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $owner) { throw 'Scratch owner mismatch' }
            }
        }
        foreach ($path in $generated) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force } }
        $cleanup = 'REMOVED_OWNED_COMPILE_INPUTS_AND_EXECUTABLES; logs and result retained'
    } catch { $cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $report = [ordered]@{
        ok = -not $failure; failure = $failure; sourceDirectory = $sourceRoot; baselineRef = $BaselineRef
        variants = $results.ToArray(); cleanup = $cleanup; outputOwner = $owner
        scope = 'Full extracted capture/sender/codec/parser/flip consumer/ACK/pacer/retry methods and real ledger; modeled lookup, transport and manual queue delivery. Hybrid uses candidate capture with the exact baseline consumer, not the complete old source.'
        limits = 'No Harmony installation, complete native wrapper body, main message dispatcher, TickHostEnvironmentRequests scheduler, Unity/Silencer/projectile lifecycle, native timing or remote transport execution. ForceBlank is a call spy. Unrelated parser kinds are NOT_RUN. No WINDOW.'
    }
    $report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
    Write-Output "TABLE_MICROBLANK_EVIDENCE $output"
    Write-Output "TABLE_MICROBLANK_CLEANUP $cleanup"
}
if ($failure) { throw $failure }
